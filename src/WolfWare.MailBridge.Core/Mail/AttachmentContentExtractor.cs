using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using MimeKit;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Mail;

public enum AttachmentContentKind
{
    Text = 0,
    Image = 1,
    Unsupported = 2,
}

public static class AttachmentContentExtractor
{
    public const long MaxMemoryExtractionBytes = 15 * 1024 * 1024;
    public const long MaxImageBytes = 4 * 1024 * 1024;
    public const int DefaultMaxExtractedChars = 20_000;
    public const int HardMaxExtractedChars = 80_000;
    private const long MaxUncompressedXmlEntryBytes = 10 * 1024 * 1024;
    private const int MaxXlsxSheets = 10;

    private static readonly HashSet<string> PlainTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".csv", ".tsv", ".json", ".xml", ".md", ".markdown",
        ".log", ".yml", ".yaml", ".ini", ".cfg", ".conf", ".ics", ".vcf", ".eml",
    };

    private static readonly HashSet<string> HtmlExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".html", ".htm",
    };

    private static readonly XmlReaderSettings SafeXmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        MaxCharactersInDocument = 12_000_000,
    };

    public static async Task<byte[]> ReadEntityBytesBoundedAsync(
        MimeEntity entity,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        using MemoryStream rawStream = new();

        if (entity is MimePart mimePart && mimePart.Content is not null)
        {
            using Stream decoded = mimePart.Content.Open();
            await CopyBoundedAsync(decoded, rawStream, maxBytes, cancellationToken).ConfigureAwait(false);
        }
        else if (entity is MessagePart messagePart && messagePart.Message is not null)
        {
            using MemoryStream temp = new();
            await messagePart.Message.WriteToAsync(temp, cancellationToken).ConfigureAwait(false);
            if (temp.Length > maxBytes)
            {
                string maxMb = (maxBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
                throw new InvalidOperationException(AppLocalization.Format("Attach_TooLarge", maxMb));
            }

            return temp.ToArray();
        }
        else
        {
            using MemoryStream temp = new();
            await entity.WriteToAsync(temp, cancellationToken).ConfigureAwait(false);
            if (temp.Length > maxBytes)
            {
                string maxMb = (maxBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
                throw new InvalidOperationException(AppLocalization.Format("Attach_TooLarge", maxMb));
            }

            return temp.ToArray();
        }

        return rawStream.ToArray();
    }

    public static ReadAttachmentResultDto Extract(
        string fileName,
        string contentType,
        byte[] bytes,
        int? maxChars = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        string safeName = AttachmentPathGuard.SanitizeFileName(fileName);
        string mime = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType.Trim();
        int effectiveMaxChars = Math.Clamp(maxChars ?? DefaultMaxExtractedChars, 500, HardMaxExtractedChars);
        string ext = Path.GetExtension(safeName);

        if (bytes.Length == 0)
        {
            return new ReadAttachmentResultDto(
                safeName,
                mime,
                0,
                AttachmentContentKind.Text,
                string.Empty,
                WasTruncated: false,
                PageCount: null,
                ImageBytes: null,
                ImageMimeType: null,
                Note: AppLocalization.Get("Attach_ReadEmpty"));
        }

        // 1. Imágenes binarias verificadas por magic bytes (nunca SVG ejecutable)
        string? detectedImageMime = DetectSafeImageMime(bytes);
        if (detectedImageMime is not null)
        {
            if (bytes.Length > MaxImageBytes)
            {
                string maxMb = (MaxImageBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
                return new ReadAttachmentResultDto(
                    safeName,
                    detectedImageMime,
                    bytes.Length,
                    AttachmentContentKind.Unsupported,
                    ExtractedText: null,
                    WasTruncated: false,
                    PageCount: null,
                    ImageBytes: null,
                    ImageMimeType: null,
                    Note: AppLocalization.Format("Attach_ImageTooLarge", maxMb));
            }

            return new ReadAttachmentResultDto(
                safeName,
                detectedImageMime,
                bytes.Length,
                AttachmentContentKind.Image,
                ExtractedText: null,
                WasTruncated: false,
                PageCount: null,
                ImageBytes: bytes,
                ImageMimeType: detectedImageMime,
                Note: null);
        }

        // 2. PDF (verificado por extensión/MIME o cabecera %PDF-)
        if (IsPdf(ext, mime, bytes))
        {
            return ExtractPdf(safeName, mime, bytes, effectiveMaxChars);
        }

        // 3. Word (.docx) — OOXML nativo anti-XXE y anti-ZIP-bomb
        if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", StringComparison.OrdinalIgnoreCase))
        {
            return ExtractDocx(safeName, mime, bytes, effectiveMaxChars);
        }

        // 4. Excel (.xlsx) — OOXML nativo anti-XXE y anti-ZIP-bomb
        if (string.Equals(ext, ".xlsx", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase))
        {
            return ExtractXlsx(safeName, mime, bytes, effectiveMaxChars);
        }

        // 5. HTML / texto plano / JSON / CSV / XML / Markdown
        if (HtmlExtensions.Contains(ext) || string.Equals(mime, "text/html", StringComparison.OrdinalIgnoreCase))
        {
            string rawHtml = DecodeText(bytes);
            string plain = HtmlEmailProcessor.ConvertHtmlToPlainText(rawHtml, effectiveMaxChars + 1);
            return BuildTextResult(safeName, mime, bytes.Length, plain, effectiveMaxChars);
        }

        if (PlainTextExtensions.Contains(ext)
            || mime.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/json", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/xml", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/csv", StringComparison.OrdinalIgnoreCase))
        {
            string decoded = DecodeText(bytes);
            return BuildTextResult(safeName, mime, bytes.Length, decoded, effectiveMaxChars);
        }

        return new ReadAttachmentResultDto(
            safeName,
            mime,
            bytes.Length,
            AttachmentContentKind.Unsupported,
            ExtractedText: null,
            WasTruncated: false,
            PageCount: null,
            ImageBytes: null,
            ImageMimeType: null,
            Note: AppLocalization.Format("Attach_ReadUnsupported", safeName, mime));
    }

    private static ReadAttachmentResultDto ExtractPdf(string fileName, string mime, byte[] bytes, int maxChars)
    {
        try
        {
            using MemoryStream ms = new(bytes, writable: false);
            using PdfDocument document = PdfDocument.Open(ms);
            StringBuilder sb = new();
            int pageCount = document.NumberOfPages;
            bool truncated = false;

            foreach (Page page in document.GetPages())
            {
                string pageText = ContentOrderTextExtractor.GetText(page).Trim();
                if (!string.IsNullOrEmpty(pageText))
                {
                    if (sb.Length > 0)
                    {
                        sb.AppendLine();
                        sb.AppendLine(CultureInfo.InvariantCulture, $"--- Page {page.Number} ---");
                    }

                    sb.AppendLine(pageText);
                }

                if (sb.Length > maxChars)
                {
                    truncated = true;
                    break;
                }
            }

            string text = sb.ToString().Trim();
            if (text.Length > maxChars)
            {
                text = text[..maxChars].TrimEnd();
                truncated = true;
            }

            string? note = string.IsNullOrEmpty(text)
                ? AppLocalization.Get("Attach_PdfNoExtractableText")
                : (truncated ? AppLocalization.Format("Mail_BodyTruncatedNotice", maxChars) : null);

            return new ReadAttachmentResultDto(
                fileName,
                mime,
                bytes.Length,
                AttachmentContentKind.Text,
                text,
                truncated,
                pageCount,
                ImageBytes: null,
                ImageMimeType: null,
                Note: note);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new ReadAttachmentResultDto(
                fileName,
                mime,
                bytes.Length,
                AttachmentContentKind.Unsupported,
                ExtractedText: null,
                WasTruncated: false,
                PageCount: null,
                ImageBytes: null,
                ImageMimeType: null,
                Note: AppLocalization.Get("Attach_PdfReadFailed"));
        }
    }

    private static ReadAttachmentResultDto ExtractDocx(string fileName, string mime, byte[] bytes, int maxChars)
    {
        try
        {
            using MemoryStream ms = new(bytes, writable: false);
            using ZipArchive archive = new(ms, ZipArchiveMode.Read, leaveOpen: false);
            ZipArchiveEntry? docEntry = archive.GetEntry("word/document.xml");
            if (docEntry is null)
            {
                return BuildUnsupportedResult(fileName, mime, bytes.Length, "Attach_OfficeReadFailed");
            }

            string xmlContent = ReadZipEntryBoundedText(docEntry, MaxUncompressedXmlEntryBytes);
            StringBuilder sb = new();
            using StringReader sr = new(xmlContent);
            using XmlReader reader = XmlReader.Create(sr, SafeXmlSettings);

            while (reader.Read() && sb.Length <= maxChars + 1)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                switch (reader.LocalName)
                {
                    case "t":
                        sb.Append(reader.ReadElementContentAsString());
                        break;
                    case "tab":
                        sb.Append('\t');
                        break;
                    case "br":
                    case "cr":
                        sb.AppendLine();
                        break;
                    case "p":
                    case "tr":
                        if (sb.Length > 0 && sb[^1] != '\n')
                        {
                            sb.AppendLine();
                        }

                        break;
                }
            }

            return BuildTextResult(fileName, mime, bytes.Length, sb.ToString().Trim(), maxChars);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or InvalidOperationException or IOException)
        {
            return BuildUnsupportedResult(fileName, mime, bytes.Length, "Attach_OfficeReadFailed");
        }
    }

    private static ReadAttachmentResultDto ExtractXlsx(string fileName, string mime, byte[] bytes, int maxChars)
    {
        try
        {
            using MemoryStream ms = new(bytes, writable: false);
            using ZipArchive archive = new(ms, ZipArchiveMode.Read, leaveOpen: false);

            List<string> sharedStrings = ReadXlsxSharedStrings(archive);
            ZipArchiveEntry[] sheets = archive.Entries
                .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)
                    && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                .Take(MaxXlsxSheets)
                .ToArray();

            if (sheets.Length == 0)
            {
                return BuildUnsupportedResult(fileName, mime, bytes.Length, "Attach_OfficeReadFailed");
            }

            StringBuilder sb = new();
            int sheetIndex = 0;
            foreach (ZipArchiveEntry sheet in sheets)
            {
                sheetIndex++;
                if (sb.Length > maxChars)
                {
                    break;
                }

                if (sb.Length > 0)
                {
                    sb.AppendLine();
                }

                sb.AppendLine(CultureInfo.InvariantCulture, $"--- Sheet {sheetIndex} ({Path.GetFileNameWithoutExtension(sheet.Name)}) ---");
                string xml = ReadZipEntryBoundedText(sheet, MaxUncompressedXmlEntryBytes);
                AppendXlsxSheetRows(xml, sharedStrings, sb, maxChars);
            }

            return BuildTextResult(fileName, mime, bytes.Length, sb.ToString().Trim(), maxChars);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or InvalidOperationException or IOException)
        {
            return BuildUnsupportedResult(fileName, mime, bytes.Length, "Attach_OfficeReadFailed");
        }
    }

    private static List<string> ReadXlsxSharedStrings(ZipArchive archive)
    {
        List<string> strings = [];
        ZipArchiveEntry? entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return strings;
        }

        string xml = ReadZipEntryBoundedText(entry, MaxUncompressedXmlEntryBytes);
        using StringReader sr = new(xml);
        using XmlReader reader = XmlReader.Create(sr, SafeXmlSettings);

        StringBuilder? current = null;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si")
            {
                current = new StringBuilder();
                if (reader.IsEmptyElement)
                {
                    strings.Add(string.Empty);
                    current = null;
                }
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t" && current is not null)
            {
                current.Append(reader.ReadElementContentAsString());
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "si" && current is not null)
            {
                strings.Add(current.ToString());
                current = null;
            }
        }

        return strings;
    }

    private static void AppendXlsxSheetRows(
        string sheetXml,
        IReadOnlyList<string> sharedStrings,
        StringBuilder sb,
        int maxChars)
    {
        using StringReader sr = new(sheetXml);
        using XmlReader reader = XmlReader.Create(sr, SafeXmlSettings);

        List<string> rowCells = [];
        string? cellType = null;
        string? cellValue = null;

        while (reader.Read() && sb.Length <= maxChars + 1)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                switch (reader.LocalName)
                {
                    case "row":
                        rowCells.Clear();
                        break;
                    case "c":
                        cellType = reader.GetAttribute("t");
                        cellValue = null;
                        break;
                    case "v":
                        cellValue = reader.ReadElementContentAsString();
                        break;
                    case "t":
                        if (string.Equals(cellType, "inlineStr", StringComparison.OrdinalIgnoreCase))
                        {
                            cellValue = (cellValue ?? string.Empty) + reader.ReadElementContentAsString();
                        }

                        break;
                }
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (reader.LocalName == "c")
                {
                    string resolved = ResolveXlsxCellValue(cellType, cellValue, sharedStrings);
                    if (!string.IsNullOrEmpty(resolved))
                    {
                        rowCells.Add(resolved);
                    }

                    cellType = null;
                    cellValue = null;
                }
                else if (reader.LocalName == "row" && rowCells.Count > 0)
                {
                    sb.AppendLine(string.Join(" | ", rowCells));
                    rowCells.Clear();
                }
            }
        }
    }

    private static string ResolveXlsxCellValue(
        string? cellType,
        string? rawValue,
        IReadOnlyList<string> sharedStrings)
    {
        if (string.IsNullOrEmpty(rawValue))
        {
            return string.Empty;
        }

        if (string.Equals(cellType, "s", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)
            && idx >= 0
            && idx < sharedStrings.Count)
        {
            return sharedStrings[idx];
        }

        if (string.Equals(cellType, "b", StringComparison.OrdinalIgnoreCase))
        {
            return rawValue == "1" ? "TRUE" : "FALSE";
        }

        return rawValue;
    }

    private static string ReadZipEntryBoundedText(ZipArchiveEntry entry, long maxUncompressedBytes)
    {
        if (entry.Length > maxUncompressedBytes)
        {
            throw new InvalidOperationException("ZIP entry exceeds safe uncompressed size limit.");
        }

        using Stream entryStream = entry.Open();
        using MemoryStream ms = new();
        byte[] buffer = new byte[16 * 1024];
        long total = 0;
        int read;
        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > maxUncompressedBytes)
            {
                throw new InvalidOperationException("ZIP entry exceeds safe uncompressed size limit.");
            }

            ms.Write(buffer, 0, read);
        }

        return DecodeText(ms.ToArray());
    }

    private static async Task CopyBoundedAsync(
        Stream source,
        Stream destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[32 * 1024];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                string maxMb = (maxBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
                throw new InvalidOperationException(AppLocalization.Format("Attach_TooLarge", maxMb));
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private static ReadAttachmentResultDto BuildTextResult(
        string fileName,
        string mime,
        long sizeBytes,
        string text,
        int maxChars)
    {
        bool truncated = text.Length > maxChars;
        string bounded = truncated ? text[..maxChars].TrimEnd() : text;
        string? note = truncated ? AppLocalization.Format("Mail_BodyTruncatedNotice", maxChars) : null;

        return new ReadAttachmentResultDto(
            fileName,
            mime,
            sizeBytes,
            AttachmentContentKind.Text,
            bounded,
            truncated,
            PageCount: null,
            ImageBytes: null,
            ImageMimeType: null,
            Note: note);
    }

    private static ReadAttachmentResultDto BuildUnsupportedResult(
        string fileName,
        string mime,
        long sizeBytes,
        string messageKey) =>
        new(
            fileName,
            mime,
            sizeBytes,
            AttachmentContentKind.Unsupported,
            ExtractedText: null,
            WasTruncated: false,
            PageCount: null,
            ImageBytes: null,
            ImageMimeType: null,
            Note: AppLocalization.Get(messageKey));

    private static string DecodeText(byte[] bytes)
    {
        using MemoryStream ms = new(bytes, writable: false);
        using StreamReader reader = new(ms, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static bool IsPdf(string ext, string mime, byte[] bytes)
    {
        if (bytes.Length >= 5
            && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46 && bytes[4] == 0x2D)
        {
            return true;
        }

        return string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/pdf", StringComparison.OrdinalIgnoreCase);
    }

    private static string? DetectSafeImageMime(byte[] bytes)
    {
        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return "image/png";
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (bytes.Length >= 6
            && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38
            && (bytes[4] == 0x37 || bytes[4] == 0x39) && bytes[5] == 0x61)
        {
            return "image/gif";
        }

        if (bytes.Length >= 12
            && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
            && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
        {
            return "image/webp";
        }

        return null;
    }
}
