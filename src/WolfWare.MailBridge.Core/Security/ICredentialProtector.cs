namespace WolfWare.MailBridge.Core.Security;

public interface ICredentialProtector
{
    byte[] Protect(string secret, string purposeKey);

    string Unprotect(byte[] protectedBytes, string purposeKey);
}
