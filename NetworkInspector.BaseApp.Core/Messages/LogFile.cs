// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Messages;

/// <summary>
/// The log file of one process start: <c>{folder}/{baseName}-{UTC yyyyMMdd-HHmmss}-{process id}.log</c>, continued in
/// <c>….{n}.log</c> at <c>log.fileSize</c>, with at most <c>log.files</c> files of the stem in the folder across
/// starts.
/// <see cref="Write"/> never blocks: lines go through a bounded queue to one writer task that owns the file.
/// </summary>
/// <remarks>
/// Thread safety: <see cref="Write"/>, <see cref="TryWriteNow"/>, and <see cref="Enabled"/> from any thread; everything
/// else of
/// the file (stream, rotation, trim, buffers) belongs to the writer task.
/// <para>
/// Sync: the file name pattern <c>{stem}-{yyyyMMdd-HHmmss}-{pid}[.{n}].log</c> is written by <c>TryOpen</c> and the
/// rotation, and parsed by the trim (<c>_TryParseName</c>).</para>
/// </remarks>
/// <seealso cref="MessageHub"/>
public sealed class LogFile : IAsyncDisposable
{
    #region State and opening

    /// <summary>Lines the queue holds. Perf: a tuning constant, a burst of about one second of busy logging; memory is
    /// about
    /// 4,096 references.</summary>
    private const int _QueueCapacity = 4_096;

    /// <summary>Length of the UTC stamp <c>yyyyMMdd-HHmmss</c> in a file name.</summary>
    private const int _StampLength = 15;

