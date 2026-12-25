using System.Security.Cryptography;
using System.Text;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

public sealed class WebMcpTokenStore
{
    private const string TokenPrefix = "wwmb_";
    private const string PurposeEntropy = "web-mcp-bearer-token-v1";

    private readonly AppDataPaths _paths;
    private readonly ICredentialProtector _protector;

    public WebMcpTokenStore(AppDataPaths paths, ICredentialProtector protector)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    public string? TryGetExistingToken() =>
        NamedMutexGuard.Execute(
            _paths.WebMcpTokenMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            TryReadTokenUnlocked);

    public string GetOrCreateToken() =>
        NamedMutexGuard.Execute(
            _paths.WebMcpTokenMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            () =>
            {
                string? existing = TryReadTokenUnlocked();
                if (!string.IsNullOrWhiteSpace(existing))
                {
                    return existing;
                }

                return WriteNewTokenUnlocked();
            });

    public string RotateToken() =>
        NamedMutexGuard.Execute(
            _paths.WebMcpTokenMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            WriteNewTokenUnlocked);

    public bool VerifyToken(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        string? expected = NamedMutexGuard.Execute(
            _paths.WebMcpTokenMutexName,
            AppLocalization.Get("Store_PrefsMutexTimeout"),
            TryReadTokenUnlocked);

        if (string.IsNullOrWhiteSpace(expected))
        {
            return false;
        }

        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
        byte[] candidateBytes = Encoding.UTF8.GetBytes(candidate.Trim());
        return CryptographicOperations.FixedTimeEquals(expectedBytes, candidateBytes);
    }

    private string? TryReadTokenUnlocked()
    {
        if (!File.Exists(_paths.WebMcpTokenFilePath))
        {
            return null;
        }

        try
        {
            byte[] encrypted = AtomicFileStorage.ReadAllBytesShared(_paths.WebMcpTokenFilePath);
            if (encrypted.Length == 0)
            {
                return null;
            }

            string token = _protector.Unprotect(encrypted, PurposeEntropy);
            return string.IsNullOrWhiteSpace(token) ? null : token;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string WriteNewTokenUnlocked()
    {
        _paths.EnsureDirectories();
        byte[] random = RandomNumberGenerator.GetBytes(32);
        string encoded = Convert.ToBase64String(random)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        string token = TokenPrefix + encoded;

        byte[] encrypted = _protector.Protect(token, PurposeEntropy);
        AtomicFileStorage.WriteBytesAtomically(_paths.WebMcpTokenFilePath, encrypted, restrictAcl: true);
        return token;
    }
}
