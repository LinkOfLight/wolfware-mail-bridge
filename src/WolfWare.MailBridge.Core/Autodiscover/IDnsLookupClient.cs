namespace WolfWare.MailBridge.Core.Autodiscover;

public interface IDnsLookupClient
{
    Task<IReadOnlyList<SrvRecord>> QuerySrvAsync(string query, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> QueryMxAsync(string domain, CancellationToken cancellationToken = default);

    Task<string?> QueryCnameAsync(string host, CancellationToken cancellationToken = default);
}
