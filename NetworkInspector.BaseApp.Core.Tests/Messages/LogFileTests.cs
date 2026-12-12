// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The log file: queue, rotation, trim across starts, escaping, failures, and the synchronous write.</summary>
[Category("Slow")] // Slow by design: every test writes and reads files through the writer task.
internal sealed class LogFileTests
{
    #region Helpers

    /// <summary>Length of the time text of every line (<c>2026-01-01T00:00:00.0000000+00:00</c>).</summary>
    private const int _TimeLength = 33;

    /// <summary>The fixed time of the manual clock.</summary>
    private static readonly DateTimeOffset _Time = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Opens a log file through the test seam.</summary>
    /// <param name="folder">The log folder.</param>
    /// <param name="fileSize">The value of log.fileSize, or null for the default.</param>
    /// <param name="files">The value of log.files, or null for the default.</param>
    /// <param name="openFile">The stream factory, or null for a shared-read file stream.</param>
    /// <param name="alive">The process ids that run; every other id has ended. Null: only this process runs.</param>
    /// <returns>The log file.</returns>
    private static LogFile _Open(string folder, string? fileSize = null, string? files = null, Func<string,
        Stream>? openFile = null,
        IReadOnlySet<int>? alive = null)
    {
        HashSet<int> running = [Environment.ProcessId, .. alive ?? new HashSet<int>()];
        if (!LogFile.TryOpen(folder, "app", TestLimits.Live(BaseAppLimits.LogFileSize, fileSize), TestLimits.Live(
            BaseAppLimits.LogFiles, files),
            new ManualTimeProvider(), openFile ?? _OpenShared, running.Contains, out LogFile? log, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return log;
    }

    /// <summary>A file stream that other readers may read while it is written.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The stream.</returns>
    private static FileStream _OpenShared(string path) => new(path, FileMode.CreateNew, FileAccess.Write, FileShare
        .ReadWrite | FileShare.Delete);

    /// <summary>Reads a file that is still open for writing.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The text.</returns>
    private static string _ReadShared(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>The log files of the stem in the folder, oldest name first.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The file names.</returns>
    private static string[] _Files(string folder) => [.. Directory.GetFiles(folder, "app-*.log").Select(Path.GetFileName).Order(
        StringComparer.Ordinal)!];

    /// <summary>Creates an empty file of an earlier run.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="name">The file name.</param>
    private static void _Earlier(string folder, string name)
    {
        _ = Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), "earlier\n");
    }

    /// <summary>Writes <paramref name="count"/> lines of exactly <paramref name="bytes"/> bytes each.</summary>
    /// <param name="log">The log.</param>
    /// <param name="count">Lines.</param>
    /// <param name="bytes">Bytes per line including the line end.</param>
    private static void _WriteLines(LogFile log, int count, int bytes)
    {
        // A line is "{time} Info S: {text}\n": the time, 9 bytes of level, source, and separators, then the text.
        string text = new('x', bytes - _TimeLength - 10);
        for (int index = 0; index < count; index++)
        {
            log.Write(_Time, "Info", "S", text);
        }
    }

    #endregion

    #region Queue

    [Test, Property("Card", "TEST-LOG-FILE-DROPPED")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task FullQueueDropsCountsAndReportsOnce()
    {
        using TempFolder folder = new();
        BlockingStream? blocking = null;
        LogFile log = _Open(folder.Path, openFile: path => blocking = new BlockingStream(_OpenShared(path)));
        BlockingStream stream = blocking!; // Non-null: TryOpen opened the first file.

        // The writer takes the first line and blocks in the stream; then the queue fills and fifty more are dropped.
        log.Write(_Time, "Info", "S", "first");
        stream.Entered.Wait();
        Stopwatch watch = Stopwatch.StartNew();
        for (int index = 0; index < 4_096 + 50; index++)
        {
            log.Write(_Time, "Info", "S", Invariant($"line {index}"));
        }

        TimeSpan writing = watch.Elapsed;
        long dropped = log.Dropped;
        stream.Release();

        // The writer drains the 4,096 queued lines and writes the loss report before the next line can be queued.
        bool drained = SpinWait.SpinUntil(() => stream.Writes >= 4_098, TimeSpan.FromSeconds(30));
        log.Write(_Time, "Info", "S", "after");
        await log.DisposeAsync();

        string text = File.ReadAllText(Path.Combine(folder.Path, _Files(folder.Path).Single()));
        await Assert.That(drained).IsTrue();
        await Assert.That(dropped).IsEqualTo(50);
        await Assert.That(writing).IsLessThan(TimeSpan.FromSeconds(5));
        await Assert.That(text.Split('\n').Count(static line => line.EndsWith("Warning log: 50 lines lost", StringComparison.Ordinal))).IsEqualTo(
            1);
        await Assert.That(text).Contains("Info S: after");
    }

    [Test]
    public async Task DisabledDropsNothingIntoTheQueue()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path);
        log.Enabled = false;

        for (int index = 0; index < 5_000; index++)
        {
            log.Write(_Time, "Info", "S", "x");
        }

        await log.DisposeAsync();
        await Assert.That(log.Dropped).IsEqualTo(0);
        await Assert.That(File.ReadAllText(Path.Combine(folder.Path, _Files(folder.Path).Single()))).IsEmpty();
    }

