// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>The outcome of a journal replay.</summary>
/// <param name="Replayed">Lines that ran ok.</param>
/// <param name="Total">Command lines in the file.</param>
/// <param name="StoppedAtLine">The line the replay stopped at (0: the file itself), or <see langword="null"/> when
/// every line ran.</param>
/// <param name="StoppedCommand">The command of that line, clipped to 128 characters, or <see langword="null"/>.</param>
/// <param name="StoppedError">Why it stopped, or <see langword="null"/>.</param>
public sealed record ReplayResult(int Replayed, int Total, int? StoppedAtLine, string? StoppedCommand,
    CommandError? StoppedError)
{
    /// <summary><c>{Replayed} of {Total} commands replayed</c>, plus <c>, stopped at line {n}: {message}</c> when it
    /// stopped.</summary>
    public string Summary => StoppedError is { } error
        ? Invariant($"{Replayed} of {Total} commands replayed, stopped at line {StoppedAtLine}: {error.Message}")
        : Invariant($"{Replayed} of {Total} commands replayed");
}

/// <summary>
/// The command journal: every successful changing command of this process as one JSON line, secrets masked, in files of
/// <c>commands.journalFileSize</c> of which this process keeps <c>commands.journalFiles</c>; and the replay of such a
/// file through
/// the pipeline. Thread-safe: any number of writers queue lines; one writer task owns the files; a replay runs on the
/// caller's flow.
/// </summary>
/// <remarks>
/// Files: <c>{settings}/journal/journal-{UTC yyyyMMdd-HHmmss}-{process id}.jsonl</c>, continued in <c>….1.jsonl</c>,
/// <c>….2.jsonl</c>. A line never splits across files. Only files of this process are counted and deleted; the current
/// file never.
/// <para>Architecture: docs/architecture.md § BaseApp.Core (journal and replay).</para>
/// </remarks>
/// <seealso cref="CommandPipeline"/>
/// <seealso cref="ReplayResult"/>
public sealed class CommandJournal : IAsyncDisposable
{
    #region State

    /// <summary>Lines that may wait for the writer. Tuning: a burst of 1,024 commands is far above what a person or an
    /// agent
    /// submits between two disk writes; beyond it the submitter waits (back-pressure), because a dropped line breaks a
    /// replay.</summary>
    private const int _QueueCapacity = 1_024;

    /// <summary>Longest command name a replay result echoes.</summary>
    private const int _MaxNameEcho = 128;

    /// <summary>Size of the buffer of the counting pass.</summary>
    private const int _CountBufferSize = 64 * 1_024;

