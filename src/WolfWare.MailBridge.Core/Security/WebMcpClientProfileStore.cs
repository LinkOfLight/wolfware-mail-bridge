using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

public sealed record WebMcpAccessProfile(
    string Id,
    string Name,
    bool AllowAllAccounts,
    IReadOnlyList<string> AllowedAccountIds,
    bool IsEnabled,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastUsedAtUtc = null);

public sealed record WebMcpResolvedCaller(
    string? ProfileId,
    string CallerLabel,
    bool AllowAllAccounts,
    IReadOnlySet<string>? AllowedAccountIds)
{
    public McpCallerScope ToCallerScope() => new(CallerLabel, AllowAllAccounts ? null : AllowedAccountIds);
}

public sealed partial class WebMcpClientProfileStore
{
    private const string UserSecretPrefix = "wwmb_u_";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly AppDataPaths _paths;
    private readonly ICredentialProtector _protector;
    private readonly TimeProvider _timeProvider;

    public WebMcpClientProfileStore(
        AppDataPaths paths,
        ICredentialProtector protector,
        TimeProvider? timeProvider = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    [GeneratedRegex(@"^usr-[a-f0-9]{12}$", RegexOptions.NonBacktracking)]
    private static partial Regex ProfileIdRegex();

    public IReadOnlyList<WebMcpAccessProfile> GetAll() =>
        NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () => (IReadOnlyList<WebMcpAccessProfile>)ReadDocumentUnlocked().Profiles.ToArray());

