using System.Globalization;
using MailKit;
using MailKit.Search;
using MimeKit;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Mail;

internal static class ImapMessageMapper
{
    public static SearchQuery BuildSearchQuery(EmailSearchQuery query)
    {
        SearchQuery current = SearchQuery.All;

        if (!string.IsNullOrWhiteSpace(query.From))
        {
            current = current.And(SearchQuery.FromContains(query.From.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(query.To))
        {
            current = current.And(SearchQuery.ToContains(query.To.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(query.Subject))
        {
            current = current.And(SearchQuery.SubjectContains(query.Subject.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            current = current.And(SearchQuery.BodyContains(query.Text.Trim()));
        }

        if (query.Since is not null)
        {
            current = current.And(SearchQuery.DeliveredAfter(query.Since.Value.UtcDateTime));
        }

        if (query.Before is not null)
        {
            current = current.And(SearchQuery.DeliveredBefore(query.Before.Value.UtcDateTime));
        }

        if (query.IsUnread is true)
        {
            current = current.And(SearchQuery.NotSeen);
        }
        else if (query.IsUnread is false)
        {
            current = current.And(SearchQuery.Seen);
        }

        if (query.IsFlagged is true)
        {
            current = current.And(SearchQuery.Flagged);
        }
        else if (query.IsFlagged is false)
        {
            current = current.And(SearchQuery.NotFlagged);
        }

        return current;
    }

    public static EmailSummaryDto MapSummary(string folderName, IMessageSummary summary, bool hasAttachments)
    {
        MessageFlags flags = summary.Flags ?? MessageFlags.None;
        string from = summary.Envelope?.From?.ToString() ?? string.Empty;
        string[] to = summary.Envelope?.To?.Select(a => a.ToString()).ToArray() ?? [];

        return new EmailSummaryDto(
            Uid: summary.UniqueId.Id,
            Folder: folderName,
            MessageId: summary.Envelope?.MessageId,
            Subject: summary.Envelope?.Subject ?? AppLocalization.Get("Mail_NoSubject"),
            From: from,
            To: to,
            DateUtc: (summary.InternalDate ?? summary.Date).ToUniversalTime(),
            IsRead: flags.HasFlag(MessageFlags.Seen),
            IsFlagged: flags.HasFlag(MessageFlags.Flagged),
            IsDraft: flags.HasFlag(MessageFlags.Draft),
            HasAttachments: hasAttachments,
            SizeBytes: summary.Size ?? 0L);
    }

    public static async Task<IReadOnlyList<AttachmentInfoDto>> FetchAttachmentListAsync(
        IMailFolder folder,
        UniqueId uniqueId,
        CancellationToken cancellationToken)
    {
        IList<IMessageSummary> summaries = await folder
            .FetchAsync([uniqueId], MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure, cancellationToken)
            .ConfigureAwait(false);

        IMessageSummary summary = summaries.FirstOrDefault()
            ?? throw new InvalidOperationException(AppLocalization.Format("Mail_MessageNotFoundErr", uniqueId.Id, folder.FullName));

        return MapBodyStructureAttachments(summary);
    }

    public static async Task<EmailDetailDto> FetchEmailDetailAsync(
        IMailFolder folder,
        UniqueId uniqueId,
        CancellationToken cancellationToken)
    {
        MessageSummaryItems items = MessageSummaryItems.UniqueId
            | MessageSummaryItems.Flags
            | MessageSummaryItems.Envelope
            | MessageSummaryItems.InternalDate
            | MessageSummaryItems.References
            | MessageSummaryItems.Size
            | MessageSummaryItems.BodyStructure;

        IList<IMessageSummary> summaryList = await folder
            .FetchAsync([uniqueId], items, cancellationToken)
            .ConfigureAwait(false);

        IMessageSummary? summary = summaryList.FirstOrDefault();
        if (summary is null)
        {
            throw new InvalidOperationException(AppLocalization.Format("Mail_MessageNotFoundErr", uniqueId.Id, folder.FullName));
        }

        // Descargar solo partes de texto vía BodyStructure (cero descarga de adjuntos binarios a RAM)
        if (summary.Body is not null && summary.Envelope is not null)
        {
            return await BuildDetailFromSummaryAsync(folder, uniqueId, summary, cancellationToken).ConfigureAwait(false);
        }

        // Fallback acotado solo si el servidor no entregó BodyStructure
        if (summary.Size is long rawSize && rawSize > AttachmentPathGuard.DefaultMaxAttachmentBytes)
        {
            string maxMb = (AttachmentPathGuard.DefaultMaxAttachmentBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
            throw new InvalidOperationException(AppLocalization.Format("Attach_TooLarge", maxMb));
        }

        MessageFlags flags = summary.Flags ?? MessageFlags.None;
        using MimeMessage message = await FetchFullMessageOrThrowAsync(folder, uniqueId, cancellationToken).ConfigureAwait(false);
        List<AttachmentInfoDto> attachments = [];
        int index = 1;
        foreach (MimeEntity entity in message.Attachments)
        {
            string fileName = GetAttachmentFileName(entity, index);
            long size = EstimateAttachmentSize(entity);
            bool isInline = string.Equals(entity.ContentDisposition?.Disposition, ContentDisposition.Inline, StringComparison.OrdinalIgnoreCase);
            attachments.Add(new AttachmentInfoDto(index.ToString(CultureInfo.InvariantCulture), fileName, entity.ContentType.MimeType, size, isInline));
            index++;
        }

        return new EmailDetailDto(
            Uid: uniqueId.Id,
            Folder: folder.FullName,
            MessageId: message.MessageId,
            InReplyTo: message.InReplyTo,
            References: [.. message.References],
            Subject: message.Subject ?? AppLocalization.Get("Mail_NoSubject"),
            From: message.From.ToString(),
            To: [.. message.To.Select(a => a.ToString())],
            Cc: [.. message.Cc.Select(a => a.ToString())],
            DateUtc: message.Date.ToUniversalTime(),
            IsRead: flags.HasFlag(MessageFlags.Seen),
            IsFlagged: flags.HasFlag(MessageFlags.Flagged),
            IsDraft: flags.HasFlag(MessageFlags.Draft),
            PlainTextBody: MimeMessageBuilder.ExtractPlainText(message),
            Attachments: attachments,
            Bcc: [.. message.Bcc.Select(a => a.ToString())]);
    }

    public static BodyPartBasic? FindBodyPartAttachment(IReadOnlyList<BodyPartBasic> attachments, string selector)
    {
        string trimmed = selector.Trim();
        if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oneBasedIndex)
            && oneBasedIndex >= 1
            && oneBasedIndex <= attachments.Count)
        {
            return attachments[oneBasedIndex - 1];
        }

        for (int i = 0; i < attachments.Count; i++)
        {
            string name = GetBodyPartFileName(attachments[i], i + 1);
            if (string.Equals(name, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(attachments[i].PartSpecifier, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return attachments[i];
            }
        }

        return null;
    }

    public static List<BodyPartBasic> GetBodyStructureAttachments(IMessageSummary summary) =>
        summary.Attachments.OfType<BodyPartBasic>().ToList();

    public static string GetBodyPartFileName(BodyPartBasic part, int fallbackIndex) =>
        !string.IsNullOrWhiteSpace(part.FileName)
            ? part.FileName
            : $"attachment-{fallbackIndex}.bin";

    public static string GetAttachmentFileName(MimeEntity entity, int fallbackIndex) =>
        entity switch
        {
            MimePart part when !string.IsNullOrWhiteSpace(part.FileName) => part.FileName,
            MessagePart msgPart when !string.IsNullOrWhiteSpace(msgPart.ContentDisposition?.FileName) => msgPart.ContentDisposition.FileName,
            _ => $"attachment-{fallbackIndex}.bin",
        };

    public static long EstimateAttachmentSize(MimeEntity entity)
    {
        if (entity.ContentDisposition?.Size is long declared && declared >= 0)
        {
            return declared;
        }

        if (entity is MimePart part && part.Content is not null)
        {
            using Stream stream = part.Content.Open();
            if (stream.CanSeek)
            {
                return stream.Length;
            }
        }

        return 0;
    }

    private static async Task<EmailDetailDto> BuildDetailFromSummaryAsync(
        IMailFolder folder,
        UniqueId uniqueId,
        IMessageSummary summary,
        CancellationToken cancellationToken)
    {
        MessageFlags flags = summary.Flags ?? MessageFlags.None;
        Envelope env = summary.Envelope!;
        string bodyText = await FetchBodyTextOnlyAsync(folder, uniqueId, summary, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<AttachmentInfoDto> attachments = MapBodyStructureAttachments(summary);

        return new EmailDetailDto(
            Uid: uniqueId.Id,
            Folder: folder.FullName,
            MessageId: env.MessageId,
            InReplyTo: env.InReplyTo,
            References: summary.References is not null ? [.. summary.References] : [],
            Subject: env.Subject ?? AppLocalization.Get("Mail_NoSubject"),
            From: env.From?.ToString() ?? string.Empty,
            To: env.To?.Select(a => a.ToString()).ToArray() ?? [],
            Cc: env.Cc?.Select(a => a.ToString()).ToArray() ?? [],
            DateUtc: (summary.InternalDate ?? summary.Date).ToUniversalTime(),
            IsRead: flags.HasFlag(MessageFlags.Seen),
            IsFlagged: flags.HasFlag(MessageFlags.Flagged),
            IsDraft: flags.HasFlag(MessageFlags.Draft),
            PlainTextBody: MimeMessageBuilder.TruncateBodyIfExcessive(bodyText),
            Attachments: attachments,
            Bcc: env.Bcc?.Select(a => a.ToString()).ToArray() ?? []);
    }

    private static async Task<string> FetchBodyTextOnlyAsync(
        IMailFolder folder,
        UniqueId uniqueId,
        IMessageSummary summary,
        CancellationToken cancellationToken)
    {
        BodyPartText? targetPart = summary.TextBody ?? summary.HtmlBody;
        if (targetPart is null)
        {
            return string.Empty;
        }

        using MimeEntity entity = await folder.GetBodyPartAsync(uniqueId, targetPart, cancellationToken).ConfigureAwait(false);
        if (entity is not TextPart textPart)
        {
            return string.Empty;
        }

        string raw = textPart.Text ?? string.Empty;
        return textPart.IsHtml
            ? MimeMessageBuilder.ConvertHtmlToPlainText(raw)
            : raw.Trim();
    }

    private static List<AttachmentInfoDto> MapBodyStructureAttachments(IMessageSummary summary)
    {
        List<BodyPartBasic> parts = GetBodyStructureAttachments(summary);
        List<AttachmentInfoDto> result = new(parts.Count);
        for (int i = 0; i < parts.Count; i++)
        {
            BodyPartBasic part = parts[i];
            string fileName = GetBodyPartFileName(part, i + 1);
            bool isInline = string.Equals(part.ContentDisposition?.Disposition, ContentDisposition.Inline, StringComparison.OrdinalIgnoreCase);
            long size = part.ContentDisposition?.Size is long dispSize && dispSize >= 0 ? dispSize : part.Octets;
            result.Add(new AttachmentInfoDto(
                (i + 1).ToString(CultureInfo.InvariantCulture),
                fileName,
                part.ContentType.MimeType,
                size,
                isInline));
        }

        return result;
    }

    private static async Task<MimeMessage> FetchFullMessageOrThrowAsync(
        IMailFolder folder,
        UniqueId uniqueId,
        CancellationToken cancellationToken)
    {
        try
        {
            return await folder.GetMessageAsync(uniqueId, cancellationToken).ConfigureAwait(false);
        }
        catch (MessageNotFoundException ex)
        {
            throw new InvalidOperationException(
                AppLocalization.Format("Mail_MessageNotFoundErr", uniqueId.Id, folder.FullName),
                ex);
        }
    }
}
