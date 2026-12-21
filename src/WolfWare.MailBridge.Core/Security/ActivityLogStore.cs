using System.Text.Json;

namespace WolfWare.MailBridge.Core.Security;

/// <remarks>
/// Historial local JSONL acotado a las 500 entradas más recientes por usuario en escritorio.
/// </remarks>
public sealed class ActivityLogStore
{
    public const int MaxEntries = 500;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };

    private readonly AppDataPaths _paths;
    private readonly TimeProvider _timeProvider;

    public ActivityLogStore(AppDataPaths paths, TimeProvider? timeProvider = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task AppendAsync(
        string source,
        string action,
        string summary,
        string? accountId = null,
        string? accountLabel = null,
        bool succeeded = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);

        ActivityLogEntry sanitized = new(
            _timeProvider.GetUtcNow(),
            LogScrubber.Scrub(source),
            LogScrubber.Scrub(action),
            LogScrubber.Scrub(summary),
            accountId,
            accountLabel is null ? null : LogScrubber.Scrub(accountLabel),
            succeeded);

        return NamedMutexGuard.ExecuteAsync(
            _paths.ActivityMutexName,
            "Store_ActivityMutexTimeout",
            () =>
            {
                _paths.EnsureDirectories();
                List<string> lines = ReadExistingLines();
                lines.Add(JsonSerializer.Serialize(sanitized, JsonOptions));

                if (lines.Count > MaxEntries)
                {
                    lines = lines.GetRange(lines.Count - MaxEntries, MaxEntries);
                }

                AtomicFileStorage.WriteLinesAtomically(_paths.ActivityLogPath, lines, restrictAcl: true);
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<ActivityLogEntry>> GetRecentAsync(
        string? accountId = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        int boundedLimit = Math.Clamp(limit, 1, MaxEntries);

        return NamedMutexGuard.ExecuteAsync<IReadOnlyList<ActivityLogEntry>>(
            _paths.ActivityMutexName,
            "Store_ActivityMutexTimeout",
            () =>
            {
                List<ActivityLogEntry> entries = [];
                List<string> lines = ReadExistingLines();
                for (int i = lines.Count - 1; i >= 0 && entries.Count < boundedLimit; i--)
                {
                    if (TryDeserialize(lines[i], out ActivityLogEntry? entry) && entry is not null)
                    {
                        if (!string.IsNullOrWhiteSpace(accountId)
                            && !string.Equals(entry.AccountId, accountId, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        entries.Add(entry);
                    }
                }

                return entries;
            },
            cancellationToken);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default) =>
        NamedMutexGuard.ExecuteAsync(
            _paths.ActivityMutexName,
            "Store_ActivityMutexTimeout",
            () =>
            {
                if (File.Exists(_paths.ActivityLogPath))
                {
                    File.Delete(_paths.ActivityLogPath);
                }
            },
            cancellationToken);

    private List<string> ReadExistingLines()
    {
        if (!File.Exists(_paths.ActivityLogPath))
        {
            return [];
        }

        return [.. AtomicFileStorage.ReadAllLinesShared(_paths.ActivityLogPath).Where(l => !string.IsNullOrWhiteSpace(l))];
    }

    private static bool TryDeserialize(string line, out ActivityLogEntry? entry)
    {
        try
        {
            entry = JsonSerializer.Deserialize<ActivityLogEntry>(line, JsonOptions);
            return entry is not null;
        }
        catch (JsonException)
        {
            entry = null;
            return false;
        }
    }
}
