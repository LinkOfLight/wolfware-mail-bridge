using System.Net;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using MailKit.Security;
using WolfWare.MailBridge.Core.Accounts;
using WolfWare.MailBridge.Core.Localization;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Autodiscover;

public sealed class MailKitConnectionProbe : IMailConnectionProbe
{
    private const int ProbeTimeoutMs = 6_000;
    private const int AuthTimeoutMs = 12_000;

    public async Task<bool> ProbeImapEndpointAsync(ServerEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!await ResolvesOnlyPublicIpsAsync(endpoint.Host, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            using ImapClient client = new()
            {
                Timeout = ProbeTimeoutMs,
                CheckCertificateRevocation = true,
            };

            await client.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                ToSecureSocketOptions(endpoint.Security),
                cancellationToken).ConfigureAwait(false);

            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<bool> ProbeSmtpEndpointAsync(ServerEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (!await ResolvesOnlyPublicIpsAsync(endpoint.Host, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            using SmtpClient client = new()
            {
                Timeout = ProbeTimeoutMs,
                CheckCertificateRevocation = true,
            };

            await client.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                ToSecureSocketOptions(endpoint.Security),
                cancellationToken).ConfigureAwait(false);

            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<ConnectionTestResult> TestCredentialsAsync(
        ServerEndpoint imap,
        ServerEndpoint smtp,
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(imap);
        ArgumentNullException.ThrowIfNull(smtp);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrEmpty(password);

        if (WebmailUrlValidator.IsAlwaysBlockedHost(imap.Host) || WebmailUrlValidator.IsAlwaysBlockedHost(smtp.Host))
        {
            string blockedMsg = AppLocalization.Get("Webmail_PrivateHostBlocked");
            return new ConnectionTestResult(false, false, false, blockedMsg, blockedMsg, blockedMsg);
        }

        Task<(bool Ok, string? Error)> imapTask = TestImapAuthAsync(imap, username, password, cancellationToken);
        Task<(bool Ok, string? Error)> smtpTask = TestSmtpAuthAsync(smtp, username, password, cancellationToken);
        await Task.WhenAll(imapTask, smtpTask).ConfigureAwait(false);

        (bool imapOk, string? imapErr) = imapTask.Result;
        (bool smtpOk, string? smtpErr) = smtpTask.Result;

        if (imapOk && smtpOk)
        {
            return new ConnectionTestResult(
                Succeeded: true,
                ImapSucceeded: true,
                SmtpSucceeded: true,
                Message: AppLocalization.Get("Probe_Success"));
        }

        string combined = (imapOk, smtpOk) switch
        {
            (false, false) => $"{imapErr} {smtpErr}".Trim(),
            (false, true) => imapErr ?? AppLocalization.Get("Probe_ImapFallbackError"),
            (true, false) => smtpErr ?? AppLocalization.Get("Probe_SmtpFallbackError"),
            _ => AppLocalization.Get("Probe_GenericError"),
        };

        return new ConnectionTestResult(
            Succeeded: false,
            ImapSucceeded: imapOk,
            SmtpSucceeded: smtpOk,
            Message: combined,
            ImapError: imapErr,
            SmtpError: smtpErr);
    }

    internal static async Task<bool> ResolvesOnlyPublicIpsAsync(string host, CancellationToken cancellationToken)
    {
        if (!WebmailUrlValidator.IsValidPublicMailHost(host))
        {
            return false;
        }

        try
        {
            IPAddress[] ips = await Dns.GetHostAddressesAsync(host.Trim().TrimEnd('.'), cancellationToken).ConfigureAwait(false);
            return ips.Length > 0 && ips.All(ip => !WebmailUrlValidator.IsPrivateOrReservedIp(ip));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    internal static SecureSocketOptions ToSecureSocketOptions(MailSecurityMode mode) =>
        mode switch
        {
            MailSecurityMode.SslTls => SecureSocketOptions.SslOnConnect,
            MailSecurityMode.StartTls => SecureSocketOptions.StartTls,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unsupported mail security mode."),
        };

    private static async Task<(bool Ok, string? Error)> TestImapAuthAsync(
        ServerEndpoint endpoint,
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        try
        {
            using ImapClient client = new()
            {
                Timeout = AuthTimeoutMs,
                CheckCertificateRevocation = true,
            };

            await client.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                ToSecureSocketOptions(endpoint.Security),
                cancellationToken).ConfigureAwait(false);

            await client.AuthenticateAsync(username, password, cancellationToken).ConfigureAwait(false);
            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return (true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (false, HumanErrorMapper.Map(ex, AppLocalization.Get("Probe_IncomingLabel")));
        }
    }

    private static async Task<(bool Ok, string? Error)> TestSmtpAuthAsync(
        ServerEndpoint endpoint,
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        try
        {
            using SmtpClient client = new()
            {
                Timeout = AuthTimeoutMs,
                CheckCertificateRevocation = true,
            };

            await client.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                ToSecureSocketOptions(endpoint.Security),
                cancellationToken).ConfigureAwait(false);

            await client.AuthenticateAsync(username, password, cancellationToken).ConfigureAwait(false);
            await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
            return (true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (false, HumanErrorMapper.Map(ex, AppLocalization.Get("Probe_OutgoingLabel")));
        }
    }
}
