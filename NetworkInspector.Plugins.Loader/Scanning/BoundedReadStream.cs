// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Loader;

/// <summary>
/// A read-only window of a fixed number of bytes over another stream, starting at its current position: reads return 0
/// once
/// the window is read. It does not own the inner stream (Dispose leaves it open). Not thread-safe; allocation-free per
/// read.
/// </summary>
/// <param name="inner">The stream to read from; positioned at the window's start.</param>
/// <param name="length">The window length in bytes; at least 0.</param>
internal sealed class BoundedReadStream(Stream inner, long length) : Stream
{
    /// <summary>Bytes of the window not read yet.</summary>
    private long _Remaining = length;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <summary>Not supported: the window does not tell its length.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override long Length => throw new NotSupportedException();

    /// <summary>Not supported.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Reads at most the remaining bytes of the window.</summary>
    /// <param name="buffer">The target.</param>
    /// <returns>The bytes read; 0 at the end of the window or of the inner stream.</returns>
    public override int Read(Span<byte> buffer)
    {
        if (_Remaining <= 0 || buffer.IsEmpty)
        {
            return 0;
        }

        int wanted = (int)Math.Min(buffer.Length, _Remaining);
        int read = inner.Read(buffer[..wanted]);
        _Remaining -= read;
        return read;
    }

    /// <summary>Reads at most the remaining bytes of the window.</summary>
    /// <param name="buffer">The target.</param>
    /// <param name="offset">Where to write in the target.</param>
    /// <param name="count">The most bytes wanted.</param>
    /// <returns>The bytes read; 0 at the end.</returns>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <summary>Nothing to flush: the stream is read-only.</summary>
    public override void Flush()
    {
    }

    /// <summary>Not supported.</summary>
    /// <param name="offset">Unused.</param>
    /// <param name="origin">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <summary>Not supported.</summary>
    /// <param name="value">Unused.</param>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <summary>Not supported.</summary>
    /// <param name="buffer">Unused.</param>
    /// <param name="offset">Unused.</param>
    /// <param name="count">Unused.</param>
    /// <exception cref="NotSupportedException">Always.</exception>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
