using System.Text.Json;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Accounts;

/// <remarks>
/// Ventana deslizante de 1 hora por cuenta persistida en send-rate.json con reserva atómica bajo Mutex
/// (previene bypass TOCTOU por ráfagas paralelas entre procesos stdio y Streamable HTTP).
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

    public PermissionDecision TryAcquireSlot(
        string accountId,
        int maxSendsPerHour,
        out Guid slotId,
        AppLanguage? language = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        if (maxSendsPerHour <= 0)
        {
            slotId = Guid.Empty;
            return new PermissionDecision(PermissionOutcome.Allowed);
        }

        Guid acquiredId = Guid.Empty;
        PermissionDecision decision = NamedMutexGuard.Execute(
            _paths.SendRateMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                _paths.EnsureDirectories();
                DateTimeOffset now = _timeProvider.GetUtcNow();
                DateTimeOffset cutoff = now - WindowDuration;
                Dictionary<string, List<SendSlotEntry>> state = LoadStateFailClosedUnlocked();
                PruneExpiredUnlocked(state, cutoff);

                if (!state.TryGetValue(accountId, out List<SendSlotEntry>? recent))
                {
                    recent = [];
                    state[accountId] = recent;
                }

                if (recent.Count >= maxSendsPerHour)
                {
                    DateTimeOffset oldest = recent.Min(s => s.TimestampUtc);
                    DateTimeOffset nextFreeAt = oldest + WindowDuration;
                    int waitMinutes = Math.Max(1, (int)Math.Ceiling((nextFreeAt - now).TotalMinutes));
                    return new PermissionDecision(
                        PermissionOutcome.Denied,
                        AppLocalization.Format("Perm_SendRateLimitExceeded", language, maxSendsPerHour, waitMinutes));
                }

                acquiredId = Guid.NewGuid();
                recent.Add(new SendSlotEntry(acquiredId, now));
                SaveStateUnlocked(state);
                return new PermissionDecision(PermissionOutcome.Allowed);
            });

        slotId = acquiredId;
        return decision;
    }

    public void ReleaseSlot(string accountId, Guid slotId)
    {
        if (string.IsNullOrWhiteSpace(accountId) || slotId == Guid.Empty)
        {
            return;
        }

        NamedMutexGuard.Execute(
            _paths.SendRateMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                if (!File.Exists(_paths.SendRateFilePath))
                {
                    return true;
                }

                Dictionary<string, List<SendSlotEntry>> state = LoadStateFailClosedUnlocked();
                if (state.TryGetValue(accountId, out List<SendSlotEntry>? entries)
                    && entries.RemoveAll(s => s.Id == slotId) > 0)
                {
                    if (entries.Count == 0)
                    {
                        state.Remove(accountId);
                    }

                    SaveStateUnlocked(state);
                }

                return true;
            });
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
                Dictionary<string, List<SendSlotEntry>> state = LoadStateFailClosedUnlocked();

                if (!state.TryGetValue(accountId, out List<SendSlotEntry>? entries))
                {
                    return new PermissionDecision(PermissionOutcome.Allowed);
                }

                List<SendSlotEntry> recent = entries.Where(t => t.TimestampUtc > cutoff).OrderBy(t => t.TimestampUtc).ToList();
                if (recent.Count < maxSendsPerHour)
                {
                    return new PermissionDecision(PermissionOutcome.Allowed);
                }

                DateTimeOffset nextFreeAt = recent[0].TimestampUtc + WindowDuration;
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
                Dictionary<string, List<SendSlotEntry>> state = LoadStateFailClosedUnlocked();
                PruneExpiredUnlocked(state, cutoff);

                if (!state.TryGetValue(accountId, out List<SendSlotEntry>? accountList))
                {
                    accountList = [];
                    state[accountId] = accountList;
                }

                accountList.Add(new SendSlotEntry(Guid.NewGuid(), now));
                SaveStateUnlocked(state);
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
                Dictionary<string, List<SendSlotEntry>> state = LoadStateFailClosedUnlocked();
                return state.TryGetValue(accountId, out List<SendSlotEntry>? list)
                    ? list.Count(t => t.TimestampUtc > cutoff)
                    : 0;
            });
    }

    private static void PruneExpiredUnlocked(Dictionary<string, List<SendSlotEntry>> state, DateTimeOffset cutoff)
    {
        foreach (string key in state.Keys.ToArray())
        {
            List<SendSlotEntry> fresh = state[key].Where(t => t.TimestampUtc > cutoff).ToList();
            if (fresh.Count == 0)
            {
                state.Remove(key);
            }
            else
            {
                state[key] = fresh;
            }
        }
    }

    private Dictionary<string, List<SendSlotEntry>> LoadStateFailClosedUnlocked()
    {
        if (!File.Exists(_paths.SendRateFilePath))
        {
            return new Dictionary<string, List<SendSlotEntry>>(StringComparer.OrdinalIgnoreCase);
        }

        string json = AtomicFileStorage.ReadAllTextShared(_paths.SendRateFilePath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, List<SendSlotEntry>>(StringComparer.OrdinalIgnoreCase);
        }

        Dictionary<string, List<SendSlotEntry>>? loaded = JsonSerializer.Deserialize<Dictionary<string, List<SendSlotEntry>>>(json, JsonOptions);
        return loaded is null
            ? new Dictionary<string, List<SendSlotEntry>>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, List<SendSlotEntry>>(loaded, StringComparer.OrdinalIgnoreCase);
    }

    private void SaveStateUnlocked(Dictionary<string, List<SendSlotEntry>> state)
    {
        string json = JsonSerializer.Serialize(state, JsonOptions);
        AtomicFileStorage.WriteTextAtomically(_paths.SendRateFilePath, json, restrictAcl: true);
    }

    private sealed record SendSlotEntry(Guid Id, DateTimeOffset TimestampUtc);
}
