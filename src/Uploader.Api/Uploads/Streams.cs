using System.Security.Cryptography;

namespace Uploader.Api.Uploads;

/// <summary>Read-only, forward-only base for the wrappers below.</summary>
public abstract class ReadOnlyForwardStream : Stream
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

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
}

/// <summary>Replays bytes already read for sniffing, then continues with the rest of the stream.</summary>
public sealed class PrefixedStream(ReadOnlyMemory<byte> prefix, Stream inner) : ReadOnlyForwardStream
{
    private ReadOnlyMemory<byte> _remainingPrefix = prefix;

    public override int Read(Span<byte> buffer)
    {
        if (_remainingPrefix.IsEmpty) return inner.Read(buffer);
        return TakePrefix(buffer);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_remainingPrefix.IsEmpty) return await inner.ReadAsync(buffer, cancellationToken);
        return TakePrefix(buffer.Span);
    }

    private int TakePrefix(Span<byte> buffer)
    {
        var count = Math.Min(buffer.Length, _remainingPrefix.Length);
        _remainingPrefix.Span[..count].CopyTo(buffer);
        _remainingPrefix = _remainingPrefix[count..];
        return count;
    }
}

/// <summary>
/// Counts and SHA-256 hashes everything read through it, and stops the upload as soon as
/// the size limit is passed, so an oversized file is never fully written to storage.
/// </summary>
public sealed class LimitedHashingStream(Stream inner, long maxBytes) : ReadOnlyForwardStream
{
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public long BytesRead { get; private set; }

    public bool LimitExceeded { get; private set; }

    public override int Read(Span<byte> buffer) => Track(buffer[..inner.Read(buffer)]);

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken);
        return Track(buffer.Span[..read]);
    }

    private int Track(ReadOnlySpan<byte> chunk)
    {
        BytesRead += chunk.Length;
        if (BytesRead > maxBytes)
        {
            LimitExceeded = true;
            throw new FileTooLargeException(maxBytes);
        }

        _hash.AppendData(chunk);
        return chunk.Length;
    }

    /// <summary>Lower-case hex SHA-256 of everything read so far.</summary>
    public string HashHex() => Convert.ToHexStringLower(_hash.GetCurrentHash());

    protected override void Dispose(bool disposing)
    {
        if (disposing) _hash.Dispose();
        base.Dispose(disposing);
    }
}

public sealed class FileTooLargeException(long maxBytes)
    : IOException($"The file is larger than the {maxBytes / (1024 * 1024)} MB limit.");
