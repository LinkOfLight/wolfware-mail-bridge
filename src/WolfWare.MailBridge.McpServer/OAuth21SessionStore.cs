using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.McpServer;

internal sealed record OAuthRegisteredClient(
    string ClientId,
    string ClientName,
    IReadOnlyList<string> RedirectUris,
    DateTimeOffset CreatedAtUtc);

internal sealed record OAuthAuthorizationCode(
    string Code,
    string ClientId,
    string RedirectUri,
    string CodeChallenge,
    string? Resource,
    string? ProfileId,
    bool IsMasterToken,
    DateTimeOffset ExpiresAtUtc);

internal sealed record OAuthIssuedTokens(
    string AccessToken,
    string RefreshToken,
    int ExpiresInSeconds,
    string Scope);

internal sealed class OAuth21SessionStore
{
    private const string AccessTokenPrefix = "wwmb_at_";
    private const string RefreshTokenPrefix = "wwmb_rt_";
    private const string SessionEncryptionPurpose = "oauth21-sessions-v1";
    private const int MaxStoredClients = 64;
    private const int MaxStoredTokens = 256;
    private static readonly TimeSpan AuthCodeLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly AppDataPaths _paths;
    private readonly ICredentialProtector _protector;
    private readonly TimeProvider _timeProvider;
    private readonly ConcurrentDictionary<string, OAuthAuthorizationCode> _pendingCodes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _csrfTokens = new(StringComparer.Ordinal);

    public OAuth21SessionStore(
        AppDataPaths paths,
        ICredentialProtector protector,
        TimeProvider? timeProvider = null)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string IssueCsrfToken()
    {
        PruneTransient();
        string token = GenerateRandomToken(24);
        _csrfTokens[token] = _timeProvider.GetUtcNow() + TimeSpan.FromMinutes(15);
        return token;
    }

    public bool ConsumeCsrfToken(string? cookieToken, string? formToken)
    {
        PruneTransient();
        if (string.IsNullOrWhiteSpace(cookieToken) || string.IsNullOrWhiteSpace(formToken))
        {
            return false;
        }

        byte[] a = Encoding.UTF8.GetBytes(cookieToken.Trim());
        byte[] b = Encoding.UTF8.GetBytes(formToken.Trim());
        if (!CryptographicOperations.FixedTimeEquals(a, b))
        {
            return false;
        }

        return _csrfTokens.TryRemove(cookieToken.Trim(), out DateTimeOffset expiresAt)
            && expiresAt > _timeProvider.GetUtcNow();
    }

