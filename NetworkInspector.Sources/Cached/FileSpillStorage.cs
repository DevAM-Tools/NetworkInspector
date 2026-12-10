// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Cached;

/// <summary>
/// Exclusive, owner-only temporary backing file for spilled <see cref="CachedFrameSource"/> blocks.
/// Sequential appends run on the writer thread; positional block reads run concurrently on any thread inside
/// <see cref="ReaderGate"/> so <see cref="Dispose"/> never closes the handle mid-read.
/// </summary>
/// <remarks>
/// Created lazily only when <see cref="EnsureOpen"/> is called. Uses <see cref="FileMode.CreateNew"/>,
/// <see cref="FileShare.None"/>, <see cref="FileOptions.DeleteOnClose"/>, <see cref="FileOptions.RandomAccess"/>, and
/// Unix mode <c>0600</c> (<see cref="UnixFileMode.UserRead"/> | <see cref="UnixFileMode.UserWrite"/>) at kernel
/// <c>open()</c> time.
/// </remarks>
/// <seealso cref="ISpillStorage"/>
/// <seealso cref="ReaderGate"/>
internal sealed class FileSpillStorage : ISpillStorage
{
    #region Configuration and state

    /// <summary>Validated target directory where the temporary spill file will be created on first spill.</summary>
    private readonly string _Directory;

    /// <summary>Lock-free per-thread reader gate draining positional reads before <see cref="_Handle"/> is
    /// disposed.</summary>
    private readonly ReaderGate _Gate = new();

    /// <summary>Underlying stream owning <see cref="_Handle"/> so Unix <c>0600</c> applies atomically at <c>open()</c>
    /// time.</summary>
    private FileStream? _Stream;

    /// <summary>Underlying native file handle; <see langword="null"/> before first spill or after disposal.</summary>
    private SafeFileHandle? _Handle;

    /// <summary>Full path of the opened spill file for diagnostics and defense-in-depth cleanup on Unix.</summary>
    private string? _FilePath;

    /// <summary>Total bytes appended sequentially to the spill file.</summary>
    private long _WrittenBytes;

    /// <summary>Atomic disposal latch (0 = live, 1 = disposed).</summary>
    private int _Disposed;

    /// <summary>Creates a lazy spill file store targeting <paramref name="directory"/>.</summary>
    /// <param name="directory">Validated directory path where the temporary spill file will be created when
    /// needed.</param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is null or whitespace.</exception>
    internal FileSpillStorage(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _Directory = directory;
    }

    /// <inheritdoc/>
    public bool IsOpen => Volatile.Read(ref _Handle) is not null;

    /// <inheritdoc/>
    public long WrittenBytes => Volatile.Read(ref _WrittenBytes);

    /// <summary>Full path of the active spill file, or <see langword="null"/> before first spill (diagnostics and
    /// tests).</summary>
    internal string? FilePath => Volatile.Read(ref _FilePath);

    #endregion

    #region File lifecycle and positional I/O

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The spill store has been disposed.</exception>
    /// <exception cref="IOException">Directory creation or exclusive file creation failed.</exception>
    public void EnsureOpen()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
        if (Volatile.Read(ref _Handle) is not null)
        {
            return;
        }

