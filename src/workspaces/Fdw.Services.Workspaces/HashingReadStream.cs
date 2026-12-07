using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Workspaces;

/// <summary>
/// A stream that hashes what is read through it (FDW-8981), so the hash of a file is known when the store has finished reading it, without holding the file.
/// </summary>
/// <remarks>
/// The file store's own hash is optional (<c>ContentHash</c> is a capability the file system connection does not declare), and the media record needs one, so the
/// service computes it. It owns the stream it wraps and disposes it with itself, as a stream wrapper does.
/// </remarks>
internal sealed class HashingReadStream : Stream
{
    private readonly Stream _inner;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    /// <summary>Initializes a new instance of the <see cref="HashingReadStream"/> class.</summary>
    /// <param name="inner">The stream to read, from its current position.</param>
    public HashingReadStream(Stream inner)
    {
        _inner = inner;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException("A hashing stream is read once, forward.");

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException("A hashing stream is read once, forward.");
        set => throw new NotSupportedException("A hashing stream is read once, forward.");
    }

    /// <summary>Gets the hash of everything read so far as text: the algorithm, a colon, then the lower-case hex digits; it ends the hash, so ask once, after the read.</summary>
    /// <returns>The hash.</returns>
    public string Finish() => "sha256:" + Convert.ToHexStringLower(_hash.GetHashAndReset());

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        _hash.AppendData(buffer, offset, read);
        return read;
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        var read = _inner.Read(buffer);
        _hash.AppendData(buffer[..read]);
        return read;
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        _hash.AppendData(buffer.Span[..read]);
        return read;
    }

    /// <inheritdoc />
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("A hashing stream is read once, forward.");

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException("A hashing stream is read once, forward.");

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("A hashing stream is read once, forward.");

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hash.Dispose();
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        _hash.Dispose();
        await _inner.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
