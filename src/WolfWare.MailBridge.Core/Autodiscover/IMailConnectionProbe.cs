using WolfWare.MailBridge.Core.Accounts;

namespace WolfWare.MailBridge.Core.Autodiscover;

public interface IMailConnectionProbe
{
    Task<bool> ProbeImapEndpointAsync(ServerEndpoint endpoint, CancellationToken cancellationToken = default);

    Task<bool> ProbeSmtpEndpointAsync(ServerEndpoint endpoint, CancellationToken cancellationToken = default);

    Task<ConnectionTestResult> TestCredentialsAsync(
        ServerEndpoint imap,
        ServerEndpoint smtp,
        string username,
        string password,
        CancellationToken cancellationToken = default);
}
