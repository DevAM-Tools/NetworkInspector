// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Licensing.Tests.Helpers;

/// <summary>A read-only stream over bytes that hides its length, as a network or pipe stream does. Not
/// thread-safe.</summary>
/// <param name="bytes">The content.</param>
internal sealed class NonSeekableStream(byte[] bytes) : Stream
{
    /// <summary>The next byte to read.</summary>
    private int _Position;

    internal int BytesConsumed => _Position;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Copies at most 7 bytes per call, so a reader must loop.</summary>
    /// <param name="buffer">The target.</param>
    /// <param name="offset">Where to write in the target.</param>
    /// <param name="count">The most bytes wanted.</param>
    /// <returns>The bytes copied; 0 at the end.</returns>
    public override int Read(byte[] buffer, int offset, int count)
    {
        int copied = Math.Min(Math.Min(count, 7), bytes.Length - _Position);
        bytes.AsSpan(_Position, copied).CopyTo(buffer.AsSpan(offset));
        _Position += copied;
        return copied;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
