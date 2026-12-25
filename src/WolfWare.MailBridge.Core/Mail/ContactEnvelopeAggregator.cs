using MailKit;
using MimeKit;

namespace WolfWare.MailBridge.Core.Mail;

internal sealed class ContactEnvelopeAggregator
{
    private readonly string _ownEmailAddress;
    private readonly Dictionary<string, ContactAccumulator> _contacts = new(StringComparer.OrdinalIgnoreCase);

    public ContactEnvelopeAggregator(string ownEmailAddress)
    {
        _ownEmailAddress = ownEmailAddress?.Trim() ?? string.Empty;
    }

    public int ScannedMessages { get; private set; }

    public void AddSummaries(IEnumerable<IMessageSummary> summaries)
    {
        ArgumentNullException.ThrowIfNull(summaries);

        foreach (IMessageSummary summary in summaries)
        {
            ScannedMessages++;
            Envelope? envelope = summary.Envelope;
            if (envelope is null)
            {
                continue;
            }

            DateTimeOffset seenAt = (summary.InternalDate ?? summary.Date).ToUniversalTime();
            CollectAddresses(envelope.From, seenAt);
            CollectAddresses(envelope.ReplyTo, seenAt);
            CollectAddresses(envelope.To, seenAt);
            CollectAddresses(envelope.Cc, seenAt);
        }
    }

    public void AddAddress(string? displayName, string? emailAddress, DateTimeOffset seenAtUtc)
    {
        if (string.IsNullOrWhiteSpace(emailAddress))
        {
            return;
        }

        string email = emailAddress.Trim();
        if (string.Equals(email, _ownEmailAddress, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string? cleanName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        if (_contacts.TryGetValue(email, out ContactAccumulator? existing))
        {
            existing.Count++;
            if (seenAtUtc > existing.LastSeenUtc)
            {
                existing.LastSeenUtc = seenAtUtc;
                if (!string.IsNullOrWhiteSpace(cleanName))
                {
                    existing.DisplayName = cleanName;
                }
            }
            else if (string.IsNullOrWhiteSpace(existing.DisplayName) && !string.IsNullOrWhiteSpace(cleanName))
            {
                existing.DisplayName = cleanName;
            }
        }
        else
        {
            _contacts[email] = new ContactAccumulator(email, cleanName, 1, seenAtUtc);
        }
    }

    public IReadOnlyList<ContactEntryDto> BuildTopContacts(string? query, int limit)
    {
        int clampedLimit = Math.Clamp(limit, 1, 100);
        string? filter = string.IsNullOrWhiteSpace(query) ? null : query.Trim();

        IEnumerable<ContactAccumulator> items = _contacts.Values;
        if (filter is not null)
        {
            items = items.Where(c =>
                c.EmailAddress.Contains(filter, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(c.DisplayName)
                    && c.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)));
        }

        return items
            .OrderByDescending(c => c.Count)
            .ThenByDescending(c => c.LastSeenUtc)
            .Take(clampedLimit)
            .Select(c => new ContactEntryDto(c.EmailAddress, c.DisplayName, c.Count, c.LastSeenUtc))
            .ToArray();
    }

    private void CollectAddresses(InternetAddressList? list, DateTimeOffset seenAtUtc)
    {
        if (list is null || list.Count == 0)
        {
            return;
        }

        foreach (MailboxAddress mailbox in list.Mailboxes)
        {
            AddAddress(mailbox.Name, mailbox.Address, seenAtUtc);
        }
    }

    private sealed class ContactAccumulator(string emailAddress, string? displayName, int count, DateTimeOffset lastSeenUtc)
    {
        public string EmailAddress { get; } = emailAddress;
        public string? DisplayName { get; set; } = displayName;
        public int Count { get; set; } = count;
        public DateTimeOffset LastSeenUtc { get; set; } = lastSeenUtc;
    }
}
