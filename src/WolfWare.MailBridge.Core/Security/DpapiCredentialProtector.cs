using System.Security.Cryptography;
using System.Text;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

public sealed class DpapiCredentialProtector : ICredentialProtector
{
    private const string EntropyPrefix = "WolfWare.MailBridge.DPAPI.v1:";

    public byte[] Protect(string secret, string purposeKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        ArgumentException.ThrowIfNullOrWhiteSpace(purposeKey);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(AppLocalization.Get("Store_DpapiWindowsOnly"));
        }

        byte[] plainBytes = Encoding.UTF8.GetBytes(secret);
        byte[] entropy = BuildEntropy(purposeKey);
        try
        {
            return ProtectedData.Protect(plainBytes, entropy, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    public string Unprotect(byte[] protectedBytes, string purposeKey)
    {
        ArgumentNullException.ThrowIfNull(protectedBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(purposeKey);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(AppLocalization.Get("Store_DpapiWindowsOnly"));
        }

        byte[] entropy = BuildEntropy(purposeKey);
        byte[] plainBytes = ProtectedData.Unprotect(protectedBytes, entropy, DataProtectionScope.CurrentUser);
        try
        {
            return Encoding.UTF8.GetString(plainBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    private static byte[] BuildEntropy(string purposeKey) =>
        Encoding.UTF8.GetBytes($"{EntropyPrefix}{purposeKey.Trim().ToLowerInvariant()}");
}
