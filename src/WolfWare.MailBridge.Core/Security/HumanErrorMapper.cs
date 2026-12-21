using System.Net.Sockets;
using System.Security.Cryptography;
using MailKit;
using MailKit.Security;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Security;

public static class HumanErrorMapper
{
    public static string Map(Exception exception, string? context = null, AppLanguage? language = null)
    {
        ArgumentNullException.ThrowIfNull(exception);

        string prefix = string.IsNullOrWhiteSpace(context) ? string.Empty : $"{context}: ";
        string key = exception switch
        {
            MailKit.Security.AuthenticationException => "Error_AuthFailed",
            SslHandshakeException or System.Security.Authentication.AuthenticationException => "Error_TlsFailed",
            CommandException cmd when cmd.IsTransient => "Error_ServerBusy",
            CommandException => "Error_ServerRejected",
            SocketException sock when sock.SocketErrorCode is SocketError.HostNotFound or SocketError.TryAgain => "Error_HostNotFound",
            SocketException sock when sock.SocketErrorCode is SocketError.ConnectionRefused => "Error_ConnectionRefused",
            SocketException sock when sock.SocketErrorCode is SocketError.TimedOut or SocketError.NetworkUnreachable or SocketError.HostUnreachable => "Error_NetworkUnreachable",
            OperationCanceledException or TimeoutException => "Error_Timeout",
            HttpRequestException => "Error_AutoconfigHttp",
            CryptographicException => "Error_DpapiDecrypt",
            UnauthorizedAccessException => "Error_UnauthorizedFile",
            _ => "Error_Generic",
        };

        return AppLocalization.Format(key, language, prefix);
    }
}