    /// <summary>The queued lines and flush marks; one reader (the writer task).</summary>
    private readonly Channel<JournalItem> _Items = Channel.CreateBounded<JournalItem>(new BoundedChannelOptions(
        _QueueCapacity)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
    });

    /// <summary>The journal folder.</summary>
    private readonly string _Folder;

    /// <summary>The live switch <c>commands.journalEnabled</c>.</summary>
    private readonly Func<bool> _Enabled;

    /// <summary>Live <c>commands.journalFileSize</c>.</summary>
    private readonly Limit _FileSize;

    /// <summary>Live <c>commands.journalFiles</c>.</summary>
    private readonly Limit _Files;

    /// <summary>Live <c>commands.journalLineSize</c>.</summary>
    private readonly Limit _LineSize;

    /// <summary>Where rotations, deletions, and failures are reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>The clock of the file names and line times.</summary>
    private readonly TimeProvider _Time;

    /// <summary>The first rotation of the run is reported, later ones are not.</summary>
    private readonly LimitNotice _RotationNotice = new();

    /// <summary>The first deletion of the run is reported, later ones are not (a degrading limit).</summary>
    private readonly LimitNotice _FilesNotice = new();

    /// <summary>The files of this process, oldest first; touched by the writer task only.</summary>
    private readonly Queue<string> _OwnFiles = new();

    /// <summary>The writer task.</summary>
    private readonly Task _Writer;

    /// <summary>The open file; touched by the writer task only.</summary>
    private FileStream? _Stream;

    /// <summary>Bytes in the open file; touched by the writer task only.</summary>
    private long _CurrentBytes;

    /// <summary>The continuation number of the open file; touched by the writer task only.</summary>
    private int _Part;

    /// <summary>The file name stem of this run, set at the first line; touched by the writer task only.</summary>
    private string? _RunStem;

    /// <summary>The path of the open file, or null before the first line.</summary>
    private volatile string? _CurrentFile;

    /// <summary>Set after a write failure: the journal is off for the rest of the run.</summary>
    private volatile bool _Broken;

    /// <summary>The pipeline a replay runs through; bound once by the pipeline.</summary>
    private CommandPipeline? _Pipeline;

    /// <summary>Creates the journal and starts its writer task; no file is created before the first line.</summary>
    /// <param name="folder">The journal folder, fully qualified.</param>
    /// <param name="enabled">The live switch <c>commands.journalEnabled</c>.</param>
    /// <param name="fileSize">Live <c>commands.journalFileSize</c>.</param>
    /// <param name="files">Live <c>commands.journalFiles</c>.</param>
    /// <param name="lineSize">Live <c>commands.journalLineSize</c>.</param>
    /// <param name="messages">Where rotations, deletions, and failures are reported.</param>
    /// <param name="time">The clock.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal CommandJournal(string folder, Func<bool> enabled, Limit fileSize, Limit files, Limit lineSize,
        IMessageSink messages, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(enabled);
        ArgumentNullException.ThrowIfNull(fileSize);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(lineSize);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(time);
        _Folder = folder;
        _Enabled = enabled;
        _FileSize = fileSize;
        _Files = files;
        _LineSize = lineSize;
        _Messages = messages;
        _Time = time;

        // The writer does not inherit the async-local state of whoever created the journal (a command scope above all).
        using (ExecutionContext.SuppressFlow())
        {
            _Writer = Task.Run(_WriteLoopAsync);
        }
    }

    /// <summary>Whether successful changing commands are journaled now: <c>commands.journalEnabled</c> is on and no
    /// write failed.</summary>
    public bool Enabled => !_Broken && _Enabled();

    /// <summary>The path of the open journal file, or <see langword="null"/> before the first line.</summary>
    public string? CurrentFile => _CurrentFile;

    /// <summary>Binds the pipeline that replays run through; called once by the pipeline's constructor.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <exception cref="InvalidOperationException">A pipeline is bound already.</exception>
    internal void Bind(CommandPipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        if (Interlocked.CompareExchange(ref _Pipeline, pipeline, null) is not null)
        {
            throw new InvalidOperationException("The command journal belongs to one pipeline.");
        }
    }

    #endregion

    #region Write

    /// <summary>Formats one journal line with its line end <c>\n</c>.</summary>
    /// <param name="time">When the command ran.</param>
    /// <param name="origin">Where it came from.</param>
    /// <param name="target">The target text, or null.</param>
    /// <param name="name">The command name.</param>
    /// <param name="confirm">Whether it ran confirmed (a replay repeats the confirmation).</param>
    /// <param name="parametersJson">The parameters, serialized with secrets masked, never shortened.</param>
    /// <returns>The UTF-8 line.</returns>
    internal static byte[] FormatLine(DateTimeOffset time, CommandOrigin origin, string? target, string name,
        bool confirm, ReadOnlySpan<byte> parametersJson)
    {
        ArrayBufferWriter<byte> buffer = new(parametersJson.Length + 160);
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("time", time);
            writer.WriteString("origin", JsonNamingPolicy.CamelCase.ConvertName(origin.ToString()));
            writer.WriteString("target", target);
            writer.WriteString("name", name);
            writer.WriteBoolean("confirm", confirm);
            writer.WritePropertyName("parameters");
            writer.WriteRawValue(parametersJson, skipInputValidation: true);
            writer.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>Queues one line; waits while the queue is full, so no line is dropped. A line queued after shutdown is
    /// not written.</summary>
    /// <param name="line">The line from <see cref="FormatLine"/>.</param>
    /// <returns>A task that completes when the line is queued.</returns>
    internal async ValueTask WriteAsync(byte[] line)
    {
        ArgumentNullException.ThrowIfNull(line);
        _ = await _TryQueueAsync(new JournalItem(line, null)).ConfigureAwait(false);
    }

    /// <summary>Waits until every line queued before the call is written and flushed.</summary>
    /// <returns>A task that completes after the flush; at once when the journal is closed.</returns>
    internal async Task FlushAsync()
    {
        TaskCompletionSource flushed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (await _TryQueueAsync(new JournalItem(null, flushed)).ConfigureAwait(false))
        {
            await flushed.Task.ConfigureAwait(false);
        }
    }

    /// <summary>Stops accepting lines, writes the queued ones, and closes the file (shutdown). Later calls return at
    /// once.</summary>
    /// <returns>A task that completes when the writer ended.</returns>
    public async ValueTask DisposeAsync()
    {
        _ = _Items.Writer.TryComplete();
        await _Writer.ConfigureAwait(false);
    }

    /// <summary>Queues an item unless the journal is closed.</summary>
    /// <param name="item">The item.</param>
    /// <returns><see langword="false"/> when the journal is closed.</returns>
    private async ValueTask<bool> _TryQueueAsync(JournalItem item)
    {
        ChannelWriter<JournalItem> writer = _Items.Writer;
        while (await writer.WaitToWriteAsync().ConfigureAwait(false))
        {
            if (writer.TryWrite(item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The writer task: writes the lines in queue order, rotates, keeps the file count, and answers flush
    /// marks.</summary>
    /// <returns>A task that ends when the queue is complete.</returns>
    private async Task _WriteLoopAsync()
    {
        try
        {
            await foreach (JournalItem item in _Items.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                try
                {
                    if (item.Line is { } line && !_Broken)
                    {
                        await _WriteLineAsync(line).ConfigureAwait(false);
                    }

                    if (item.Flushed is not null && _Stream is not null && !_Broken)
                    {
                        await _Stream.FlushAsync().ConfigureAwait(false);
                    }
                }
                catch (Exception exception)
                {
                    // Catch everything: this loop is the only reader of the bounded queue; if it ended, every later
                    // submitter would
                    // wait for a free place forever. Any failure turns the journal off for the run, and the loop keeps
                    // draining.
                    _Fail(exception);
                }

                item.Flushed?.TrySetResult();
            }
        }
        finally
        {
            if (_Stream is not null)
            {
                // A broken stream may fail to close as well; the failure was reported once already.
                try
                {
                    await _Stream.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    _Fail(exception);
                }
            }
        }
    }

    /// <summary>Writes one line; opens the first file or rotates before a line that would pass the size.</summary>
    /// <param name="line">The line with its line end.</param>
    /// <returns>A task that completes when the bytes were handed to the stream.</returns>
    private async ValueTask _WriteLineAsync(byte[] line)
    {
        long count = line.Length;
        if (_Stream is null)
        {
            _Open();
        }
        else if (_CurrentBytes > 0 && _CurrentBytes + count > _FileSize.Ceiling)
        {
            // A line never splits; a line longer than the limit goes whole into an empty file.
            await _RotateAsync().ConfigureAwait(false);
        }

        FileStream stream = _Stream!; // Non-null: opened above.
        await stream.WriteAsync(line).ConfigureAwait(false);
        _CurrentBytes += count;
    }

    /// <summary>Opens the first file of the run.</summary>
    private void _Open()
    {
        _ = Directory.CreateDirectory(_Folder);
        string stamp = _Time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        _RunStem = Invariant($"journal-{stamp}-{Environment.ProcessId}");
        _OpenFile(Path.Combine(_Folder, _RunStem + ".jsonl"));
    }

    /// <summary>Creates a new file and makes it the current one.</summary>
    /// <param name="path">The path; must not exist.</param>
    private void _OpenFile(string path)
    {
        _Stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4_096, FileOptions
            .Asynchronous);
        _CurrentBytes = 0;
        _CurrentFile = path;
        _OwnFiles.Enqueue(path);
    }

    /// <summary>Closes the current file, continues in the next one, reports the first rotation of the run, and deletes
    /// this
    /// process's oldest files above <c>commands.journalFiles</c>.</summary>
    /// <returns>A task that completes when the new file is open.</returns>
    private async ValueTask _RotateAsync()
    {
        string oldName = Path.GetFileName(_CurrentFile)!; // Non-null: a file is open.
        long oldBytes = _CurrentBytes;
        await _Stream!.FlushAsync().ConfigureAwait(false);
        await _Stream.DisposeAsync().ConfigureAwait(false);
        _Stream = null;

        _Part++;
        _OpenFile(Path.Combine(_Folder, Invariant($"{_RunStem}.{_Part}.jsonl")));
        if (_RotationNotice.TryFire())
        {
            _Messages.Emit(MessageType.Info, "commands", BaseAppLimits.HitMessage(_FileSize, Invariant(
                $"The command journal file {oldName} reached {_FileSize.Definition.Format(LimitValue.Of(oldBytes))}; it continues in {Path.GetFileName(_CurrentFile)}")));
        }

        // Only files of this process count; the current file is the newest, and the ceiling is at least 1, so it is
        // never deleted.
        while (_OwnFiles.Count > _Files.Ceiling)
        {
            int count = _OwnFiles.Count;
            string oldest = _OwnFiles.Dequeue();
            try
            {
                File.Delete(oldest);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _Messages.Emit(MessageType.Warning, "commands", Invariant($"The command journal file {Path.GetFileName(oldest)} cannot be deleted: {exception.Message}"));
                continue;
            }

            if (_FilesNotice.TryFire())
            {
                _Messages.Emit(MessageType.Warning, "commands", BaseAppLimits.HitMessage(_Files,
                    Invariant($"The command journal of this process reached {count} files and deleted the oldest, {Path.GetFileName(oldest)}")));
            }
        }
    }

    /// <summary>Turns the journal off after a write failure, with one Warning.</summary>
    /// <param name="exception">The failure.</param>
    private void _Fail(Exception exception)
    {
        if (_Broken)
        {
            return;
        }

        _Broken = true;
        _Messages.Emit(MessageType.Warning, "commands",
            Invariant($"The command journal {_CurrentFile ?? _Folder} cannot be written ({exception.Message}); the journal is off for this run."));
    }

    #endregion

    #region Replay

    /// <summary>Replays a journal file: every line runs through the pipeline with origin
    /// <see cref="CommandOrigin.Replay"/>, in
    /// file order; the first line that is not answered ok stops the replay.</summary>
    /// <param name="path">The journal file, fully qualified.</param>
    /// <param name="cancellationToken">Stops the replay between lines.</param>
    /// <returns>The outcome; never throws for a bad file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="InvalidOperationException">No pipeline is bound.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    /// <remarks>Security: replay runs every line through the same pipeline: name, origin policy (<c>Replay</c>),
    /// license gate,
    /// strict parameters. Threat: a foreign journal runs commands past the gate or past a command's origin policy.
    /// Rejected: a fast
    /// path that calls the handlers directly. Residual risk: a journal of confirmed destructive commands replays them,
    /// which is its
    /// purpose. A line is never read into one string, and the buffered bytes are bounded by
    /// <c>commands.journalLineSize</c>.</remarks>
    public ValueTask<ReplayResult> ReplayAsync(string path, CancellationToken cancellationToken) =>
        ReplayAsync(path, CommandOrigins.None, cancellationToken);

    /// <summary>Replays a journal file on behalf of a caller: as <see cref="ReplayAsync(string, CancellationToken)"/>,
    /// and a
    /// line also stops the replay when its command is denied to the origin that started it.</summary>
    /// <param name="path">The journal file, fully qualified.</param>
    /// <param name="onBehalfOf">The origin of the caller of <c>journal.replay</c>.</param>
    /// <param name="cancellationToken">Stops the replay between lines.</param>
    /// <returns>The outcome; never throws for a bad file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="InvalidOperationException">No pipeline is bound.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal async ValueTask<ReplayResult> ReplayAsync(string path, CommandOrigins onBehalfOf,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        CommandPipeline pipeline = Volatile.Read(ref _Pipeline) ?? throw new InvalidOperationException("The command journal is not bound to a pipeline.");
        if (!Path.IsPathFullyQualified(path))
        {
            return new ReplayResult(0, 0, 0, null, new CommandError(CommandErrorCode.InvalidParameters,
                Invariant($"The journal path must be fully qualified: {StrictParameters.Clip(path)}."), "path"));
        }

        // Pass 1: the number of command lines, so the result can say "n of total".
        int total;
        try
        {
            total = await _CountLinesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException)
        {
            return new ReplayResult(0, 0, 0, null, new CommandError(CommandErrorCode.NotFound,
                Invariant($"The journal {AgentFileAccess.ClipPath(path)} cannot be read: {AgentFileAccess.ClipPath(exception.Message)}."), "path"));
        }

        // Pass 2: line by line with bounded buffering.
        try
        {
            FileStream stream = _OpenRead(path);
            await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposeStream = stream.ConfigureAwait(
                false);
            PipeReader reader = PipeReader.Create(stream, new StreamPipeReaderOptions(leaveOpen: true));
            try
            {
                return await _ReplayLinesAsync(reader, new ReplayRun(pipeline, onBehalfOf), total, cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                await reader.CompleteAsync().ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new ReplayResult(0, total, 0, null, new CommandError(CommandErrorCode.NotFound,
                Invariant($"The journal {AgentFileAccess.ClipPath(path)} cannot be read: {AgentFileAccess.ClipPath(exception.Message)}."), "path"));
        }
    }

    /// <summary>Opens a journal file for a sequential asynchronous read; a writer may still append to it.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The stream.</returns>
    private static FileStream _OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4_096, FileOptions.Asynchronous | FileOptions
            .SequentialScan);

    /// <summary>Counts the lines that hold more than white space.</summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>The count.</returns>
    private static async ValueTask<int> _CountLinesAsync(string path, CancellationToken cancellationToken)
    {
        FileStream stream = _OpenRead(path);
        await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposeStream = stream.ConfigureAwait(
            false);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(_CountBufferSize);
        try
        {
            int total = 0;
            bool content = false;
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(0, _CountBufferSize), cancellationToken)
                .ConfigureAwait(false)) > 0)
            {
                foreach (byte b in buffer.AsSpan(0, read))
                {
                    if (b == (byte)'\n')
                    {
                        total += content ? 1 : 0;
                        content = false;
                    }
                    else if (b is not ((byte)'\r' or (byte)' ' or (byte)'\t'))
                    {
                        content = true;
                    }
                }
            }

            return total + (content ? 1 : 0);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads the lines and runs each through the pipeline until the end or the first refusal.</summary>
    /// <param name="reader">The file's reader.</param>
    /// <param name="run">The pipeline and the starter's origin.</param>
    /// <param name="total">The command lines of the file.</param>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>The outcome.</returns>
    private async ValueTask<ReplayResult> _ReplayLinesAsync(PipeReader reader, ReplayRun run, int total,
        CancellationToken cancellationToken)
    {
        int lineNumber = 0;
        int replayed = 0;
        while (true)
        {
            ReadResult read = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            ReadOnlySequence<byte> buffer = read.Buffer;

            // Every complete line in the buffer.
            while (buffer.PositionOf((byte)'\n') is { } end)
            {
                ReadOnlySequence<byte> line = buffer.Slice(0, end);
                buffer = buffer.Slice(buffer.GetPosition(1, end));
                lineNumber++;
                ReplayResult? stop = await _ReplayLineAsync(line, lineNumber, replayed, total, run, cancellationToken)
                    .ConfigureAwait(false);
                if (stop is not null)
                {
                    return stop;
                }

                replayed += _IsBlank(line) ? 0 : 1;

                // Invariant: a replay runs the lines that were counted, never more. Replayed lines are journaled, so
                // replaying
                // the file the journal writes to right now would otherwise read its own new lines without end.
                if (replayed >= total)
                {
                    return new ReplayResult(replayed, total, null, null, null);
                }
            }

            // A line without its end that already passes the limit: stop before buffering more of it.
            if (buffer.Length > _LineSize.Ceiling)
            {
                return _TooLong(lineNumber + 1, replayed, total);
            }

            if (read.IsCompleted)
            {
                if (!buffer.IsEmpty)
                {
                    lineNumber++;
                    ReplayResult? stop = await _ReplayLineAsync(buffer, lineNumber, replayed, total, run,
                        cancellationToken).ConfigureAwait(false);
                    if (stop is not null)
                    {
                        return stop;
                    }

                    replayed += _IsBlank(buffer) ? 0 : 1;
                }

                return new ReplayResult(replayed, total, null, null, null);
            }

            reader.AdvanceTo(buffer.Start, buffer.End);
        }
    }

    /// <summary>Runs one line; blank lines are skipped.</summary>
    /// <param name="line">The line without its end.</param>
    /// <param name="lineNumber">Its 1-based number.</param>
    /// <param name="replayed">Lines replayed before it.</param>
    /// <param name="total">The command lines of the file.</param>
    /// <param name="run">The pipeline and the starter's origin.</param>
    /// <param name="cancellationToken">The token.</param>
    /// <returns>The result that stops the replay, or null to go on.</returns>
    private async ValueTask<ReplayResult?> _ReplayLineAsync(ReadOnlySequence<byte> line, int lineNumber, int replayed,
        int total,
        ReplayRun run, CancellationToken cancellationToken)
    {
        if (line.Length > _LineSize.Ceiling)
        {
            return _TooLong(lineNumber, replayed, total);
        }

        if (_IsBlank(line))
        {
            return null;
        }

        if (!_TryParse(line, out string? name, out string? target, out bool confirm, out byte[]? parameters))
        {
            return new ReplayResult(replayed, total, lineNumber, null,
                new CommandError(CommandErrorCode.InvalidParameters, Invariant($"Line {lineNumber} is not a journal line.")));
        }

        // The journal writes a secret as the mask; running the line would store the mask as the secret and answer ok.
        if (run.Pipeline.HasMaskedSecret(name, parameters, out string? member))
        {
            return new ReplayResult(replayed, total, lineNumber, _Clip(name), new CommandError(CommandErrorCode
                .InvalidState,
                Invariant($"Line {lineNumber} holds the masked secret {member} of {_Clip(name)}; run that command again by hand."), "path"));
        }

        cancellationToken.ThrowIfCancellationRequested();
        CommandCallOptions options = new(target, false, confirm);
        JsonCommandAnswer answer = await run.Pipeline.RunJsonAsync(name, parameters, CommandOrigin.Replay, run
            .OnBehalfOf, options, cancellationToken)
            .ConfigureAwait(false);
        return answer.Ok
            ? null
            : new ReplayResult(replayed, total, lineNumber, _Clip(name), answer.Error);
    }

    /// <summary>The result of a line above <c>commands.journalLineSize</c>.</summary>
    /// <param name="lineNumber">The line.</param>
    /// <param name="replayed">Lines replayed before it.</param>
    /// <param name="total">The command lines of the file.</param>
    /// <returns>The result.</returns>
    private ReplayResult _TooLong(int lineNumber, int replayed, int total) => new(replayed, total, lineNumber, null,
        new CommandError(CommandErrorCode.LimitExceeded, BaseAppLimits.HitMessage(_LineSize,
            Invariant($"Line {lineNumber} is longer than {_LineSize.Definition.Format(_LineSize.Value)}"))));

    /// <summary>Whether a line holds only white space.</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> when blank.</returns>
    private static bool _IsBlank(ReadOnlySequence<byte> line)
    {
        foreach (ReadOnlyMemory<byte> segment in line)
        {
            foreach (byte b in segment.Span)
            {
                if (b is not ((byte)'\r' or (byte)' ' or (byte)'\t'))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Reads the members a replay needs from one line; other members (time, origin) are skipped.</summary>
    /// <param name="line">The line.</param>
    /// <param name="name">The command name.</param>
    /// <param name="target">The target text, or null.</param>
    /// <param name="confirm">Whether the command ran confirmed.</param>
    /// <param name="parameters">The parameters object as UTF-8.</param>
    /// <returns><see langword="false"/> when the line is not one JSON object with a string <c>name</c> and an object
    /// <c>parameters</c>.</returns>
    private static bool _TryParse(ReadOnlySequence<byte> line, [NotNullWhen(true)] out string? name, out string? target,
        out bool confirm,
        [NotNullWhen(true)] out byte[]? parameters)
    {
        name = null;
        target = null;
        confirm = false;
        parameters = null;
        Utf8JsonReader reader = new(line, new JsonReaderOptions { MaxDepth = BaseJson.MaxDepth });
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (!_TryReadMember(ref reader, line, ref name, ref target, ref confirm, ref parameters))
                {
                    return false;
                }
            }

            // The object must close, and nothing may follow it (the final read throws on trailing content).
            return reader.TokenType == JsonTokenType.EndObject && !reader.Read() && name is not null
                && parameters is not null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Reads the value of one member.</summary>
    /// <param name="reader">The reader at the property name.</param>
    /// <param name="line">The line, to copy the parameters from.</param>
    /// <param name="name">The command name.</param>
    /// <param name="target">The target text.</param>
    /// <param name="confirm">The confirmation.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns><see langword="false"/> when a known member has the wrong kind.</returns>
    private static bool _TryReadMember(ref Utf8JsonReader reader, ReadOnlySequence<byte> line, ref string? name,
        ref string? target, ref bool confirm,
        ref byte[]? parameters)
    {
        if (reader.ValueTextEquals("name"u8))
        {
            name = reader.Read() && reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            return name is not null;
        }

        if (reader.ValueTextEquals("target"u8))
        {
            _ = reader.Read();
            target = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            return reader.TokenType is JsonTokenType.String or JsonTokenType.Null;
        }

        if (reader.ValueTextEquals("confirm"u8))
        {
            _ = reader.Read();
            confirm = reader.TokenType == JsonTokenType.True;
            return reader.TokenType is JsonTokenType.True or JsonTokenType.False;
        }

        if (reader.ValueTextEquals("parameters"u8))
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            long start = reader.TokenStartIndex;
            reader.Skip();
            parameters = line.Slice(start, reader.BytesConsumed - start).ToArray();
            return true;
        }

        _ = reader.Read();
        reader.Skip();
        return true;
    }

    /// <summary>Clips a command name for the result.</summary>
    /// <param name="name">The name.</param>
    /// <returns>At most 128 characters.</returns>
    private static string _Clip(string name) => name.Length <= _MaxNameEcho
        ? name
        : name[.._MaxNameEcho];

    #endregion

    #region Item

    /// <summary>One queued line or one flush mark.</summary>
    /// <param name="Line">The line, or null for a flush mark.</param>
    /// <param name="Flushed">Completed after the flush, or null for a line.</param>
    private readonly record struct JournalItem(byte[]? Line, TaskCompletionSource? Flushed);

    /// <summary>What every line of one replay runs through.</summary>
    /// <param name="Pipeline">The pipeline.</param>
    /// <param name="OnBehalfOf">The origin that started the replay; its denials apply to every line.</param>
    private readonly record struct ReplayRun(CommandPipeline Pipeline, CommandOrigins OnBehalfOf);

    #endregion
}
