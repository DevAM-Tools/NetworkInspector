// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Agents.Mcp;

/// <summary>A read-only stream that ends the input when one line is longer than agent.requestSize.</summary>
/// <remarks>
/// Security: the MCP stdio transport reads a whole line before it parses it, so a client that never sends a line break
/// would fill
/// the memory (denial of service). Mitigation: bytes since the last <c>\n</c> are counted per read; past the ceiling
/// the stream
/// calls <c>onTooLong</c> once and reports the end of input, which ends the session. The complete lines before the long
/// one in the
/// same read are still delivered. Rejected: skipping the long line (a hostile client keeps the process busy reading
/// it).
/// Residual risk: none beyond one line of at most the ceiling in the transport's buffer.
/// Thread safety: one reader at a time, as every stream; the ceiling is read once per read call.
/// </remarks>
/// <param name="inner">The protocol input.</param>
/// <param name="requestSize">The live holder of agent.requestSize.</param>
/// <param name="onTooLong">Called once with the count of the long line when the input ends because of it.</param>
internal sealed class LineLimitedStream(Stream inner, Limit requestSize, Action<long> onTooLong) : Stream
{
    /// <summary>Bytes since the last line break.</summary>
    private long _SinceNewline;

    /// <summary>1 after the long line ended the input.</summary>
    private int _Ended;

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

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer)
    {
        if (Volatile.Read(ref _Ended) == 1)
        {
            return 0;
        }

        int read = inner.Read(buffer);
        return _Pass(buffer[..read]);
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _Ended) == 1)
        {
            return 0;
        }

        int read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        return _Pass(buffer.Span[..read]);
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <summary>Counts the bytes of one read and returns how many of them the transport may see.</summary>
    /// <param name="data">The bytes read.</param>
    /// <returns>All of them, or the complete lines before a long one (then the input ends).</returns>
    private int _Pass(ReadOnlySpan<byte> data)
    {
        long ceiling = requestSize.Ceiling;
        if (ceiling == long.MaxValue)
        {
            return data.Length;
        }

        // Walk the line breaks: each segment adds to the open line; a break starts a new one.
        int lineStart = 0;
        int position = 0;
        while (position < data.Length)
        {
            int newline = data[position..].IndexOf((byte)'\n');
            int segment = newline < 0 ? data.Length - position : newline;
            if (_SinceNewline + segment > ceiling)
            {
                long length = _SinceNewline + segment;
                if (Interlocked.Exchange(ref _Ended, 1) == 0)
                {
                    onTooLong(length);
                }

                return lineStart;
            }

            if (newline < 0)
            {
                _SinceNewline += segment;
                break;
            }

            _SinceNewline = 0;
            position += newline + 1;
            lineStart = position;
        }

        return data.Length;
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        // Read-only: nothing to flush.
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