        // Synchronize handle creation inside _Gate so a concurrent Dispose() (which closes _Gate before releasing
        // _Stream) cannot race between FileStream creation and publication and leak an open handle or file on disk.
        ObjectDisposedException.ThrowIf(!_Gate.TryEnter(out ReaderGateToken token), this);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _Disposed) != 0, this);
            if (Volatile.Read(ref _Handle) is not null)
            {
                return;
            }

            // Security: Threat = local multi-user eavesdropping or tampering of spilled network frames via symlinked
            // or world-writable spill directories (CWE-377 / CWE-59). Mitigation = reject leaf symlinks/junctions,
            // create missing directories with 0700 on Unix, refuse existing group/other-writable Unix directories, and
            // atomically open a unique CreateNew file with FileShare.None, DeleteOnClose, and 0600 unixCreateMode.
            // Rejected alternative = opening with default umask and calling File.SetUnixFileMode afterward. Residual
            // risk = a privileged administrator on the same host can still inspect process files.
            DirectoryInfo dirInfo = new(_Directory);
            if (dirInfo.Exists)
            {
                if (dirInfo.LinkTarget is not null)
                {
                    throw new IOException("Spill directory must not be a symbolic link or junction.");
                }

                if (!OperatingSystem.IsWindows())
                {
                    UnixFileMode mode = File.GetUnixFileMode(_Directory);
                    if ((mode & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
                    {
                        throw new IOException("Spill directory must not be group- or world-writable.");
                    }
                }
            }
            else if (!OperatingSystem.IsWindows())
            {
                _ = Directory.CreateDirectory(
                    _Directory,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            else
            {
                _ = Directory.CreateDirectory(_Directory);
            }

            string path = Path.Combine(
                _Directory,
                Invariant($"ni-spill-{Environment.ProcessId}-{Guid.NewGuid():N}.tmp"));
            FileStreamOptions streamOptions = new()
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.None,
                Options = FileOptions.DeleteOnClose | FileOptions.RandomAccess,
                BufferSize = 0,
            };
            if (!OperatingSystem.IsWindows())
            {
                streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            FileStream stream = new(path, streamOptions);
            Volatile.Write(ref _FilePath, path);
            Volatile.Write(ref _Stream, stream);
            Volatile.Write(ref _Handle, stream.SafeFileHandle);
        }
        finally
        {
            _Gate.Exit(in token);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The spill store has been disposed.</exception>
    /// <exception cref="InvalidOperationException"><see cref="EnsureOpen"/> was not called before
    /// appending.</exception>
    /// <exception cref="IOException">Writing to disk failed (for example, disk full).</exception>
    public long AppendBlock(ReadOnlySpan<byte> sealedBlock)
    {
        ObjectDisposedException.ThrowIf(!_Gate.TryEnter(out ReaderGateToken token), this);

        try
        {
            SafeFileHandle? handle = Volatile.Read(ref _Handle);
            if (handle is null)
            {
                throw new InvalidOperationException("Spill file handle is not open.");
            }

            long offset = _WrittenBytes;
            RandomAccess.Write(handle, sealedBlock, offset);
            Volatile.Write(ref _WrittenBytes, checked(offset + sealedBlock.Length));
            return offset;
        }
        finally
        {
            _Gate.Exit(in token);
        }
    }

    /// <inheritdoc/>
    public bool TryReadBlock(long fileOffset, Span<byte> destination)
    {
        if (fileOffset < 0 || destination.IsEmpty)
        {
            return false;
        }

        if (!_Gate.TryEnter(out ReaderGateToken token))
        {
            return false;
        }

        try
        {
            SafeFileHandle? handle = Volatile.Read(ref _Handle);
            if (handle is null || handle.IsInvalid || handle.IsClosed)
            {
                return false;
            }

            int totalRead = 0;
            while (totalRead < destination.Length)
            {
                int read = RandomAccess.Read(handle, destination.Slice(totalRead), fileOffset + totalRead);
                if (read <= 0)
                {
                    return false;
                }

                totalRead += read;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            return false;
        }
        finally
        {
            _Gate.Exit(in token);
        }
    }

    /// <summary>Drains in-flight positional reads via <see cref="ReaderGate.Close"/>, closes the handle, and deletes
    /// the file.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) != 0)
        {
            return;
        }

        _Gate.Close();
        Volatile.Write(ref _Handle, null);
        FileStream? stream = Interlocked.Exchange(ref _Stream, null);
        stream?.Dispose();

        string? path = Volatile.Read(ref _FilePath);
        if (path is not null && File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Best-effort secondary cleanup when DeleteOnClose already unlinked the file.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort secondary cleanup on Windows while DeleteOnClose finalizes deletion.
            }
        }
    }

    #endregion
}
