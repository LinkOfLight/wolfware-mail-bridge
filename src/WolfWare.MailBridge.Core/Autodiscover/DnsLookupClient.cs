using DnsClient;

namespace WolfWare.MailBridge.Core.Autodiscover;

public sealed class DnsLookupClient : IDnsLookupClient
{
    private readonly LookupClient _client;

    public DnsLookupClient()
    {
        LookupClientOptions options = new()
        {
            Timeout = TimeSpan.FromSeconds(4),
            Retries = 1,
            UseCache = true,
            ThrowDnsErrors = false,
        };
        _client = new LookupClient(options);
    }

    public async Task<IReadOnlyList<SrvRecord>> QuerySrvAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        try
        {
            IDnsQueryResponse response = await _client
                .QueryAsync(query, QueryType.SRV, QueryClass.IN, cancellationToken)
                .ConfigureAwait(false);

            if (response.HasError)
            {
                return [];
            }

            return response.Answers
                .SrvRecords()
                .Select(r => new SrvRecord(
                    r.Target.Value.TrimEnd('.'),
                    r.Port,
                    r.Priority,
                    r.Weight))
                .Where(r => !string.IsNullOrWhiteSpace(r.Target) && r.Target != "." && r.Port is > 0 and <= 65535)
                .OrderBy(r => r.Priority)
                .ThenByDescending(r => r.Weight)
                .ToArray();
        }
        catch (DnsResponseException)
        {
            return [];
        }
    }

    public async Task<IReadOnlyList<string>> QueryMxAsync(string domain, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);

        try
        {
            IDnsQueryResponse response = await _client
                .QueryAsync(domain, QueryType.MX, QueryClass.IN, cancellationToken)
                .ConfigureAwait(false);

            if (response.HasError)
            {
                return [];
            }

            return response.Answers
                .MxRecords()
                .OrderBy(r => r.Preference)
                .Select(r => r.Exchange.Value.TrimEnd('.'))
                .Where(host => !string.IsNullOrWhiteSpace(host) && host != ".")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (DnsResponseException)
        {
            return [];
        }
    }

    public async Task<string?> QueryCnameAsync(string host, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);

        try
        {
            IDnsQueryResponse response = await _client
                .QueryAsync(host, QueryType.CNAME, QueryClass.IN, cancellationToken)
                .ConfigureAwait(false);

            if (response.HasError)
            {
                return null;
            }

            string? target = response.Answers
                .CnameRecords()
                .Select(r => r.CanonicalName.Value.TrimEnd('.'))
                .LastOrDefault(name => !string.IsNullOrWhiteSpace(name) && name != ".");

            return string.Equals(target, host.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase)
                ? null
                : target;
        }
        catch (DnsResponseException)
        {
            return null;
        }
    }
}
