using System.Globalization;
using System.Text;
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
    public const int MaxPdfPages = 200;

    private static readonly HashSet<string> PlainTextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".csv", ".tsv", ".json", ".xml", ".md", ".markdown",
        ".log", ".yml", ".yaml", ".ini", ".cfg", ".conf", ".ics", ".vcf", ".eml",
    };

    private static readonly HashSet<string> HtmlExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".html", ".htm",
    };

    public static async Task<byte[]> ReadEntityBytesBoundedAsync(
        MimeEntity entity,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (entity is MimePart mimePart && mimePart.Content is not null)
        {
            using MemoryStream rawStream = new();
            using Stream decoded = mimePart.Content.Open();
            await CopyBoundedAsync(decoded, rawStream, maxBytes, cancellationToken).ConfigureAwait(false);
            return rawStream.ToArray();
        }

        using BoundedMemoryWriteStream bounded = new(maxBytes);
        if (entity is MessagePart messagePart && messagePart.Message is not null)
        {
            await messagePart.Message.WriteToAsync(bounded, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await entity.WriteToAsync(bounded, cancellationToken).ConfigureAwait(false);
        }

        return bounded.ToArray();
    }

    public static ReadAttachmentResultDto Extract(
        string fileName,
        string contentType,
        byte[] bytes,
        int? maxChars = null,
        CancellationToken cancellationToken = default)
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
            return ExtractPdf(safeName, mime, bytes, effectiveMaxChars, cancellationToken);
        }

        // 3. Word (.docx) — OOXML nativo anti-XXE y presupuesto acumulativo anti-ZIP-bomb
        if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", StringComparison.OrdinalIgnoreCase))
        {
            return OfficeAttachmentExtractor.ExtractDocx(safeName, mime, bytes, effectiveMaxChars);
        }

        // 4. Excel (.xlsx) — OOXML nativo anti-XXE y presupuesto acumulativo anti-ZIP-bomb
        if (string.Equals(ext, ".xlsx", StringComparison.OrdinalIgnoreCase)
            || string.Equals(mime, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase))
        {
            return OfficeAttachmentExtractor.ExtractXlsx(safeName, mime, bytes, effectiveMaxChars);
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

    private static ReadAttachmentResultDto ExtractPdf(
        string fileName,
        string mime,
        byte[] bytes,
        int maxChars,
        CancellationToken cancellationToken)
    {
        try
        {
            using MemoryStream ms = new(bytes, writable: false);
            using PdfDocument document = PdfDocument.Open(ms);
            StringBuilder sb = new();
            int pageCount = document.NumberOfPages;
            bool truncated = false;
            int processedPages = 0;

            foreach (Page page in document.GetPages())
            {
                cancellationToken.ThrowIfCancellationRequested();
                processedPages++;
                if (processedPages > MaxPdfPages)
                {
                    truncated = true;
                    break;
                }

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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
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

    private sealed class BoundedMemoryWriteStream(long maxBytes) : Stream
    {
        private readonly MemoryStream _buffer = new();

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _buffer.Length;
        public override long Position
        {
            get => _buffer.Position;
            set => throw new NotSupportedException();
        }

        public byte[] ToArray() => _buffer.ToArray();

        public override void Write(byte[] buffer, int offset, int count)
        {
            EnsureCapacity(count);
            _buffer.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            EnsureCapacity(buffer.Length);
            _buffer.Write(buffer);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            EnsureCapacity(buffer.Length);
            return _buffer.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            EnsureCapacity(count);
            return _buffer.WriteAsync(buffer, offset, count, cancellationToken);
        }

        public override void Flush() => _buffer.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _buffer.Dispose();
            }

            base.Dispose(disposing);
        }

        private void EnsureCapacity(int incomingBytes)
        {
            if (_buffer.Length + incomingBytes > maxBytes)
            {
                string maxMb = (maxBytes / (1024.0 * 1024.0)).ToString("0.#", AppLocalization.CurrentCulture);
                throw new InvalidOperationException(AppLocalization.Format("Attach_TooLarge", maxMb));
            }
        }
    }
}