    /// <summary>The queue between the writers and the writer task.</summary>
    private readonly Channel<LogLine> _Lines = Channel.CreateBounded<LogLine>(new BoundedChannelOptions(_QueueCapacity)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.Wait,
    });

    /// <summary>The log folder.</summary>
    private readonly string _Folder;

    /// <summary>The file name stem shared by every log of this application (the settings folder name).</summary>
    private readonly string _BaseName;

    /// <summary>The stem of this process start: <c>{baseName}-{stamp}-{pid}</c>.</summary>
    private readonly string _RunStem;

    /// <summary>Live <c>log.fileSize</c>.</summary>
    private readonly Limit _FileBytes;

    /// <summary>Live <c>log.files</c>.</summary>
    private readonly Limit _Files;

    /// <summary>The clock of the internal lines.</summary>
    private readonly TimeProvider _Time;

    /// <summary>Opens a new log file.</summary>
    private readonly Func<string, Stream> _OpenFile;

    /// <summary>Whether a process id still runs.</summary>
    private readonly Func<int, bool> _IsProcessAlive;

    /// <summary>Raises <see cref="FilesLimitHit"/> once per run.</summary>
    private readonly LimitNotice _FilesNotice = new();

    /// <summary>The line builder of the writer task.</summary>
    private readonly StringBuilder _Builder = new(256);

    /// <summary>Sentences of deletions of the trim at open, written by the writer task with the first line.</summary>
    private List<string>? _OpenTrimLines;

    /// <summary>The stream of the current file (writer task).</summary>
    private Stream _Stream;

    /// <summary>The full path of the current file (writer task).</summary>
    private string _CurrentPath;

    /// <summary>Bytes in the current file (writer task).</summary>
    private long _CurrentBytes;

    /// <summary>The number of the current continuation file; 0 for the first file (writer task).</summary>
    private int _Part;

    /// <summary>Whether writing failed; the writer then only drains. Written by the writer task, read by
    /// <see cref="Enabled"/>.</summary>
    private volatile bool _Broken;

    /// <summary>Whether lines are queued; read without a lock by every writer.</summary>
    private volatile bool _Enabled = true;

    /// <summary>Lines dropped because the queue was full, since the file was opened.</summary>
    private long _Dropped;

    /// <summary>Lines dropped since the last loss report of the writer.</summary>
    private long _LostSinceReport;

    /// <summary>1 after <see cref="DisposeAsync"/> started.</summary>
    private int _Disposed;

    /// <summary>The writer task.</summary>
    private Task? _Writer;

    /// <summary>Creates the file object around an opened first file; the caller starts the writer.</summary>
    /// <param name="folder">The log folder.</param>
    /// <param name="baseName">The file name stem.</param>
    /// <param name="runStem">The stem of this start.</param>
    /// <param name="stream">The open first file.</param>
    /// <param name="path">Its path.</param>
    /// <param name="fileBytes">Live <c>log.fileSize</c>.</param>
    /// <param name="files">Live <c>log.files</c>.</param>
    /// <param name="time">The clock.</param>
    /// <param name="openFile">Opens a continuation file.</param>
    /// <param name="isProcessAlive">The liveness check of the trim.</param>
    private LogFile(string folder, string baseName, string runStem, Stream stream, string path, Limit fileBytes,
        Limit files,
        TimeProvider time, Func<string, Stream> openFile, Func<int, bool> isProcessAlive)
    {
        _Folder = folder;
        _BaseName = baseName;
        _RunStem = runStem;
        _Stream = stream;
        _CurrentPath = path;
        _FileBytes = fileBytes;
        _Files = files;
        _Time = time;
        _OpenFile = openFile;
        _IsProcessAlive = isProcessAlive;
    }

    /// <summary>Opens <c>{folder}/{baseName}-{UTC yyyyMMdd-HHmmss}-{process id}.log</c> and starts the
    /// writer.</summary>
    /// <param name="folder">Fully qualified log folder; created when missing.</param>
    /// <param name="baseName">File name stem: letters, digits, dots, dashes, underscores (the settings folder
    /// name).</param>
    /// <param name="fileBytes">Live <c>log.fileSize</c>: a file is continued in the next one before a line would pass
    /// it.</param>
    /// <param name="files">Live <c>log.files</c>: at most this many files of the stem stay in the folder, all processes
    /// together;
    /// the oldest files of ended processes are deleted first, a running process's files never.</param>
    /// <param name="time">The clock of the file name and the internal lines.</param>
    /// <param name="log">The open log file.</param>
    /// <param name="problem">Why the folder or the file cannot be used, naming the path and the system message.</param>
    /// <returns><see langword="true"/> when the file is open.</returns>
    public static bool TryOpen(string folder, string baseName, Limit fileBytes, Limit files, TimeProvider time,
        [NotNullWhen(true)] out LogFile? log, [NotNullWhen(false)] out string? problem) =>
        TryOpen(folder, baseName, fileBytes, files, time, static path => new FileStream(path, FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read, 4_096, FileOptions.Asynchronous), ProcessLiveness.IsAlive, out log, out problem);

    /// <summary>Test seam: opens files through <paramref name="openFile"/> (a test passes a stream that blocks) and
    /// asks
    /// <paramref name="isProcessAlive"/> whether the process id in a file name still runs (a test answers from a
    /// set).</summary>
    /// <param name="folder">Fully qualified log folder.</param>
    /// <param name="baseName">File name stem.</param>
    /// <param name="fileBytes">Live <c>log.fileSize</c>.</param>
    /// <param name="files">Live <c>log.files</c>.</param>
    /// <param name="time">The clock.</param>
    /// <param name="openFile">Opens a new file for writing.</param>
    /// <param name="isProcessAlive">Whether a process id still runs.</param>
    /// <param name="log">The open log file.</param>
    /// <param name="problem">Why the folder or the file cannot be used.</param>
    /// <returns><see langword="true"/> when the file is open.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static bool TryOpen(string folder, string baseName, Limit fileBytes, Limit files, TimeProvider time,
        Func<string, Stream> openFile, Func<int, bool> isProcessAlive, [NotNullWhen(true)] out LogFile? log,
            [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(baseName);
        ArgumentNullException.ThrowIfNull(fileBytes);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(openFile);
        ArgumentNullException.ThrowIfNull(isProcessAlive);
        log = null;

        // The folder and the first file; both failures are expected (rights, a file where the folder should be).
        string stamp = time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string runStem = Invariant($"{baseName}-{stamp}-{Environment.ProcessId}");
        string path = Path.Combine(folder, runStem + ".log");
        Stream stream;
        try
        {
            _ = Directory.CreateDirectory(folder);
            stream = openFile(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            problem = Invariant($"The log file {path} cannot be opened: {exception.Message}");
            return false;
        }

        // The trim at open runs before the writer starts; its lines and the event come from the writer with the first
        // line.
        LogFile opened = new(folder, baseName, runStem, stream, path, fileBytes, files, time, openFile, isProcessAlive);
        opened._OpenTrimLines = opened._TrimFolder();
        opened._Writer = Task.Run(opened._WriteLoopAsync);
        log = opened;
        problem = null;
        return true;
    }

    #endregion

    #region Writing

    /// <summary>Whether lines are written; false drops them before they are queued (setting <c>log.fileEnabled</c>). A
    /// file whose
    /// writing failed stays off: setting it to true then has no effect, so no line is queued only to be lost.</summary>
    public bool Enabled
    {
        get => _Enabled;
        set => _Enabled = value && !_Broken;
    }

    /// <summary>Lines dropped since the file was opened because the queue was full.</summary>
    public long Dropped => Interlocked.Read(ref _Dropped);

    /// <summary>Raised once from the writer task when writing failed; the file is off for the rest of the
    /// run.</summary>
    internal event Action<string>? Failed;

    /// <summary>Raised once per run from the writer task at the first deletion of an old log file by <c>log.files</c>;
    /// the
    /// argument is the hit sentence naming the key. Later deletions of the run raise nothing (degrading limit: one
    /// Warning per
    /// run). Handlers must not block.</summary>
    internal event Action<string>? FilesLimitHit;

    /// <summary>Queues one line. Never blocks: a full queue drops the line and counts it in
    /// <see cref="Dropped"/>.</summary>
    /// <param name="time">The time of the line.</param>
    /// <param name="level">The level word, for example <c>Warning</c>.</param>
    /// <param name="source">Who reports.</param>
    /// <param name="text">The text; control characters are escaped by the writer.</param>
    public void Write(DateTimeOffset time, string level, string source, string text)
    {
        if (!_Enabled)
        {
            return;
        }

        // Perf: a struct item in a bounded channel allocates nothing per line. FullMode Wait together with TryWrite:
        // DropWrite
        // would report success for a dropped line, so the drop could not be counted.
        if (!_Lines.Writer.TryWrite(new LogLine(time, level, source, text, null)))
        {
            _ = Interlocked.Increment(ref _Dropped);
            _ = Interlocked.Increment(ref _LostSinceReport);
        }
    }

    /// <summary>
    /// Queues one line and blocks the caller for at most <paramref name="wait"/> until the writer task wrote and
    /// flushed it
    /// and every line queued before it. For a process that is ending, where <see cref="Write"/> alone would lose the
    /// line; never
    /// call it from the writer task or on a hot path.
    /// </summary>
    /// <param name="time">The time of the line.</param>
    /// <param name="level">The level word.</param>
    /// <param name="source">Who reports.</param>
    /// <param name="text">The text.</param>
    /// <param name="wait">Longest wait; positive.</param>
    /// <returns><see langword="false"/> when the file is disabled or failed, the queue is full, or the wait
    /// elapsed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="wait"/> is zero or negative.</exception>
    public bool TryWriteNow(DateTimeOffset time, string level, string source, string text, TimeSpan wait)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(wait, TimeSpan.Zero);
        if (!_Enabled)
        {
            return false;
        }

        // Perf: only this rare path allocates (one event). The event is not disposed on purpose: the writer may set it
        // after
        // the wait elapsed, and a ManualResetEventSlim that never exposed its WaitHandle holds no operating system
        // handle.
        ManualResetEventSlim flushed = new(false);
        if (!_Lines.Writer.TryWrite(new LogLine(time, level, source, text, flushed)))
        {
            _ = Interlocked.Increment(ref _Dropped);
            _ = Interlocked.Increment(ref _LostSinceReport);
            return false;
        }

        return flushed.Wait(wait) && _Enabled;
    }

    /// <summary>The writer task: drains the queue in batches, writes, flushes, and signals waiting callers.</summary>
    /// <returns>A task that ends when the queue was completed and drained.</returns>
    private async Task _WriteLoopAsync()
    {
        ChannelReader<LogLine> reader = _Lines.Reader;
        List<ManualResetEventSlim> waiting = [];
        try
        {
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                // One batch: everything queued now, then one flush, then the waiting callers.
                try
                {
                    while (reader.TryRead(out LogLine line))
                    {
                        if (line.Flushed is not null)
                        {
                            waiting.Add(line.Flushed);
                        }

                        if (!_Broken)
                        {
                            await _WriteQueuedLineAsync(line).ConfigureAwait(false);
                        }
                    }

                    if (!_Broken)
                    {
                        await _Stream.FlushAsync().ConfigureAwait(false);
                    }
                }
                // Top-level boundary of the writer task: any failure (I/O, a disposed or unsupported stream) turns file
                // logging
                // off with one Failed event, and the loop keeps draining so no writer waits on a full channel.
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    _Fail(exception);
                }

                // A failed writer cleared Enabled before this point, so a waiting TryWriteNow ends at once with false.
                foreach (ManualResetEventSlim flushed in waiting)
                {
                    flushed.Set();
                }

                waiting.Clear();
            }
        }
        finally
        {
            // A broken stream may fail to close as well; the failure was reported once already.
            try
            {
                await _Stream.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                _Fail(exception);
            }
        }
    }

    /// <summary>Writes the lines that are due before a queued line (trim at open, loss report), then the line
    /// itself.</summary>
    /// <param name="line">The queued line.</param>
    /// <returns>A task that completes when the bytes were handed to the stream.</returns>
    private async ValueTask _WriteQueuedLineAsync(LogLine line)
    {
        // The deletions of the trim at open: one Info line each; the first raises the once-per-run event.
        if (_OpenTrimLines is { } trimLines)
        {
            _OpenTrimLines = null;
            await _WriteDeletionLinesAsync(trimLines).ConfigureAwait(false);
        }

        long lost = Interlocked.Exchange(ref _LostSinceReport, 0);
        if (lost > 0)
        {
            await _WriteLineAsync(_Time.GetUtcNow(), "Warning", "log", Invariant($"{lost} lines lost")).ConfigureAwait(false);
        }

        await _WriteLineAsync(line.Time, line.Level, line.Source, line.Text).ConfigureAwait(false);
    }

    /// <summary>Formats, rotates when the line would pass <c>log.fileSize</c>, and writes one line.</summary>
    /// <param name="time">The time.</param>
    /// <param name="level">The level word.</param>
    /// <param name="source">The source.</param>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes when the bytes were handed to the stream.</returns>
    private async ValueTask _WriteLineAsync(DateTimeOffset time, string level, string source, string text)
    {
        _Builder.Clear();
        _ = _Builder.Append(time.ToString("O", CultureInfo.InvariantCulture)).Append(' ').Append(level).Append(' ');
        _AppendEscaped(_Builder, source);
        _ = _Builder.Append(": ");
        _AppendEscaped(_Builder, text);
        _ = _Builder.Append('\n');

        // Perf: one rented char buffer and one rented byte buffer per line, on the writer task only.
        int length = _Builder.Length;
        char[] chars = ArrayPool<char>.Shared.Rent(length);
        byte[] bytes = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(length));
        try
        {
            _Builder.CopyTo(0, chars, 0, length);
            int count = Encoding.UTF8.GetBytes(chars, 0, length, bytes, 0);

            // Rotation: a line never splits; a line longer than the limit goes whole into an empty file.
            if (_CurrentBytes > 0 && _CurrentBytes + count > _FileBytes.Ceiling)
            {
                await _RotateAsync().ConfigureAwait(false);
            }

            await _Stream.WriteAsync(bytes.AsMemory(0, count)).ConfigureAwait(false);
            _CurrentBytes += count;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
            ArrayPool<char>.Shared.Return(chars);
        }
    }

    /// <summary>Appends <paramref name="text"/> with every character escaped that could forge or split a log
    /// line.</summary>
    /// <param name="builder">The line builder.</param>
    /// <param name="text">The text.</param>
    /// <remarks>Security: CR, LF, U+2028, U+2029, and other control characters except tab are escaped (<c>\r</c>,
    /// <c>\n</c>,
    /// <c>\uXXXX</c>), so a message cannot forge or split log lines. Threat: log forging by plugin or agent text.
    /// Rejected:
    /// dropping the characters, which hides content. Residual risk: none for the line structure.</remarks>
    private static void _AppendEscaped(StringBuilder builder, string text)
    {
        foreach (char c in text)
        {
            if (c == '\r')
            {
                _ = builder.Append("\\r");
            }
            else if (c == '\n')
            {
                _ = builder.Append("\\n");
            }
            else if ((char.IsControl(c) && c != (char)0x09) || c is (char)0x2028 or (char)0x2029)
            {
                _ = builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
            }
            else
            {
                _ = builder.Append(c);
            }
        }
    }

    /// <summary>Turns the file off after a write failure: one <see cref="Failed"/> event; the writer only drains from
    /// now on.</summary>
    /// <param name="exception">The failure.</param>
    private void _Fail(Exception exception)
    {
        if (_Broken)
        {
            return;
        }

        _Broken = true;
        _Enabled = false;
        Failed?.Invoke(Invariant(
            $"The log file {_CurrentPath} cannot be written ({SafeExceptionText.Message(exception)}); file logging is off for this run."));
    }

    #endregion

    #region Rotation and trim

    /// <summary>Closes the current file, opens the next continuation file, writes the rotation line, and trims the
    /// folder.</summary>
    /// <returns>A task that completes when the new file holds its first line.</returns>
    private async ValueTask _RotateAsync()
    {
        string oldName = Path.GetFileName(_CurrentPath);
        long oldBytes = _CurrentBytes;
        await _Stream.FlushAsync().ConfigureAwait(false);
        await _Stream.DisposeAsync().ConfigureAwait(false);

        _Part++;
        _CurrentPath = Path.Combine(_Folder, Invariant($"{_RunStem}.{_Part}.log"));
        _Stream = _OpenFile(_CurrentPath);
        _CurrentBytes = 0;

        string newName = Path.GetFileName(_CurrentPath);
        string sentence = BaseAppLimits.HitMessage(_FileBytes,
            Invariant($"The log file {oldName} reached {_FileBytes.Definition.Format(LimitValue.Of(oldBytes))}; it continues in {newName}"));
        await _WriteLineAsync(_Time.GetUtcNow(), "Info", "log", sentence).ConfigureAwait(false);
        await _WriteDeletionLinesAsync(_TrimFolder()).ConfigureAwait(false);
    }

    /// <summary>Writes one Info line per deletion and raises <see cref="FilesLimitHit"/> at the first deletion of the
    /// run.</summary>
    /// <param name="sentences">The hit sentences of the deletions, or <see langword="null"/>.</param>
    /// <returns>A task that completes when the lines were written.</returns>
    private async ValueTask _WriteDeletionLinesAsync(List<string>? sentences)
    {
        if (sentences is null)
        {
            return;
        }

        foreach (string sentence in sentences)
        {
            await _WriteLineAsync(_Time.GetUtcNow(), "Info", "log", sentence).ConfigureAwait(false);
            if (_FilesNotice.TryFire())
            {
                FilesLimitHit?.Invoke(sentence);
            }
        }
    }

    /// <summary>
    /// Deletes the oldest log files of the stem while the folder holds more than <c>log.files</c>: first files of
    /// processes
    /// that no longer run, then this process's own oldest files (never the current file); a file of another running
    /// process is
    /// never deleted. Cold path: runs at open and after every rotation.
    /// </summary>
    /// <returns>One hit sentence per deleted file, or <see langword="null"/> when nothing was deleted.</returns>
    /// <remarks>Security: the limit bounds disk use across starts (threat: an application started daily fills the disk
    /// with logs
    /// of earlier runs); the process id in a file name decides what is deletable, and a name can be forged only by
    /// someone who
    /// can already write the folder (they own the files). Rejected: deleting by age alone (a long-running instance
    /// would lose its
    /// file), a lock file per instance (one more file to leak). Residual risk: a reused process id keeps an old file
    /// longer, and
    /// the files of several running instances may together exceed the ceiling until one of them ends.</remarks>
    private List<string>? _TrimFolder()
    {
        long ceiling = _Files.Ceiling;
        List<LogName> names = [];
        try
        {
            foreach (string path in Directory.EnumerateFiles(_Folder, _BaseName + "-*.log"))
            {
                if (_TryParseName(path, out LogName name))
                {
                    names.Add(name);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The folder cannot be listed now; the next rotation tries again.
            return null;
        }

        if (names.Count <= ceiling)
        {
            return null;
        }

        // Oldest first by (stamp, pid, part); the deletable ones: ended processes first, then this process's own old
        // files.
        names.Sort(static (left, right) => left.CompareTo(right));
        int ownId = Environment.ProcessId;
        Dictionary<int, bool> alive = [];
        List<LogName> deletable = [];
        foreach (LogName name in names)
        {
            if (name.ProcessId != ownId && !_IsAlive(alive, name.ProcessId))
            {
                deletable.Add(name);
            }
        }

        foreach (LogName name in names)
        {
            if (name.ProcessId == ownId && !string.Equals(name.Path, _CurrentPath, StringComparison.OrdinalIgnoreCase))
            {
                deletable.Add(name);
            }
        }

        List<string>? sentences = null;
        int count = names.Count;
        foreach (LogName name in deletable)
        {
            if (count <= ceiling)
            {
                break;
            }

            // A file that cannot be deleted (open elsewhere, rights) is skipped; the next oldest goes instead.
            try
            {
                File.Delete(name.Path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            (sentences ??= []).Add(BaseAppLimits.HitMessage(_Files,
                Invariant($"The log folder reached {count} files and deleted the oldest, {Path.GetFileName(name.Path)}")));
            count--;
        }

        return sentences;
    }

    /// <summary>Asks the liveness check once per process id of one trim.</summary>
    /// <param name="cache">Answers of this trim.</param>
    /// <param name="processId">The process id.</param>
    /// <returns>Whether the process runs.</returns>
    private bool _IsAlive(Dictionary<int, bool> cache, int processId)
    {
        if (!cache.TryGetValue(processId, out bool alive))
        {
            alive = _IsProcessAlive(processId);
            cache.Add(processId, alive);
        }

        return alive;
    }

    /// <summary>Parses <c>{baseName}-{yyyyMMdd-HHmmss}-{pid}[.{n}].log</c>; names that do not parse are not log files
    /// of this
    /// application and are never touched.</summary>
    /// <param name="path">The file path.</param>
    /// <param name="name">The parsed name.</param>
    /// <returns><see langword="true"/> for a log file of the stem.</returns>
    private bool _TryParseName(string path, out LogName name)
    {
        name = default;
        ReadOnlySpan<char> file = Path.GetFileName(path.AsSpan());
        int prefix = _BaseName.Length + 1;
        if (file.Length <= prefix + _StampLength + 1 + 4 || !file.EndsWith(".log", StringComparison.Ordinal))
        {
            return false;
        }

        ReadOnlySpan<char> rest = file[prefix..^4];
        ReadOnlySpan<char> stamp = rest[.._StampLength];
        if (rest[_StampLength] != '-' || !DateTime.TryParseExact(stamp, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _))
        {
            return false;
        }

        // pid, then an optional ".n" part number.
        ReadOnlySpan<char> tail = rest[(_StampLength + 1)..];
        int dot = tail.IndexOf('.');
        ReadOnlySpan<char> pidText = dot < 0
            ? tail
            : tail[..dot];
        int part = 0;
        if (!int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out int pid)
            || (dot >= 0 && !int.TryParse(tail[(dot + 1)..], NumberStyles.None, CultureInfo.InvariantCulture,
                out part)))
        {
            return false;
        }

        name = new LogName(path, stamp.ToString(), pid, part);
        return true;
    }

    #endregion

    #region Disposal

    /// <summary>Completes the queue and waits until the writer wrote every queued line and closed the file.</summary>
    /// <returns>A task that completes when the file is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _Disposed, 1) == 1)
        {
            return;
        }

        _ = _Lines.Writer.TryComplete();
        if (_Writer is not null)
        {
            await _Writer.ConfigureAwait(false);
        }
    }

    #endregion

    #region Items

    /// <summary>One queued line; <paramref name="Flushed"/> is set by the writer after the line was flushed
    /// (TryWriteNow only).</summary>
    /// <param name="Time">The time.</param>
    /// <param name="Level">The level word.</param>
    /// <param name="Source">The source.</param>
    /// <param name="Text">The text.</param>
    /// <param name="Flushed">The event of a waiting caller, or <see langword="null"/>.</param>
    private readonly record struct LogLine(DateTimeOffset Time, string Level, string Source, string Text,
        ManualResetEventSlim? Flushed);

    /// <summary>A parsed log file name, ordered oldest first by stamp, process id, and part.</summary>
    /// <param name="Path">The file path.</param>
    /// <param name="Stamp">The UTC stamp text (sorts like the time).</param>
    /// <param name="ProcessId">The process id.</param>
    /// <param name="Part">The continuation number; 0 for the first file.</param>
    private readonly record struct LogName(string Path, string Stamp, int ProcessId, int Part) : IComparable<LogName>
    {
        /// <inheritdoc/>
        public int CompareTo(LogName other)
        {
            int result = string.CompareOrdinal(Stamp, other.Stamp);
            result = result != 0
                ? result
                : ProcessId.CompareTo(other.ProcessId);
            return result != 0
                ? result
                : Part.CompareTo(other.Part);
        }
    }

    #endregion
}

/// <summary>Whether a process id still runs; doubt keeps a file. Stateless; thread-safe.</summary>
internal static class ProcessLiveness
{
    /// <summary>Asks the operating system whether <paramref name="processId"/> runs.</summary>
    /// <param name="processId">The process id.</param>
    /// <returns><see langword="false"/> when no such process exists; <see langword="true"/> when it runs or the answer
    /// is unknown
    /// (access denied), so a doubtful file is kept.</returns>
    internal static bool IsAlive(int processId)
    {
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(processId);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return false;
        }
        catch (Exception)
        {
            // Any other failure (access denied, an unsupported platform call) is doubt; doubt keeps the file.
            return true;
        }
    }
}
