using System.Text.Json;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Accounts;

/// <remarks>
/// Ventana deslizante de 1 hora por cuenta persistida en send-rate.json para limitar envíos autónomos
/// entre procesos MCP stdio y Streamable HTTP.
/// </remarks>
public sealed class SendRateLimiter
{
    private static readonly TimeSpan WindowDuration = TimeSpan.FromHours(1);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly AppDataPaths _paths;
    private readonly TimeProvider _timeProvider;

    public SendRateLimiter(AppDataPaths paths, TimeProvider? timeProvider = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public PermissionDecision Evaluate(string accountId, int maxSendsPerHour, AppLanguage? language = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        if (maxSendsPerHour <= 0)
        {
            return new PermissionDecision(PermissionOutcome.Allowed);
        }

        return NamedMutexGuard.Execute(
            _paths.SendRateMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                DateTimeOffset now = _timeProvider.GetUtcNow();
                DateTimeOffset cutoff = now - WindowDuration;
                Dictionary<string, List<DateTimeOffset>> state = LoadStateUnlocked();

                if (!state.TryGetValue(accountId, out List<DateTimeOffset>? timestamps))
                {
                    return new PermissionDecision(PermissionOutcome.Allowed);
                }

                List<DateTimeOffset> recent = timestamps.Where(t => t > cutoff).OrderBy(t => t).ToList();
                if (recent.Count < maxSendsPerHour)
                {
                    return new PermissionDecision(PermissionOutcome.Allowed);
                }

                DateTimeOffset nextFreeAt = recent[0] + WindowDuration;
                int waitMinutes = Math.Max(1, (int)Math.Ceiling((nextFreeAt - now).TotalMinutes));
                return new PermissionDecision(
                    PermissionOutcome.Denied,
                    AppLocalization.Format("Perm_SendRateLimitExceeded", language, maxSendsPerHour, waitMinutes));
            });
    }

    public void RecordSend(string accountId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        NamedMutexGuard.Execute(
            _paths.SendRateMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                _paths.EnsureDirectories();
                DateTimeOffset now = _timeProvider.GetUtcNow();
                DateTimeOffset cutoff = now - WindowDuration;
                Dictionary<string, List<DateTimeOffset>> state = LoadStateUnlocked();

                // Purgar entradas caducadas de todas las cuentas
                foreach (string key in state.Keys.ToArray())
                {
                    List<DateTimeOffset> fresh = state[key].Where(t => t > cutoff).ToList();
                    if (fresh.Count == 0)
                    {
                        state.Remove(key);
                    }
                    else
                    {
                        state[key] = fresh;
                    }
                }

                if (!state.TryGetValue(accountId, out List<DateTimeOffset>? accountList))
                {
                    accountList = [];
                    state[accountId] = accountList;
                }

                accountList.Add(now);
                string json = JsonSerializer.Serialize(state, JsonOptions);
                AtomicFileStorage.WriteTextAtomically(_paths.SendRateFilePath, json, restrictAcl: true);
                return true;
            });
    }

    public int GetRecentSendCount(string accountId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        return NamedMutexGuard.Execute(
            _paths.SendRateMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                DateTimeOffset cutoff = _timeProvider.GetUtcNow() - WindowDuration;
                Dictionary<string, List<DateTimeOffset>> state = LoadStateUnlocked();
                return state.TryGetValue(accountId, out List<DateTimeOffset>? list)
                    ? list.Count(t => t > cutoff)
                    : 0;
            });
    }

    private Dictionary<string, List<DateTimeOffset>> LoadStateUnlocked()
    {
        if (!File.Exists(_paths.SendRateFilePath))
        {
            return new Dictionary<string, List<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            string json = AtomicFileStorage.ReadAllTextShared(_paths.SendRateFilePath);
            Dictionary<string, List<DateTimeOffset>>? loaded = JsonSerializer.Deserialize<Dictionary<string, List<DateTimeOffset>>>(json, JsonOptions);
            return loaded is null
                ? new Dictionary<string, List<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, List<DateTimeOffset>>(loaded, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new Dictionary<string, List<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
