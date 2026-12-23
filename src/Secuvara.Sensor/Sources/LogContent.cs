using System.IO.Compression;
using Microsoft.Win32.SafeHandles;

namespace Secuvara.Sensor.Sources;

/// <summary>The bytes of a log file, whether it is compressed or not.</summary>
internal abstract class LogContent : IDisposable
{
    public abstract long Length { get; }

    /// <summary>Opens a file without keeping anybody from writing, renaming or deleting it.</summary>
    public static LogContent Open(string path)
    {
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return IsCompressed(path) ? new CompressedContent(handle) : new PlainContent(handle);
    }

    public static bool IsCompressed(string path) => path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase);

    /// <summary>Fills the buffer unless the content ends before.</summary>
    public abstract int Read(Span<byte> buffer, long offset);

    /// <summary>Returns the offset after the last complete line.</summary>
    public abstract long FindEnd();

    public abstract void Dispose();
}

internal sealed class PlainContent(SafeFileHandle handle) : LogContent
{
    public override long Length => RandomAccess.GetLength(handle);

    public override int Read(Span<byte> buffer, long offset) => RandomAccess.Read(handle, buffer, offset);

    public override long FindEnd()
    {
        var buffer = new byte[64 * 1024];

        for (var end = Length; end > 0;)
        {
            var start = Math.Max(0, end - buffer.Length);
            var read = Read(buffer.AsSpan(0, (int)(end - start)), start);

            if (buffer.AsSpan(0, read).LastIndexOf((byte)'\n') is >= 0 and var index)
            {
                return start + index + 1;
            }

            end = start;
        }

        return 0;
    }

    public override void Dispose() => handle.Dispose();
}

/// <summary>
/// A file that was compressed after its rotation. It can only be unpacked from the beginning, so
/// reading is fast as long as the offsets do not go back further than the last read.
/// </summary>
internal sealed class CompressedContent(SafeFileHandle handle) : LogContent
{
    private byte[] _window = [];
    private int _windowLength;
    private long _windowStart;
    private GZipStream? _stream;

    /// <summary>Unknown until everything is unpacked. Such a file is complete, so it is never too short.</summary>
    public override long Length => long.MaxValue;

    /// <summary>
    /// Compares with the size that gzip writes at the end, to avoid unpacking a file for nothing.
    /// It has only 32 bits.
    /// </summary>
    public bool EndsAt(long offset)
    {
        var size = new byte[sizeof(uint)];
        var length = RandomAccess.GetLength(handle);

        return length > size.Length
            && RandomAccess.Read(handle, size, length - size.Length) == size.Length
            && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(size) == unchecked((uint)offset);
    }

    public override int Read(Span<byte> buffer, long offset)
    {
        if (_stream is null || offset < _windowStart)
        {
            _stream?.Dispose();
            _stream = new GZipStream(new HandleStream(handle), CompressionMode.Decompress);
            _windowStart = 0;
            _windowLength = 0;
        }

        if (_window.Length < buffer.Length)
        {
            Array.Resize(ref _window, buffer.Length);
        }

        while (true)
        {
            var skipped = (int)Math.Min(offset - _windowStart, _windowLength);
            _window.AsSpan(skipped, _windowLength - skipped).CopyTo(_window);
            _windowStart += skipped;
            _windowLength -= skipped;

            if (_windowStart == offset && _windowLength >= buffer.Length)
            {
                break;
            }

            var read = Unpack(_window.AsSpan(_windowLength));

            if (read == 0)
            {
                break;
            }

            _windowLength += read;
        }

        if (_windowStart < offset)
        {
            return 0;
        }

        var count = Math.Min(buffer.Length, _windowLength);
        _window.AsSpan(0, count).CopyTo(buffer);
        return count;
    }

    public override long FindEnd()
    {
        var buffer = new byte[64 * 1024];
        long end = 0;

        for (long offset = 0; Read(buffer, offset) is > 0 and var read; offset += read)
        {
            if (buffer.AsSpan(0, read).LastIndexOf((byte)'\n') is >= 0 and var index)
            {
                end = offset + index + 1;
            }
        }

        return end;
    }

    public override void Dispose()
    {
        _stream?.Dispose();
        handle.Dispose();
    }

    private int Unpack(Span<byte> buffer)
    {
        try
        {
            return _stream!.Read(buffer);
        }
        catch (InvalidDataException)
        {
            // Damaged or still being written. What came before is good.
            return 0;
        }
    }

    /// <summary>Reads from the beginning of a file without owning its handle.</summary>
    private sealed class HandleStream(SafeFileHandle handle) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var read = RandomAccess.Read(handle, buffer, Position);
            Position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
