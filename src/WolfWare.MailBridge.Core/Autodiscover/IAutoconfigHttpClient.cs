namespace WolfWare.MailBridge.Core.Autodiscover;

public interface IAutoconfigHttpClient
{
    Task<string?> GetXmlAsync(Uri url, CancellationToken cancellationToken = default);

    Task<string?> PostXmlAsync(Uri url, string xmlBody, CancellationToken cancellationToken = default);

    Task<Uri?> ResolveHttpsRedirectAsync(Uri httpUrl, CancellationToken cancellationToken = default);

    Task<Uri?> ProbeWebmailAsync(Uri url, CancellationToken cancellationToken = default);
}
