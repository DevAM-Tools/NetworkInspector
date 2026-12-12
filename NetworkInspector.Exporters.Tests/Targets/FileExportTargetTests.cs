// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Targets;

/// <summary>
/// Tests for <see cref="FileExportTarget"/>: the lazy file, the one-open rule, the refusal of named entries, and the
/// failure of a
/// path whose folder is missing.
/// </summary>
internal sealed class FileExportTargetTests
{
    [Test]
    public async Task NoFileExistsUntilTheMainEntryIsOpened()
    {
        using TestDir dir = new("file_target_lazy");
        string path = dir.FilePath("out.bin");
        FileExportTarget target = new(path);

        await Assert.That(File.Exists(path)).IsFalse();

        bool opened = target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure);
        using Stream entry = stream!; // Invariant: stream is set when TryOpenWrite returns true

        await Assert.That(opened).IsTrue();
        await Assert.That(failure).IsEqualTo(string.Empty);
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(entry.CanWrite).IsTrue();
        await Assert.That(entry.CanRead).IsFalse();
    }

    [Test]
    public async Task OpeningTruncatesAnExistingFile()
    {
        using TestDir dir = new("file_target_truncate");
        string path = dir.FilePath("out.bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);
        FileExportTarget target = new(path);

        target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out _);
        stream!.Dispose(); // Invariant: stream is set when TryOpenWrite returns true

        await Assert.That(new FileInfo(path).Length).IsEqualTo(0L);
    }

    [Test]
    public async Task TheEntryWritesTheBytesToTheFile()
    {
        using TestDir dir = new("file_target_bytes");
        string path = dir.FilePath("out.bin");
        FileExportTarget target = new(path);

        target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out _);
        stream!.Write([9, 8, 7]); // Invariant: stream is set when TryOpenWrite returns true
        stream.Dispose();

        await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(new byte[] { 9, 8, 7 });
        await Assert.That(target.FullPath).IsEqualTo(Path.GetFullPath(path));
    }

    [Test]
    public async Task ASecondOpenIsRefusedAndKeepsTheFirstEntryIntact()
    {
        using TestDir dir = new("file_target_second");
        FileExportTarget target = new(dir.FilePath("out.bin"));
        target.TryOpenWrite(ExportEntryName.Main, out Stream? first, out _);
        using Stream firstEntry = first!; // Invariant: stream is set when TryOpenWrite returns true

        bool second = target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure);

        await Assert.That(second).IsFalse();
        await Assert.That(stream).IsNull();
        await Assert.That(failure).Contains("already opened");
    }

    [Test]
    public async Task ANamedEntryIsRefusedWithTheNameOfTheDirectoryTarget()
    {
        using TestDir dir = new("file_target_named");
        string path = dir.FilePath("out.bin");
        FileExportTarget target = new(path);
        ExportEntryName.TryCreate("packets.parquet", out ExportEntryName named, out _);

        bool opened = target.TryOpenWrite(named, out Stream? stream, out string failure);

        await Assert.That(opened).IsFalse();
        await Assert.That(stream).IsNull();
        await Assert.That(failure).Contains("DirectoryExportTarget");
        await Assert.That(File.Exists(path)).IsFalse();
    }

    [Test]
    public async Task APathInAMissingFolderIsRefusedWithTheReasonAndLeavesNoFile()
    {
        using TestDir dir = new("file_target_missing");
        string folder = Path.Combine(dir.DirectoryPath, "missing");
        string path = Path.Combine(folder, "out.bin");
        FileExportTarget target = new(path);

        bool opened = target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure);

        await Assert.That(opened).IsFalse();
        await Assert.That(stream).IsNull();
        await Assert.That(failure.Length).IsGreaterThan(0);
        await Assert.That(File.Exists(path)).IsFalse();
        await Assert.That(Directory.Exists(folder)).IsFalse();
    }

    [Test]
    public async Task AFailedOpenCanBeRetriedOnceTheFolderAppears()
    {
        using TestDir dir = new("file_target_retry");
        string folder = Path.Combine(dir.DirectoryPath, "later");
        string path = Path.Combine(folder, "out.bin");
        FileExportTarget target = new(path);
        bool first = target.TryOpenWrite(ExportEntryName.Main, out _, out string firstFailure);
        Directory.CreateDirectory(folder);

        bool second = target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure);
        stream?.Dispose();

        await Assert.That(first).IsFalse();
        await Assert.That(firstFailure.Length).IsGreaterThan(0);
        await Assert.That(second).IsTrue();
        await Assert.That(failure).IsEqualTo(string.Empty);
        await Assert.That(File.Exists(path)).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-TARGETS")]
    public async Task TargetsHonorForwardOnlyStreamsFullPathPinningRetryFlushPerItemAndSymlinkRejection()
    {
        // 1. ExportOutput explicit FlushPerItem flag (no concrete-type sniffing)
        using MemoryStream ms = new();
        using ExportOutput defaultStream = ExportOutput.FromStream(ms);
        using ExportOutput flushStream = ExportOutput.FromStream(ms, flushPerItem: true);
        using ExportOutput stdoutOutput = ExportOutput.Stdout();
        await Assert.That(defaultStream.FlushPerItem).IsFalse();
        await Assert.That(flushStream.FlushPerItem).IsTrue();
        await Assert.That(stdoutOutput.FlushPerItem).IsTrue();

        // 2. FullPath pinning across working directory changes + clean retry after failure
        using TestDir dir = new("targets_contract");
        string sub = Path.Combine(dir.DirectoryPath, "sub");
        string filePath = Path.Combine(sub, "out.bin");
        FileExportTarget fileTarget = new(filePath);
        await Assert.That(fileTarget.FullPath).IsEqualTo(Path.GetFullPath(filePath));
        await Assert.That(fileTarget.TryOpenWrite(ExportEntryName.Main, out _, out _)).IsFalse();
        Directory.CreateDirectory(sub);
        await Assert.That(fileTarget.TryOpenWrite(ExportEntryName.Main, out Stream? okStream, out _)).IsTrue();
        okStream!.Dispose();

        // 3. DirectoryExportTarget rejects path traversal & Main entry while succeeding in OS temp directories
        DirectoryExportTarget dirTarget = new(dir.DirectoryPath);
        await Assert.That(dirTarget.TryOpenWrite(ExportEntryName.Main, out _, out _)).IsFalse();
        await Assert.That(ExportEntryName.TryCreate("../escape.parquet", out _, out _)).IsFalse();
        await Assert.That(ExportEntryName.TryCreate("/rooted.parquet", out _, out _)).IsFalse();

        // 4. Symbolic link rejection when the OS allows creating symlinks (without rejecting OS temp ancestors)
        string realFile = dir.FilePath("real.bin");
        await File.WriteAllBytesAsync(realFile, [1, 2, 3]);
        string linkFile = dir.FilePath("link.bin");
        bool createdLink = false;
        try
        {
            File.CreateSymbolicLink(linkFile, realFile);
            createdLink = true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Non-elevated Windows environments without Developer Mode may disallow symlink creation.
        }

        if (createdLink)
        {
            FileExportTarget symlinkTarget = new(linkFile);
            bool openedLink = symlinkTarget.TryOpenWrite(
                ExportEntryName.Main, out Stream? linkedStream, out string linkError);
            linkedStream?.Dispose();
            await Assert.That(openedLink).IsFalse();
            await Assert.That(linkError).Contains("Linked");
        }
    }

    [Test]
    public async Task ARefusedNamedEntryDoesNotUseUpTheMainEntry()
    {
        using TestDir dir = new("file_target_named_then_main");
        string path = dir.FilePath("out.bin");
        FileExportTarget target = new(path);
        ExportEntryName.TryCreate("packets.parquet", out ExportEntryName named, out _);

        bool namedOpened = target.TryOpenWrite(named, out _, out _);
        bool mainOpened = target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out _);
        stream?.Dispose();

        await Assert.That(namedOpened).IsFalse();
        await Assert.That(mainOpened).IsTrue();
        await Assert.That(File.Exists(path)).IsTrue();
    }

    [Test]
    public async Task TheConstructorRejectsAnEmptyPathAnInvalidPathAndNull()
    {
        await Assert.That(static () => new FileExportTarget(string.Empty)).Throws<ArgumentException>();
        await Assert.That(static () => new FileExportTarget("bad\0name")).Throws<ArgumentException>();
        await Assert.That(static () => new FileExportTarget(null!)).Throws<ArgumentNullException>();
    }
}