    public OAuthRegisteredClient RegisterClient(string? clientName, IReadOnlyList<string> redirectUris)
    {
        ArgumentNullException.ThrowIfNull(redirectUris);
        string[] safeRedirects = redirectUris
            .Where(IsAllowedRedirectUri)
            .Distinct(StringComparer.Ordinal)
            .Take(8)
            .ToArray();

        if (safeRedirects.Length == 0)
        {
            throw new ArgumentException("At least one valid HTTPS or loopback redirect_uri is required.", nameof(redirectUris));
        }

        string safeName = string.IsNullOrWhiteSpace(clientName) ? "MCP Web Client" : clientName.Trim();
        if (safeName.Length > 100)
        {
            safeName = safeName[..100];
        }

        return NamedMutexGuard.Execute(
            _paths.OAuthSessionsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                PersistedOAuthState state = LoadStateUnlocked();
                PruneExpiredUnlocked(state);

                OAuthRegisteredClient client = new(
                    ClientId: $"wwc_{GenerateRandomToken(16)}",
                    ClientName: safeName,
                    RedirectUris: safeRedirects,
                    CreatedAtUtc: _timeProvider.GetUtcNow());

                state.Clients.Add(client);
                if (state.Clients.Count > MaxStoredClients)
                {
                    state.Clients.RemoveRange(0, state.Clients.Count - MaxStoredClients);
                }

                SaveStateUnlocked(state);
                return client;
            });
    }

    public bool ValidateClientRedirect(string? clientId, string? redirectUri)
    {
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(redirectUri))
        {
            return false;
        }

        if (!IsAllowedRedirectUri(redirectUri))
        {
            return false;
        }

        string trimmedClientId = clientId.Trim();
        string trimmedRedirect = redirectUri.Trim();

        // Clientes registrados vía RFC 7591 deben coincidir exactamente con su redirect_uri registrado
        OAuthRegisteredClient? registered = NamedMutexGuard.Execute(
            _paths.OAuthSessionsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () => LoadStateUnlocked().Clients.FirstOrDefault(c => string.Equals(c.ClientId, trimmedClientId, StringComparison.Ordinal)));

        if (registered is not null)
        {
            return registered.RedirectUris.Contains(trimmedRedirect, StringComparer.Ordinal);
        }

        // Soporte para Client ID Metadata Documents (CIMD HTTPS) y orígenes conocidos de ChatGPT/Claude
        return Uri.TryCreate(trimmedClientId, UriKind.Absolute, out Uri? cimdUri)
            && string.Equals(cimdUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
    }

    public string CreateAuthorizationCode(
        string clientId,
        string redirectUri,
        string codeChallenge,
        string? resource,
        WebMcpResolvedCaller caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        PruneTransient();

        string code = GenerateRandomToken(32);
        OAuthAuthorizationCode entry = new(
            Code: code,
            ClientId: clientId.Trim(),
            RedirectUri: redirectUri.Trim(),
            CodeChallenge: codeChallenge.Trim(),
            Resource: string.IsNullOrWhiteSpace(resource) ? null : resource.Trim(),
            ProfileId: caller.ProfileId,
            IsMasterToken: caller.ProfileId is null && caller.AllowAllAccounts,
            ExpiresAtUtc: _timeProvider.GetUtcNow() + AuthCodeLifetime);

        _pendingCodes[code] = entry;
        return code;
    }

    public OAuthIssuedTokens? ExchangeAuthorizationCode(
        string? code,
        string? clientId,
        string? redirectUri,
        string? codeVerifier)
    {
        PruneTransient();
        if (string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(clientId)
            || string.IsNullOrWhiteSpace(redirectUri)
            || string.IsNullOrWhiteSpace(codeVerifier))
        {
            return null;
        }

        // Código de un solo uso: retirar atómicamente antes de validar para prevenir replays
        if (!_pendingCodes.TryRemove(code.Trim(), out OAuthAuthorizationCode? entry))
        {
            return null;
        }

        DateTimeOffset now = _timeProvider.GetUtcNow();
        if (entry.ExpiresAtUtc <= now
            || !string.Equals(entry.ClientId, clientId.Trim(), StringComparison.Ordinal)
            || !string.Equals(entry.RedirectUri, redirectUri.Trim(), StringComparison.Ordinal)
            || !VerifyPkceS256(codeVerifier.Trim(), entry.CodeChallenge))
        {
            return null;
        }

        return IssueTokens(entry.ClientId, entry.ProfileId, entry.IsMasterToken);
    }

    public OAuthIssuedTokens? RefreshAccessToken(
        string? refreshToken,
        string? clientId,
        WebMcpClientProfileStore profileStore)
    {
        ArgumentNullException.ThrowIfNull(profileStore);
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return null;
        }

        string tokenHash = ComputeSha256Hex(refreshToken.Trim());
        return NamedMutexGuard.Execute(
            _paths.OAuthSessionsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                PersistedOAuthState state = LoadStateUnlocked();
                PruneExpiredUnlocked(state);

                int idx = state.Tokens.FindIndex(t => string.Equals(t.RefreshTokenHash, tokenHash, StringComparison.Ordinal));
                if (idx < 0)
                {
                    return null;
                }

                PersistedOAuthToken existing = state.Tokens[idx];
                DateTimeOffset now = _timeProvider.GetUtcNow();
                if (existing.RefreshExpiresAtUtc <= now)
                {
                    state.Tokens.RemoveAt(idx);
                    SaveStateUnlocked(state);
                    return null;
                }

                if (!string.IsNullOrWhiteSpace(clientId)
                    && !string.Equals(existing.ClientId, clientId.Trim(), StringComparison.Ordinal))
                {
                    return null;
                }

                // Verificar en vivo que el perfil del usuario no ha sido revocado o pausado
                if (!existing.IsMasterToken
                    && (string.IsNullOrWhiteSpace(existing.ProfileId) || profileStore.ResolveByProfileId(existing.ProfileId) is null))
                {
                    state.Tokens.RemoveAt(idx);
                    SaveStateUnlocked(state);
                    return null;
                }

                // Rotación estricta del refresh token
                state.Tokens.RemoveAt(idx);
                OAuthIssuedTokens issued = AppendIssuedTokenUnlocked(state, existing.ClientId, existing.ProfileId, existing.IsMasterToken);
                SaveStateUnlocked(state);
                return issued;
            });
    }

    public WebMcpResolvedCaller? ResolveAccessToken(
        string? accessToken,
        WebMcpClientProfileStore profileStore)
    {
        ArgumentNullException.ThrowIfNull(profileStore);
        if (string.IsNullOrWhiteSpace(accessToken)
            || !accessToken.Trim().StartsWith(AccessTokenPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        string tokenHash = ComputeSha256Hex(accessToken.Trim());
        PersistedOAuthToken? match = NamedMutexGuard.Execute(
            _paths.OAuthSessionsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                PersistedOAuthState state = LoadStateUnlocked();
                DateTimeOffset now = _timeProvider.GetUtcNow();
                return state.Tokens.FirstOrDefault(t =>
                    string.Equals(t.AccessTokenHash, tokenHash, StringComparison.Ordinal)
                    && t.AccessExpiresAtUtc > now);
            });

        if (match is null)
        {
            return null;
        }

        if (match.IsMasterToken)
        {
            return new WebMcpResolvedCaller(
                ProfileId: null,
                CallerLabel: "MCP OAuth (Master)",
                AllowAllAccounts: true,
                AllowedAccountIds: null);
        }

        return string.IsNullOrWhiteSpace(match.ProfileId)
            ? null
            : profileStore.ResolveByProfileId(match.ProfileId);
    }

    public static bool VerifyPkceS256(string codeVerifier, string expectedChallenge)
    {
        if (string.IsNullOrWhiteSpace(codeVerifier)
            || codeVerifier.Length is < 43 or > 128
            || string.IsNullOrWhiteSpace(expectedChallenge))
        {
            return false;
        }

        byte[] hash = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        string computed = Convert.ToBase64String(hash)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        byte[] computedBytes = Encoding.ASCII.GetBytes(computed);
        byte[] expectedBytes = Encoding.ASCII.GetBytes(expectedChallenge);
        return CryptographicOperations.FixedTimeEquals(computedBytes, expectedBytes);
    }

    public static bool IsAllowedRedirectUri(string? rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri)
            || !Uri.TryCreate(rawUri.Trim(), UriKind.Absolute, out Uri? uri)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return !string.IsNullOrWhiteSpace(uri.Host);
        }

        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && (string.Equals(uri.DnsSafeHost, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.DnsSafeHost, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.DnsSafeHost, "::1", StringComparison.OrdinalIgnoreCase));
    }

    private OAuthIssuedTokens IssueTokens(string clientId, string? profileId, bool isMasterToken) =>
        NamedMutexGuard.Execute(
            _paths.OAuthSessionsMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                PersistedOAuthState state = LoadStateUnlocked();
                PruneExpiredUnlocked(state);
                OAuthIssuedTokens issued = AppendIssuedTokenUnlocked(state, clientId, profileId, isMasterToken);
                SaveStateUnlocked(state);
                return issued;
            });

    private OAuthIssuedTokens AppendIssuedTokenUnlocked(
        PersistedOAuthState state,
        string clientId,
        string? profileId,
        bool isMasterToken)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        string accessToken = AccessTokenPrefix + GenerateRandomToken(32);
        string refreshToken = RefreshTokenPrefix + GenerateRandomToken(32);

        state.Tokens.Add(new PersistedOAuthToken(
            AccessTokenHash: ComputeSha256Hex(accessToken),
            RefreshTokenHash: ComputeSha256Hex(refreshToken),
            ClientId: clientId,
            ProfileId: profileId,
            IsMasterToken: isMasterToken,
            AccessExpiresAtUtc: now + AccessTokenLifetime,
            RefreshExpiresAtUtc: now + RefreshTokenLifetime));

        if (state.Tokens.Count > MaxStoredTokens)
        {
            state.Tokens.RemoveRange(0, state.Tokens.Count - MaxStoredTokens);
        }

        return new OAuthIssuedTokens(
            accessToken,
            refreshToken,
            (int)AccessTokenLifetime.TotalSeconds,
            "mcp:mail");
    }

    private void PruneTransient()
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        foreach ((string key, OAuthAuthorizationCode val) in _pendingCodes)
        {
            if (val.ExpiresAtUtc <= now)
            {
                _pendingCodes.TryRemove(key, out _);
            }
        }

        foreach ((string key, DateTimeOffset exp) in _csrfTokens)
        {
            if (exp <= now)
            {
                _csrfTokens.TryRemove(key, out _);
            }
        }
    }

    private void PruneExpiredUnlocked(PersistedOAuthState state)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        state.Tokens.RemoveAll(t => t.RefreshExpiresAtUtc <= now);
    }

    private PersistedOAuthState LoadStateUnlocked()
    {
        if (!File.Exists(_paths.OAuthSessionsFilePath))
        {
            return new PersistedOAuthState();
        }

        try
        {
            byte[] encrypted = AtomicFileStorage.ReadAllBytesShared(_paths.OAuthSessionsFilePath);
            if (encrypted.Length == 0)
            {
                return new PersistedOAuthState();
            }

            string json = _protector.Unprotect(encrypted, SessionEncryptionPurpose);
            return JsonSerializer.Deserialize<PersistedOAuthState>(json, JsonOptions) ?? new PersistedOAuthState();
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
        {
            return new PersistedOAuthState();
        }
    }

    private void SaveStateUnlocked(PersistedOAuthState state)
    {
        _paths.EnsureDirectories();
        string json = JsonSerializer.Serialize(state, JsonOptions);
        byte[] encrypted = _protector.Protect(json, SessionEncryptionPurpose);
        AtomicFileStorage.WriteBytesAtomically(_paths.OAuthSessionsFilePath, encrypted, restrictAcl: true);
    }

    private static string GenerateRandomToken(int numBytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(numBytes))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    private static string ComputeSha256Hex(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private sealed record PersistedOAuthToken(
        string AccessTokenHash,
        string RefreshTokenHash,
        string ClientId,
        string? ProfileId,
        bool IsMasterToken,
        DateTimeOffset AccessExpiresAtUtc,
        DateTimeOffset RefreshExpiresAtUtc);

    private sealed class PersistedOAuthState
    {
        public List<OAuthRegisteredClient> Clients { get; set; } = [];
        public List<PersistedOAuthToken> Tokens { get; set; } = [];
    }
}