    public WebMcpAccessProfile? GetById(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId) || !ProfileIdRegex().IsMatch(profileId))
        {
            return null;
        }

        return NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () => ReadDocumentUnlocked().Profiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.Ordinal)));
    }

    public (WebMcpAccessProfile Profile, string AccessCode) CreateProfile(
        string name,
        IReadOnlyList<string>? allowedAccountIds,
        bool allowAllAccounts = false)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException(AppLocalization.Get("WebMcp_ProfileNameRequired"), nameof(name));
        }

        string[] normalizedAccounts = allowAllAccounts
            ? []
            : (allowedAccountIds ?? [])
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        if (!allowAllAccounts && normalizedAccounts.Length == 0)
        {
            throw new ArgumentException(AppLocalization.Get("WebMcp_ProfileAccountRequired"), nameof(allowedAccountIds));
        }

        return NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                _paths.EnsureDirectories();
                WebClientsDocument doc = ReadDocumentUnlocked();

                string id = $"usr-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}";
                string secret = GenerateSecretCode();
                WebMcpAccessProfile profile = new(
                    Id: id,
                    Name: name.Trim(),
                    AllowAllAccounts: allowAllAccounts,
                    AllowedAccountIds: normalizedAccounts,
                    IsEnabled: true,
                    CreatedAtUtc: _timeProvider.GetUtcNow(),
                    LastUsedAtUtc: null);

                SaveProfileSecretUnlocked(id, secret);
                doc.Profiles.Add(profile);
                WriteDocumentUnlocked(doc);
                return (profile, secret);
            });
    }

    public string? GetAccessCode(string profileId)
    {
        ValidateProfileId(profileId);
        return NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () => TryReadProfileSecretUnlocked(profileId));
    }

    public string RotateAccessCode(string profileId)
    {
        ValidateProfileId(profileId);
        return NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                WebClientsDocument doc = ReadDocumentUnlocked();
                if (!doc.Profiles.Any(p => string.Equals(p.Id, profileId, StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(AppLocalization.Get("WebMcp_ProfileNotFound"));
                }

                string nextSecret = GenerateSecretCode();
                SaveProfileSecretUnlocked(profileId, nextSecret);
                return nextSecret;
            });
    }

    public bool SetEnabled(string profileId, bool isEnabled)
    {
        ValidateProfileId(profileId);
        return NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                WebClientsDocument doc = ReadDocumentUnlocked();
                int idx = doc.Profiles.FindIndex(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
                if (idx < 0)
                {
                    return false;
                }

                doc.Profiles[idx] = doc.Profiles[idx] with { IsEnabled = isEnabled };
                WriteDocumentUnlocked(doc);
                return true;
            });
    }

    public bool DeleteProfile(string profileId)
    {
        ValidateProfileId(profileId);
        return NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                WebClientsDocument doc = ReadDocumentUnlocked();
                int removed = doc.Profiles.RemoveAll(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
                if (removed == 0)
                {
                    return false;
                }

                WriteDocumentUnlocked(doc);
                string secretPath = GetSecretPath(profileId);
                if (File.Exists(secretPath))
                {
                    File.Delete(secretPath);
                }

                return true;
            });
    }

    public WebMcpResolvedCaller? ResolveByProfileId(string profileId)
    {
        WebMcpAccessProfile? profile = GetById(profileId);
        if (profile is null || !profile.IsEnabled)
        {
            return null;
        }

        return BuildResolvedCaller(profile);
    }

    public WebMcpResolvedCaller? ResolveByAccessCode(string? candidate, WebMcpTokenStore masterTokenStore)
    {
        ArgumentNullException.ThrowIfNull(masterTokenStore);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return null;
        }

        string trimmed = candidate.Trim();
        byte[] candidateBytes = Encoding.UTF8.GetBytes(trimmed);

        WebMcpResolvedCaller? matchedProfile = NamedMutexGuard.Execute(
            _paths.WebClientsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                WebClientsDocument doc = ReadDocumentUnlocked();
                for (int i = 0; i < doc.Profiles.Count; i++)
                {
                    WebMcpAccessProfile profile = doc.Profiles[i];
                    if (!profile.IsEnabled)
                    {
                        continue;
                    }

                    string? expected = TryReadProfileSecretUnlocked(profile.Id);
                    if (string.IsNullOrWhiteSpace(expected))
                    {
                        continue;
                    }

                    byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
                    if (CryptographicOperations.FixedTimeEquals(expectedBytes, candidateBytes))
                    {
                        doc.Profiles[i] = profile with { LastUsedAtUtc = _timeProvider.GetUtcNow() };
                        WriteDocumentUnlocked(doc);
                        return BuildResolvedCaller(doc.Profiles[i]);
                    }
                }

                return null;
            });

        if (matchedProfile is not null)
        {
            return matchedProfile;
        }

        // Compatibilidad con el token maestro del propietario (solo si coincide en tiempo constante)
        if (masterTokenStore.VerifyToken(trimmed))
        {
            return new WebMcpResolvedCaller(
                ProfileId: null,
                CallerLabel: "MCP Web (Master)",
                AllowAllAccounts: true,
                AllowedAccountIds: null);
        }

        return null;
    }

    private static WebMcpResolvedCaller BuildResolvedCaller(WebMcpAccessProfile profile)
    {
        IReadOnlySet<string>? allowed = profile.AllowAllAccounts
            ? null
            : new HashSet<string>(profile.AllowedAccountIds, StringComparer.OrdinalIgnoreCase);

        return new WebMcpResolvedCaller(
            ProfileId: profile.Id,
            CallerLabel: $"MCP Web · {profile.Name}",
            AllowAllAccounts: profile.AllowAllAccounts,
            AllowedAccountIds: allowed);
    }

    private static string GenerateSecretCode()
    {
        byte[] random = RandomNumberGenerator.GetBytes(32);
        string encoded = Convert.ToBase64String(random)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        return UserSecretPrefix + encoded;
    }

    private static void ValidateProfileId(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId) || !ProfileIdRegex().IsMatch(profileId))
        {
            throw new ArgumentException(AppLocalization.Get("WebMcp_ProfileNotFound"), nameof(profileId));
        }
    }

    private string GetSecretPath(string profileId) =>
        Path.Combine(_paths.SecretsDirectory, $"web-client-{profileId}.dpapi");

    private void SaveProfileSecretUnlocked(string profileId, string secret)
    {
        _paths.EnsureDirectories();
        byte[] encrypted = _protector.Protect(secret, $"web-client:{profileId}");
        AtomicFileStorage.WriteBytesAtomically(GetSecretPath(profileId), encrypted, restrictAcl: true);
    }

    private string? TryReadProfileSecretUnlocked(string profileId)
    {
        string path = GetSecretPath(profileId);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            byte[] encrypted = AtomicFileStorage.ReadAllBytesShared(path);
            if (encrypted.Length == 0)
            {
                return null;
            }

            string plain = _protector.Unprotect(encrypted, $"web-client:{profileId}");
            return string.IsNullOrWhiteSpace(plain) ? null : plain;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private WebClientsDocument ReadDocumentUnlocked()
    {
        if (!File.Exists(_paths.WebClientsFilePath))
        {
            return new WebClientsDocument();
        }

        try
        {
            string json = AtomicFileStorage.ReadAllTextShared(_paths.WebClientsFilePath);
            return JsonSerializer.Deserialize<WebClientsDocument>(json, JsonOptions) ?? new WebClientsDocument();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return new WebClientsDocument();
        }
    }

    private void WriteDocumentUnlocked(WebClientsDocument doc)
    {
        _paths.EnsureDirectories();
        string json = JsonSerializer.Serialize(doc, JsonOptions);
        AtomicFileStorage.WriteTextAtomically(_paths.WebClientsFilePath, json, restrictAcl: true);
    }

    private sealed class WebClientsDocument
    {
        public int SchemaVersion { get; set; } = 1;
        public List<WebMcpAccessProfile> Profiles { get; set; } = [];
    }
}
