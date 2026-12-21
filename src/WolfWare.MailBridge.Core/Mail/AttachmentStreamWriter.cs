using System.Text;
using MimeKit;
using WolfWare.MailBridge.Core.Localization;

namespace WolfWare.MailBridge.Core.Mail;

public static class AttachmentStreamWriter
{
    public static async Task<long> WriteWithLimitAsync(
        MimeEntity entity,
        string targetPath,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            long totalWritten = 0;
            await using (FileStream fs = new(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                if (entity is MimePart part && part.Content is not null)
                {
                    await using Stream decoded = part.Content.Open();
                    byte[] buffer = new byte[81920];
                    while (true)
                    {
                        int read = await decoded.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                        if (read == 0)
                        {
                            break;
                        }

                        totalWritten += read;
                        if (totalWritten > maxBytes)
                        {
                            throw new InvalidOperationException(AppLocalization.Get("Attach_SizeExceededRuntime"));
                        }

                        await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    }
                }
                else if (entity is MessagePart msgPart && msgPart.Message is not null)
                {
                    using BoundedWriteStream bounded = new(fs, maxBytes);
                    await msgPart.Message.WriteToAsync(bounded, cancellationToken).ConfigureAwait(false);
                    totalWritten = bounded.BytesWritten;
                }
            }

            File.Move(tempPath, targetPath, overwrite: false);
            TryWriteMarkOfTheWeb(targetPath);
            return totalWritten;
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            throw;
        }
    }

    // Mark-of-the-Web (ZoneId=3 Internet) para activar SmartScreen y Vista Protegida de Office en NTFS
    private static void TryWriteMarkOfTheWeb(string targetPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            File.WriteAllText($"{targetPath}:Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n", Encoding.ASCII);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    private sealed class BoundedWriteStream : Stream
    {
        private readonly Stream _inner;
        private readonly long _maxBytes;

        public BoundedWriteStream(Stream inner, long maxBytes)
        {
            _inner = inner;
            _maxBytes = maxBytes;
        }

        public long BytesWritten { get; private set; }

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => BytesWritten;
        public override long Position
        {
            get => BytesWritten;
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) =>
            _inner.FlushAsync(cancellationToken);

        public override void Write(byte[] buffer, int offset, int count)
        {
            EnforceLimit(count);
            _inner.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            EnforceLimit(buffer.Length);
            _inner.Write(buffer);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            EnforceLimit(count);
            return _inner.WriteAsync(buffer, offset, count, cancellationToken);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            EnforceLimit(buffer.Length);
            return _inner.WriteAsync(buffer, cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        private void EnforceLimit(int incoming)
        {
            BytesWritten += incoming;
            if (BytesWritten > _maxBytes)
            {
                throw new InvalidOperationException(AppLocalization.Get("Attach_SizeExceededRuntime"));
            }
        }
    }
}
