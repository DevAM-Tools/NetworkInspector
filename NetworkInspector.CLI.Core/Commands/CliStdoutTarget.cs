// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Commands;

/// <summary>
/// Forward-only <see cref="IExportTarget"/> that streams <see cref="ExportEntryName.Main"/> to standard output,
/// delaying stream
/// activation until the first matched record arrives so zero-match runs write <c>0</c> bytes, flushing after every
/// write and
/// record, and latching <see cref="IOException"/> faults so broken pipes exit cleanly with code <c>3</c>.
/// </summary>
/// <remarks>
/// Not thread-safe: driven from the single-threaded <see cref="ConvertCommand"/> or <see cref="ExportCommand"/> loop.
/// </remarks>
internal sealed class CliStdoutTarget : IExportTarget, IDisposable
{
    #region State and construction

    private readonly Stream _Destination;
    private readonly bool _OwnsDestination;
    private DelayedStdoutStream? _Stream;
    private bool _Opened;
    private bool _Activated;
    private bool _Discarded;

    /// <summary>Creates a standard-output export target backed by <see cref="CliIo.OutStream"/> (or UTF-8
    /// <see cref="CliIo.Out"/>).</summary>
    /// <param name="io">Writers and optional raw standard-output stream of the CLI run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="io"/> is <see langword="null"/>.</exception>
    internal CliStdoutTarget(CliIo io)
    {
        ArgumentNullException.ThrowIfNull(io);
        if (io.OutStream is not null)
        {
            _Destination = io.OutStream;
            _OwnsDestination = false;
        }
        else
        {
            _Destination = new TextWriterUtf8Stream(io.Out);
            _OwnsDestination = true;
        }
    }

    /// <summary>First <see cref="IOException"/> raised while writing or flushing to standard output, or
    /// <see langword="null"/>.</summary>
    internal IOException? Fault { get; private set; }

    #endregion

    #region Target lifecycle

    /// <inheritdoc/>
    public bool TryOpenWrite(ExportEntryName name, [NotNullWhen(true)] out Stream? stream, out string failure)
    {
        if (!name.IsMain || _Opened)
        {
            stream = null;
            failure = "Standard output supports only a single main stream entry.";
            return false;
        }

        stream = OpenDelayedStream();
        failure = string.Empty;
        return true;
    }

    /// <summary>
    /// Creates the delayed forward-only stream wrapping standard output for <see cref="StreamExportTarget"/> (with
    /// <c>ownsStream: true</c> so container-buffering exporters flush every record immediately while leaving the
    /// console open).
    /// </summary>
    /// <returns>The delayed stream instance.</returns>
    /// <exception cref="InvalidOperationException">The standard-output entry was already opened.</exception>
    internal Stream OpenDelayedStream()
    {
        if (_Opened)
        {
            throw new InvalidOperationException("Standard output stream was already opened.");
        }

        _Opened = true;
        _Stream = new DelayedStdoutStream(this);
        return _Stream;
    }

    /// <summary>
    /// Marks the target active immediately before the first matched frame or packet is handed to the exporter, flushing
    /// any
    /// header bytes an eager plugin exporter buffered during creation.
    /// </summary>
    internal void Activate()
    {
        if (_Discarded)
        {
            return;
        }

        if (!_Activated)
        {
            _Activated = true;
            _Stream?.FlushPendingOnActivation();
        }

        ThrowIfFaulted();
    }

    /// <summary>Flushes the destination stream after a record was written and rethrows any latched
    /// <see cref="Fault"/>.</summary>
    internal void AfterRecord()
    {
        ThrowIfFaulted();
        if (_Activated)
        {
            _FlushDestination();
            ThrowIfFaulted();
        }
    }

    /// <summary>Marks an unactivated run discarded so <c>OnFinish</c> or <c>Dispose</c> on zero matches writes zero
    /// bytes.</summary>
    internal void Discard()
    {
        if (!_Activated)
        {
            _Discarded = true;
            _Stream?.ClearPending();
        }
    }

    /// <summary>Disposes any internal delayed stream or <c>TextWriter</c> bridge while leaving caller-provided
    /// <c>OutStream</c> open.</summary>
    public void Dispose()
    {
        _Stream?.Dispose();
        _Stream = null;
        if (_OwnsDestination)
        {
            _Destination.Dispose();
        }
    }

