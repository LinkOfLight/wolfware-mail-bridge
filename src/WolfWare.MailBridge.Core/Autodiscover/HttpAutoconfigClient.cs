using System.Net;
using System.Net.Sockets;
using System.Text;
using WolfWare.MailBridge.Core.Security;

namespace WolfWare.MailBridge.Core.Autodiscover;

public sealed class HttpAutoconfigClient : IAutoconfigHttpClient, IDisposable
{
    private const int MaxRedirects = 3;
    private const int MaxResponseBytes = 262_144;
    private static readonly TimeSpan BodyReadTimeout = TimeSpan.FromSeconds(5);

    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public HttpAutoconfigClient(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _httpClient = httpClient;
            _ownsClient = false;
            return;
        }

        SocketsHttpHandler handler = new()
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = ConnectValidatingPublicIpAsync,
        };

        _httpClient = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(7),
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"WolfWare-MailBridge/{MailBridgeMetadata.Version}");
        _ownsClient = true;
    }

    public async Task<string?> GetXmlAsync(Uri url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);

        using HttpResponseMessage? response = await SendFollowingSafeHttpsRedirectsAsync(
            HttpMethod.Get,
            url,
            xmlBody: null,
            cancellationToken).ConfigureAwait(false);

        return await ReadBoundedUtf8BodyAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> PostXmlAsync(Uri url, string xmlBody, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentException.ThrowIfNullOrWhiteSpace(xmlBody);

        using HttpResponseMessage? response = await SendFollowingSafeHttpsRedirectsAsync(
            HttpMethod.Post,
            url,
            xmlBody,
            cancellationToken).ConfigureAwait(false);

        return await ReadBoundedUtf8BodyAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Uri?> ResolveHttpsRedirectAsync(Uri httpUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(httpUrl);

        // Permite únicamente descubrir una redirección explícita HTTP -> HTTPS pública (estándar Outlook/Autoconfig);
        // jamás lee ni devuelve contenido en texto plano por HTTP.
        if (!httpUrl.IsAbsoluteUri
            || !string.Equals(httpUrl.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(httpUrl.UserInfo)
            || !WebmailUrlValidator.IsValidPublicMailHost(httpUrl.Host))
        {
            return null;
        }

        using HttpRequestMessage request = new(HttpMethod.Get, httpUrl);
        HttpResponseMessage response;
        try
        {
            response = await _httpClient
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        using (response)
        {
            if (!IsRedirect(response.StatusCode) || response.Headers.Location is null)
            {
                return null;
            }

            Uri? target = response.Headers.Location.IsAbsoluteUri
                ? response.Headers.Location
                : Uri.TryCreate(httpUrl, response.Headers.Location, out Uri? resolved) ? resolved : null;

            if (target is null)
            {
                return null;
            }

            WebmailUrlValidationResult validation = WebmailUrlValidator.Validate(target.AbsoluteUri, allowPrivateHosts: false);
            return validation.IsValid ? validation.NormalizedUri : null;
        }
    }

    public async Task<Uri?> ProbeWebmailAsync(Uri url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);

        using HttpResponseMessage? response = await SendFollowingSafeHttpsRedirectsAsync(
            HttpMethod.Head,
            url,
            xmlBody: null,
            cancellationToken).ConfigureAwait(false);

        if (response is not null && IsAcceptableWebmailStatus(response.StatusCode))
        {
            return response.RequestMessage?.RequestUri ?? url;
        }

        if (response?.StatusCode == HttpStatusCode.MethodNotAllowed)
        {
            using HttpResponseMessage? getResponse = await SendFollowingSafeHttpsRedirectsAsync(
                HttpMethod.Get,
                url,
                xmlBody: null,
                cancellationToken).ConfigureAwait(false);

            if (getResponse is not null && IsAcceptableWebmailStatus(getResponse.StatusCode))
            {
                return getResponse.RequestMessage?.RequestUri ?? url;
            }
        }

        return null;
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private static async Task<string?> ReadBoundedUtf8BodyAsync(
        HttpResponseMessage? response,
        CancellationToken cancellationToken)
    {
        if (response is null || !response.IsSuccessStatusCode)
        {
            return null;
        }

        if (response.Content.Headers.ContentLength is > MaxResponseBytes)
        {
            return null;
        }

        // Timeout vinculado para evitar bloqueos slowloris tras recibir cabeceras HTTP
        using CancellationTokenSource readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        readCts.CancelAfter(BodyReadTimeout);

        try
        {
            await using Stream stream = await response.Content.ReadAsStreamAsync(readCts.Token).ConfigureAwait(false);
            using MemoryStream buffer = new();
            byte[] chunk = new byte[8192];
            int totalRead = 0;

            while (true)
            {
                int read = await stream.ReadAsync(chunk, readCts.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
                if (totalRead > MaxResponseBytes)
                {
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.ToArray());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static async ValueTask<Stream> ConnectValidatingPublicIpAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        IPAddress[] addresses = await Dns
            .GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken)
            .ConfigureAwait(false);

        if (addresses.Length == 0)
        {
            throw new HttpRequestException("DNS resolution returned no addresses.");
        }

        // Validar TODAS las IPs antes de abrir ningún socket (anti-SSRF / DNS rebinding)
        foreach (IPAddress ip in addresses)
        {
            if (WebmailUrlValidator.IsPrivateOrReservedIp(ip))
            {
                throw new HttpRequestException("Blocked connection to a private or reserved network address.");
            }
        }

        // Probar todas las IPs públicas válidas (soporta fallback dual-stack IPv6 -> IPv4)
        Exception? lastError = null;
        foreach (IPAddress candidate in addresses)
        {
            Socket socket = new(candidate.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true,
            };

            try
            {
                await socket.ConnectAsync(candidate, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                socket.Dispose();
                throw;
            }
            catch (Exception ex)
            {
                socket.Dispose();
                lastError = ex;
            }
        }

        throw new HttpRequestException("Unable to connect to any resolved public address.", lastError);
    }

    private async Task<HttpResponseMessage?> SendFollowingSafeHttpsRedirectsAsync(
        HttpMethod method,
        Uri initialUri,
        string? xmlBody,
        CancellationToken cancellationToken)
    {
        Uri current = initialUri;
        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            WebmailUrlValidationResult validation = WebmailUrlValidator.Validate(current.AbsoluteUri, allowPrivateHosts: false);
            if (!validation.IsValid || validation.NormalizedUri is null)
            {
                return null;
            }

            using HttpRequestMessage request = new(method, validation.NormalizedUri);
            if (xmlBody is not null)
            {
                request.Content = new StringContent(xmlBody, Encoding.UTF8, "text/xml");
            }

            HttpResponseMessage response;
            try
            {
                response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                return null;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            if (IsRedirect(response.StatusCode) && response.Headers.Location is not null)
            {
                Uri? nextUri;
                if (response.Headers.Location.IsAbsoluteUri)
                {
                    nextUri = response.Headers.Location;
                }
                else if (!Uri.TryCreate(validation.NormalizedUri, response.Headers.Location, out nextUri))
                {
                    response.Dispose();
                    return null;
                }

                response.Dispose();
                current = nextUri;
                continue;
            }

            return response;
        }

        return null;
    }

    private static bool IsRedirect(HttpStatusCode code) =>
        code is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static bool IsAcceptableWebmailStatus(HttpStatusCode code) =>
        (int)code is >= 200 and < 400 || code == HttpStatusCode.Unauthorized;
}
