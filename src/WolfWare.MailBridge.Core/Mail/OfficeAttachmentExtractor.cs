using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Mail;

internal static class OfficeAttachmentExtractor
{
    private const long MaxCumulativeUncompressedBytes = 16 * 1024 * 1024;
    private const int MaxXlsxSheets = 10;
    private const int MaxSharedStrings = 100_000;

    private static readonly XmlReaderSettings SafeXmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        MaxCharactersInDocument = 16_000_000,
    };

    public static ReadAttachmentResultDto ExtractDocx(string fileName, string mime, byte[] bytes, int maxChars)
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

            ZipBudget budget = new(MaxCumulativeUncompressedBytes);
            StringBuilder sb = new();
            using Stream raw = docEntry.Open();
            using BoundedReadStream bounded = new(raw, budget);
            using XmlReader reader = XmlReader.Create(bounded, SafeXmlSettings);

            bool insideText = false;
            while (reader.Read() && sb.Length <= maxChars + 1)
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        switch (reader.LocalName)
                        {
                            case "t":
                                insideText = !reader.IsEmptyElement;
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

                        break;

                    case XmlNodeType.Text:
                    case XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.CDATA:
                        if (insideText)
                        {
                            sb.Append(reader.Value);
                        }

                        break;

                    case XmlNodeType.EndElement:
                        if (reader.LocalName == "t")
                        {
                            insideText = false;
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

    public static ReadAttachmentResultDto ExtractXlsx(string fileName, string mime, byte[] bytes, int maxChars)
    {
        try
        {
            using MemoryStream ms = new(bytes, writable: false);
            using ZipArchive archive = new(ms, ZipArchiveMode.Read, leaveOpen: false);
            ZipBudget budget = new(MaxCumulativeUncompressedBytes);

            List<string> sharedStrings = ReadXlsxSharedStrings(archive, budget);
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
                AppendXlsxSheetRows(sheet, budget, sharedStrings, sb, maxChars);
            }

            return BuildTextResult(fileName, mime, bytes.Length, sb.ToString().Trim(), maxChars);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or InvalidOperationException or IOException)
        {
            return BuildUnsupportedResult(fileName, mime, bytes.Length, "Attach_OfficeReadFailed");
        }
    }

    private static List<string> ReadXlsxSharedStrings(ZipArchive archive, ZipBudget budget)
    {
        List<string> strings = [];
        ZipArchiveEntry? entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null)
        {
            return strings;
        }

        using Stream raw = entry.Open();
        using BoundedReadStream bounded = new(raw, budget);
        using XmlReader reader = XmlReader.Create(bounded, SafeXmlSettings);

        StringBuilder? currentItem = null;
        bool insideText = false;

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (reader.LocalName == "si")
                    {
                        if (strings.Count >= MaxSharedStrings)
                        {
                            return strings;
                        }

                        if (reader.IsEmptyElement)
                        {
                            strings.Add(string.Empty);
                            currentItem = null;
                        }
                        else
                        {
                            currentItem = new StringBuilder();
                        }
                    }
                    else if (reader.LocalName == "t" && currentItem is not null)
                    {
                        insideText = !reader.IsEmptyElement;
                    }

                    break;

                case XmlNodeType.Text:
                case XmlNodeType.SignificantWhitespace:
                case XmlNodeType.CDATA:
                    if (insideText && currentItem is not null)
                    {
                        currentItem.Append(reader.Value);
                    }

                    break;

                case XmlNodeType.EndElement:
                    if (reader.LocalName == "t")
                    {
                        insideText = false;
                    }
                    else if (reader.LocalName == "si" && currentItem is not null)
                    {
                        strings.Add(currentItem.ToString());
                        currentItem = null;
                        insideText = false;
                    }

                    break;
            }
        }

        return strings;
    }

    private static void AppendXlsxSheetRows(
        ZipArchiveEntry sheetEntry,
        ZipBudget budget,
        IReadOnlyList<string> sharedStrings,
        StringBuilder sb,
        int maxChars)
    {
        using Stream raw = sheetEntry.Open();
        using BoundedReadStream bounded = new(raw, budget);
        using XmlReader reader = XmlReader.Create(bounded, SafeXmlSettings);

        List<string> rowCells = [];
        string? cellType = null;
        StringBuilder? cellBuffer = null;
        bool captureValue = false;
        bool captureInlineText = false;

        while (reader.Read() && sb.Length <= maxChars + 1)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    switch (reader.LocalName)
                    {
                        case "row":
                            rowCells.Clear();
                            break;
                        case "c":
                            cellType = reader.GetAttribute("t");
                            cellBuffer = reader.IsEmptyElement ? null : new StringBuilder();
                            captureValue = false;
                            captureInlineText = false;
                            break;
                        case "v":
                            if (cellBuffer is not null)
                            {
                                captureValue = !reader.IsEmptyElement;
                            }

                            break;
                        case "t":
                            if (cellBuffer is not null
                                && string.Equals(cellType, "inlineStr", StringComparison.OrdinalIgnoreCase))
                            {
                                captureInlineText = !reader.IsEmptyElement;
                            }

                            break;
                    }

                    break;

                case XmlNodeType.Text:
                case XmlNodeType.SignificantWhitespace:
                case XmlNodeType.CDATA:
                    if ((captureValue || captureInlineText) && cellBuffer is not null)
                    {
                        cellBuffer.Append(reader.Value);
                    }

                    break;

                case XmlNodeType.EndElement:
                    switch (reader.LocalName)
                    {
                        case "v":
                            captureValue = false;
                            break;
                        case "t":
                            captureInlineText = false;
                            break;
                        case "c":
                            if (cellBuffer is not null)
                            {
                                string resolved = ResolveXlsxCellValue(cellType, cellBuffer.ToString(), sharedStrings);
                                if (!string.IsNullOrEmpty(resolved))
                                {
                                    rowCells.Add(resolved);
                                }
                            }

                            cellType = null;
                            cellBuffer = null;
                            captureValue = false;
                            captureInlineText = false;
                            break;
                        case "row":
                            if (rowCells.Count > 0)
                            {
                                sb.AppendLine(string.Join(" | ", rowCells));
                                rowCells.Clear();
                            }

                            break;
                    }

                    break;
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

    private sealed class ZipBudget(long maxTotalBytes)
    {
        private long _remaining = maxTotalBytes;

        public void Consume(int bytesRead)
        {
            _remaining -= bytesRead;
            if (_remaining < 0)
            {
                throw new InvalidOperationException("ZIP uncompressed content exceeds safe cumulative size limit.");
            }
        }
    }

    private sealed class BoundedReadStream(Stream inner, ZipBudget budget) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = inner.Read(buffer, offset, count);
            if (read > 0)
            {
                budget.Consume(read);
            }

            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = inner.Read(buffer);
            if (read > 0)
            {
                budget.Consume(read);
            }

            return read;
        }

        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
