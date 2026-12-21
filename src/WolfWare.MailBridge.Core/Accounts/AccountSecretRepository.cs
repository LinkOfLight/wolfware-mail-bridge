using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Accounts;

internal sealed class AccountSecretRepository
{
    private readonly AppDataPaths _paths;
    private readonly ICredentialProtector _protector;

    public AccountSecretRepository(AppDataPaths paths, ICredentialProtector protector)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    public void SaveSecret(string accountId, string password)
    {
        string normalizedKey = NormalizeKey(accountId);
        byte[] protectedBytes = _protector.Protect(password, normalizedKey);
        string secretPath = GetSecretFilePath(accountId);
        AtomicFileStorage.WriteBytesAtomically(secretPath, protectedBytes, restrictAcl: true, notContentIndexed: true);
    }

    public string? ReadSecret(string accountId)
    {
        string secretPath = GetSecretFilePath(accountId);
        if (!File.Exists(secretPath))
        {
            return null;
        }

        byte[] encrypted = File.ReadAllBytes(secretPath);
        return _protector.Unprotect(encrypted, NormalizeKey(accountId));
    }

    public void DeleteSecret(string accountId)
    {
        string secretPath = GetSecretFilePath(accountId);
        if (File.Exists(secretPath))
        {
            File.Delete(secretPath);
        }
    }

    public string GetSecretFilePath(string accountId)
    {
        string fullSecrets = Path.GetFullPath(_paths.SecretsDirectory);
        string candidate = Path.GetFullPath(Path.Combine(fullSecrets, $"{accountId}.dpapi"));
        string prefix = fullSecrets.EndsWith(Path.DirectorySeparatorChar)
            ? fullSecrets
            : fullSecrets + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(AppLocalization.Get("Store_SecretPathOutsideVault"));
        }

        return candidate;
    }

    private static string NormalizeKey(string accountId) =>
        accountId.Trim().ToLowerInvariant();
}