    [Test]
    public async Task ControlCharactersAreEscaped()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path);

        string input = "a\r\nb" + (char)0x07 + "c\td" + (char)0x2028 + "e" + (char)0x85 + "f";
        log.Write(_Time, "Info", "S\nX", input);
        await log.DisposeAsync();

        string text = File.ReadAllText(Path.Combine(folder.Path, _Files(folder.Path).Single()));
        await Assert.That(text).IsEqualTo("2026-01-01T00:00:00.0000000+00:00 Info S\\nX: a\\r\\nb\\u0007c\td\\u2028e\\u0085f\n");
    }

    [Test]
    public async Task UnwritableFolderGivesProblem()
    {
        using TempFolder folder = new();
        string blocked = folder.Combine("is-a-file");
        File.WriteAllText(blocked, "x");

        bool opened = LogFile.TryOpen(blocked, "app", TestLimits.Live(BaseAppLimits.LogFileSize), TestLimits.Live(
            BaseAppLimits.LogFiles),
            new ManualTimeProvider(), out LogFile? log, out string? problem);

        await Assert.That(opened).IsFalse();
        await Assert.That(log).IsNull();
        await Assert.That(problem).StartsWith("The log file " + Path.Combine(blocked, "app-20260101-000000-"));
    }

    [Test]
    public async Task WriteFailureTurnsFileOffOnce()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path, openFile: static _ => new FailingStream());
        List<string> failures = [];
        log.Failed += failures.Add;

        log.Write(_Time, "Info", "S", "one");
        log.Write(_Time, "Info", "S", "two");
        await log.DisposeAsync();

        await Assert.That(failures.Count).IsEqualTo(1);
        await Assert.That(failures[0]).EndsWith("cannot be written (disk gone); file logging is off for this run.");
        await Assert.That(log.Enabled).IsFalse();

        // A failed file stays off: switching the setting on again queues nothing that would be lost.
        log.Enabled = true;
        await Assert.That(log.Enabled).IsFalse();
    }

    [Test]
    public async Task AnUnexpectedWriteFailureTurnsFileOffOnce()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path, openFile: static _ => new FailingStream(unsupported: true));
        List<string> failures = [];
        log.Failed += failures.Add;

        log.Write(_Time, "Info", "S", "one");
        bool written = log.TryWriteNow(_Time, "Info", "S", "two", TimeSpan.FromSeconds(10));
        await log.DisposeAsync();

        await Assert.That(written).IsFalse();
        await Assert.That(failures.Count).IsEqualTo(1);
        await Assert.That(failures[0]).EndsWith("cannot be written (stream gone); file logging is off for this run.");
        await Assert.That(log.Enabled).IsFalse();
    }

    [Test]
    public async Task ConcurrentReEnableCannotReviveBrokenLogWriter()
    {
        using TempFolder folder = new();
        using ManualResetEventSlim failed = new(false);
        int failCount = 0;
        LogFile log = _Open(folder.Path, openFile: static _ => new FailingStream());
        log.Failed += message =>
        {
            _ = message;
            _ = Interlocked.Increment(ref failCount);
            failed.Set();
        };

        using CancellationTokenSource stop = new();
        Task enabler = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                log.Enabled = true;
            }
        });

        log.Write(_Time, "Info", "S", "trigger-failure");
        bool notified = await Task.Run(() => failed.Wait(TimeSpan.FromSeconds(10)));
        bool flushedAfterFailure = log.TryWriteNow(_Time, "Info", "S", "after-failure", TimeSpan.FromSeconds(5));
        bool enabledAfterFailure = log.Enabled;
        await stop.CancelAsync();
        await enabler.WaitAsync(TimeSpan.FromSeconds(5));
        await log.DisposeAsync();

        await Assert.That(notified).IsTrue();
        await Assert.That(failCount).IsEqualTo(1);
        await Assert.That(enabledAfterFailure).IsFalse();
        await Assert.That(flushedAfterFailure).IsFalse();
        await Assert.That(log.Enabled).IsFalse();
    }

    #endregion

    #region Synchronous write

    [Test]
    public async Task TryWriteNowReturnsTrueWhenTheLineIsOnDisk()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path);

        bool written = log.TryWriteNow(_Time, "Error", "app", "last words", TimeSpan.FromSeconds(10));

        string text = _ReadShared(Path.Combine(folder.Path, _Files(folder.Path).Single()));
        await log.DisposeAsync();
        await Assert.That(written).IsTrue();
        await Assert.That(text).EndsWith("Error app: last words\n");
    }

    [Test]
    public async Task TryWriteNowReturnsFalseWhenDisabledOrFailedOrFullOrTheWaitElapsed()
    {
        using TempFolder folder = new();

        // Disabled.
        LogFile disabled = _Open(folder.Combine("disabled"));
        disabled.Enabled = false;
        bool whenDisabled = disabled.TryWriteNow(_Time, "Info", "S", "x", TimeSpan.FromSeconds(10));
        await disabled.DisposeAsync();

        // Failed.
        LogFile failed = _Open(folder.Combine("failed"), openFile: static _ => new FailingStream());
        bool whenFailed = failed.TryWriteNow(_Time, "Info", "S", "x", TimeSpan.FromSeconds(10));
        await failed.DisposeAsync();

        // Full and elapsed: the writer blocks in its stream.
        BlockingStream? blocking = null;
        LogFile full = _Open(folder.Combine("full"), openFile: path => blocking = new BlockingStream(_OpenShared(path)));
        BlockingStream stream = blocking!; // Non-null: TryOpen opened the first file.
        full.Write(_Time, "Info", "S", "first");
        stream.Entered.Wait();
        bool whenElapsed = full.TryWriteNow(_Time, "Info", "S", "x", TimeSpan.FromMilliseconds(50));
        for (int index = 0; index < 4_096; index++)
        {
            full.Write(_Time, "Info", "S", "fill");
        }

        bool whenFull = full.TryWriteNow(_Time, "Info", "S", "x", TimeSpan.FromSeconds(10));
        stream.Release();
        await full.DisposeAsync();

        await Assert.That(whenDisabled).IsFalse();
        await Assert.That(whenFailed).IsFalse();
        await Assert.That(whenElapsed).IsFalse();
        await Assert.That(whenFull).IsFalse();
        await Assert.That(() => full.TryWriteNow(_Time, "Info", "S", "x", TimeSpan.Zero))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task TryWriteNowKeepsTheOrderOfEarlierLines()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path);
        log.Write(_Time, "Info", "S", "a");
        log.Write(_Time, "Info", "S", "b");

        bool written = log.TryWriteNow(_Time, "Info", "S", "c", TimeSpan.FromSeconds(10));

        string text = _ReadShared(Path.Combine(folder.Path, _Files(folder.Path).Single()));
        await log.DisposeAsync();
        await Assert.That(written).IsTrue();
        await Assert.That(string.Concat(text.Split('\n').Where(static line => line.Length > 0).Select(static line => line[
            ^1..]))).IsEqualTo("abc");
    }

    #endregion

    #region Rotation and trim

    [Test, Property("Card", "TEST-LOG-LIMIT-FILE-BYTES")]
    public async Task FileSizeRotatesWithoutSplittingALine()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Combine("limited"), fileSize: "64 KiB");
        _WriteLines(log, 64, 1_024);
        _WriteLines(log, 1, 1_024);
        await log.DisposeAsync();

        string[] files = _Files(folder.Combine("limited"));
        await Assert.That(files.Length).IsEqualTo(2);
        string first = files.Single(static name => name.Count(static c => c == '.') == 1);
        string second = files.Single(static name => name.EndsWith(".1.log", StringComparison.Ordinal));
        await Assert.That(new FileInfo(Path.Combine(folder.Combine("limited"), first)).Length).IsEqualTo(65_536);
        await Assert.That(second).EndsWith(".1.log");
        string[] continued = File.ReadAllLines(Path.Combine(folder.Combine("limited"), second));
        await Assert.That(continued[0]).Contains(" Info log: ");
        await Assert.That(continued[0]).Contains("log.fileSize");
        await Assert.That(continued.Length).IsEqualTo(2);
        await Assert.That(File.ReadAllText(Path.Combine(folder.Combine("limited"), first)).Split('\n').SkipLast(1).All(
            static line => line.Length == 1_023)).IsTrue();

        LogFile off = _Open(folder.Combine("off"), fileSize: "off");
        _WriteLines(off, 200, 1_024);
        await off.DisposeAsync();
        await Assert.That(_Files(folder.Combine("off")).Length).IsEqualTo(1);
    }

    [Test, Property("Card", "TEST-LOG-LIMIT-FILES")]
    public async Task FilesLimitDeletesOldestFilesOfEndedProcessesAndNeverARunningOnes()
    {
        using TempFolder folder = new();

        // One running process: two files stay; the third rotation deletes its own oldest, and the next line names the
        // limit.
        string own = folder.Combine("own");
        LogFile log = _Open(own, fileSize: "64 KiB", files: "2");
        List<string> hits = [];
        log.FilesLimitHit += hits.Add;
        _WriteLines(log, 64 * 3, 1_024);
        await log.DisposeAsync();
        string[] ownFiles = _Files(own);
        await Assert.That(ownFiles.Length).IsEqualTo(2);
        await Assert.That(ownFiles.All(static name => name.Count(static c => c == '.') == 2)).IsTrue();
        string allText = string.Concat(ownFiles.Select(name => File.ReadAllText(Path.Combine(own, name))));
        await Assert.That(allText).Contains("log.files");
        await Assert.That(hits.Count).IsEqualTo(1);
        await Assert.That(hits[0]).Contains("log.files");
        await Assert.That(hits[0]).Contains("Limit: 2 (setting log.files)");

        // The next start: files of an ended process go oldest first; a running process and another stem stay.
        string mixed = folder.Combine("mixed");
        _Earlier(mixed, "app-20250101-000000-111.log");
        _Earlier(mixed, "app-20250101-000000-111.1.log");
        _Earlier(mixed, "app-20250102-000000-111.log");
        _Earlier(mixed, "app-20250103-000000-222.log");
        _Earlier(mixed, "other-20250101-000000-111.log");
        LogFile next = _Open(mixed, files: "2", alive: new HashSet<int> { 222 });
        List<string> nextHits = [];
        next.FilesLimitHit += nextHits.Add;
        next.Write(_Time, "Info", "S", "started");
        await next.DisposeAsync();
        string[] remaining = _Files(mixed);
        await Assert.That(remaining.Length).IsEqualTo(2);
        await Assert.That(remaining).Contains("app-20250103-000000-222.log");
        await Assert.That(File.Exists(Path.Combine(mixed, "other-20250101-000000-111.log"))).IsTrue();
        await Assert.That(nextHits.Count).IsEqualTo(1);

        // A running process keeps its files even when the folder then holds more than the limit.
        string busy = folder.Combine("busy");
        _Earlier(busy, "app-20250101-000000-222.log");
        _Earlier(busy, "app-20250102-000000-222.log");
        _Earlier(busy, "app-20250103-000000-222.log");
        LogFile third = _Open(busy, files: "2", alive: new HashSet<int> { 222 });
        await third.DisposeAsync();
        await Assert.That(_Files(busy).Length).IsEqualTo(4);

        // Off: five rotations leave six files.
        string unlimited = folder.Combine("unlimited");
        LogFile off = _Open(unlimited, fileSize: "64 KiB", files: "off");
        _WriteLines(off, 64 * 6 - 10, 1_024);
        await off.DisposeAsync();
        await Assert.That(_Files(unlimited).Length).IsEqualTo(6);
    }

    [Test]
    public async Task TrimDeletesEndedProcessesFirstThenOwnOldest()
    {
        using TempFolder folder = new();
        int ownId = Environment.ProcessId;
        _Earlier(folder.Path, "app-20250101-000000-1.log");
        _Earlier(folder.Path, "app-20250102-000000-2.log");
        _Earlier(folder.Path, "app-20250103-000000-3.log");
        _Earlier(folder.Path, Invariant($"app-20240101-000000-{ownId}.log"));

        LogFile log = _Open(folder.Path, files: "3", alive: new HashSet<int> { 3 });
        await log.DisposeAsync();

        string[] remaining = _Files(folder.Path);
        await Assert.That(remaining.Length).IsEqualTo(3);
        await Assert.That(remaining).Contains(Invariant($"app-20240101-000000-{ownId}.log"));
        await Assert.That(remaining).Contains("app-20250103-000000-3.log");
    }

    [Test]
    public async Task TrimNeverDeletesAFileOfARunningProcess()
    {
        using TempFolder folder = new();
        _Earlier(folder.Path, "app-20250101-000000-5.log");
        _Earlier(folder.Path, "app-20250102-000000-5.log");

        LogFile log = _Open(folder.Path, files: "1", alive: new HashSet<int> { 5 });
        await log.DisposeAsync();

        await Assert.That(_Files(folder.Path).Length).IsEqualTo(3);
    }

    [Test]
    public async Task TrimSkipsAFileThatCannotBeDeleted()
    {
        // Only Windows refuses to delete a file that another handle holds open; elsewhere the deletion succeeds by
        // design.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using TempFolder folder = new();
        _Earlier(folder.Path, "app-20250101-000000-7.log");
        _Earlier(folder.Path, "app-20250102-000000-7.log");
        using FileStream held = new(Path.Combine(folder.Path, "app-20250101-000000-7.log"), FileMode.Open, FileAccess.Read, FileShare.None);

        LogFile log = _Open(folder.Path, files: "2");
        await log.DisposeAsync();

        string[] remaining = _Files(folder.Path);
        await Assert.That(remaining).Contains("app-20250101-000000-7.log");
        await Assert.That(remaining).DoesNotContain("app-20250102-000000-7.log");
    }

    [Test]
    public async Task TrimIgnoresNamesThatDoNotParse()
    {
        using TempFolder folder = new();
        _Earlier(folder.Path, "app-garbage.log");
        _Earlier(folder.Path, "app-20250101-000000-x.log");
        _Earlier(folder.Path, "app-20250101-000000-12.y.log");
        _Earlier(folder.Path, "app-2025010x-000000-12.log");

        LogFile log = _Open(folder.Path, files: "1");
        await log.DisposeAsync();

        await Assert.That(_Files(folder.Path).Length).IsEqualTo(5);
    }

    [Test]
    public async Task TrimRunsAtOpenAcrossStarts()
    {
        using TempFolder folder = new();
        for (int run = 1; run <= 5; run++)
        {
            _Earlier(folder.Path, Invariant($"app-2025010{run}-000000-9{run}.log"));
        }

        LogFile log = _Open(folder.Path, files: "2");
        await log.DisposeAsync();

        string[] remaining = _Files(folder.Path);
        await Assert.That(remaining.Length).IsEqualTo(2);
        await Assert.That(remaining).Contains("app-20250105-000000-95.log");
    }

    [Test]
    public async Task ProcessLivenessOfThisProcessIsTrueAndOfAnUnusedIdIsFalse()
    {
        await Assert.That(ProcessLiveness.IsAlive(Environment.ProcessId)).IsTrue();
        await Assert.That(ProcessLiveness.IsAlive(int.MaxValue)).IsFalse();
    }

    [Test]
    public async Task FirstFileDeletionRaisesFilesLimitHitOnceWithTheKey()
    {
        using TempFolder folder = new();
        LogFile log = _Open(folder.Path, fileSize: "64 KiB", files: "2");
        List<string> hits = [];
        log.FilesLimitHit += hits.Add;

        _WriteLines(log, 64 * 6 - 10, 1_024);
        await log.DisposeAsync();

        string text = string.Concat(_Files(folder.Path).Select(name => File.ReadAllText(Path.Combine(folder.Path,
            name))));
        await Assert.That(hits.Count).IsEqualTo(1);
        await Assert.That(hits[0]).Contains("log.files");

        // Four deletions; the two files left hold the Info lines of the last deletions.
        await Assert.That(text.Split('\n').Count(static line => line.Contains("deleted the oldest", StringComparison.Ordinal)))
            .IsGreaterThanOrEqualTo(1);
        await Assert.That(_Files(folder.Path).Length).IsEqualTo(2);
    }

    #endregion

    #region Test doubles

    /// <summary>A stream whose first write blocks until the test releases it.</summary>
    /// <param name="inner">The stream that receives the bytes.</param>
    private sealed class BlockingStream(Stream inner) : Stream
    {
        /// <summary>Set when a write entered the stream.</summary>
        internal ManualResetEventSlim Entered { get; } = new(false);

        /// <summary>Writes that passed the gate; Interlocked access.</summary>
        private int _Writes;

        /// <summary>Writes that passed the gate; read by the test while the writer runs.</summary>
        internal int Writes => Volatile.Read(ref _Writes);

        /// <summary>The gate of the writes.</summary>
        private readonly ManualResetEventSlim _Gate = new(false);

        /// <summary>Lets every write through.</summary>
        internal void Release() => _Gate.Set();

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
        public override void Write(byte[] buffer, int offset, int count)
        {
            Entered.Set();
            _Gate.Wait();
            _ = Interlocked.Increment(ref _Writes);
            inner.Write(buffer, offset, count);
        }

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Entered.Set();
            _Gate.Wait(cancellationToken);
            _ = Interlocked.Increment(ref _Writes);
            return inner.WriteAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override void Flush() => inner.Flush();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                _Gate.Dispose();
                Entered.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>A stream whose every write fails: with an I/O error, or with <see cref="NotSupportedException"/> when
    /// <paramref name="unsupported"/> is set (a failure the writer does not expect).</summary>
    /// <param name="unsupported">Fail with NotSupportedException instead of IOException.</param>
    private sealed class FailingStream(bool unsupported = false) : Stream
    {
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
        public override void Write(byte[] buffer, int offset, int count) => throw _Failure();

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken =
            default) =>
            ValueTask.FromException(_Failure());

        /// <summary>The exception of one write.</summary>
        /// <returns>The failure.</returns>
        private Exception _Failure() => unsupported
            ? new NotSupportedException("stream gone")
            : new IOException("disk gone");

        /// <inheritdoc/>
        public override void Flush()
        {
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    #endregion
}