    /// <summary>Throws <see cref="Fault"/> when an underlying standard-output write or flush failed.</summary>
    /// <exception cref="IOException">Standard output failed or closed mid-stream.</exception>
    internal void ThrowIfFaulted()
    {
        if (Fault is { } fault)
        {
            throw fault;
        }
    }

    /// <summary>Writes <paramref name="buffer"/> to <see cref="_Destination"/> and flushes immediately, latching any
    /// I/O failure.</summary>
    private void _WriteAndFlushDestination(ReadOnlySpan<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return;
        }

        try
        {
            _Destination.Write(buffer);
            _Destination.Flush();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            throw _LatchFault(ex);
        }
    }

    /// <summary>Flushes <see cref="_Destination"/> and latches any <see cref="IOException"/> or
    /// <see cref="ObjectDisposedException"/>.</summary>
    private void _FlushDestination()
    {
        try
        {
            _Destination.Flush();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            throw _LatchFault(ex);
        }
    }

    /// <summary>Converts <paramref name="ex"/> to <see cref="IOException"/>, stores the first fault on
    /// <see cref="Fault"/>, and returns it.</summary>
    private IOException _LatchFault(Exception ex)
    {
        IOException ioEx = ex as IOException
            ?? new IOException(ex.Message, ex);
        Fault ??= ioEx;
        return ioEx;
    }

    #endregion

    #region Stream wrappers

    /// <summary>
    /// Non-closing forward-only stream handed to exporters: buffers pre-activation header bytes in memory until the
    /// first matched
    /// item calls <see cref="Activate"/>, drops buffered and finish-time bytes when zero items matched, and flushes
    /// every write once active.
    /// </summary>
    private sealed class DelayedStdoutStream(CliStdoutTarget owner) : Stream
    {
        private MemoryStream? _Pending;

        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>Writes and flushes any bytes buffered before the first matched record arrived.</summary>
        internal void FlushPendingOnActivation()
        {
            if (_Pending is { Length: > 0 } pending)
            {
                byte[] buffer = pending.ToArray();
                _Pending.Dispose();
                _Pending = null;
                owner._WriteAndFlushDestination(buffer);
                return;
            }

            _Pending?.Dispose();
            _Pending = null;
        }

        /// <summary>Drops any pre-activation buffer without touching standard output.</summary>
        internal void ClearPending()
        {
            _Pending?.Dispose();
            _Pending = null;
        }

        /// <inheritdoc/>
        public override void Flush()
        {
            if (owner._Activated)
            {
                owner._FlushDestination();
            }
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - offset);

            Write(buffer.AsSpan(offset, count));
        }

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.IsEmpty || owner._Discarded)
            {
                return;
            }

            if (owner._Activated)
            {
                owner._WriteAndFlushDestination(buffer);
                return;
            }

            // Buffer eager header writes until Activate() confirms at least one record matched --filter.
            _Pending ??=
                new();
            _Pending.Write(buffer);
        }

        /// <inheritdoc/>
        public override void WriteByte(byte value)
        {
            ReadOnlySpan<byte> one = [value];
            Write(one);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearPending();

                // Prevent post-activation empty-document Dispose writes if never activated, and leave the console
                // stream open.
                if (!owner._Activated)
                {
                    owner._Discarded = true;
                }
                else if (owner.Fault is null)
                {
                    try
                    {
                        owner._FlushDestination();
                    }
                    catch (IOException)
                    {
                        // Fault is latched on owner.Fault for the caller's ThrowIfFaulted() check.
                    }
                }
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Decodes UTF-8 byte writes onto a <see cref="TextWriter"/> when <see cref="CliIo.OutStream"/> was not
    /// supplied.</summary>
    private sealed class TextWriterUtf8Stream(TextWriter writer) : Stream
    {
        private readonly Decoder _Decoder = Encoding.UTF8.GetDecoder();

        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc/>
        public override void Flush() => writer.Flush();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return;
            }

            char[] rented = System.Buffers.ArrayPool<char>.Shared.Rent(Encoding.UTF8.GetMaxCharCount(buffer.Length)
                + 1);
            try
            {
                int chars = _Decoder.GetChars(buffer, rented, flush: false);
                if (chars > 0)
                {
                    writer.Write(rented, 0, chars);
                }
            }
            finally
            {
                System.Buffers.ArrayPool<char>.Shared.Return(rented);
            }
        }
    }

    #endregion
}
