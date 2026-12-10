// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Cached;

/// <summary>
/// Unit and fault-injection tests for <see cref="FileSpillStorage"/>, <see cref="SpillThreadMemo"/>, and
/// <see cref="TieredSpillBackend"/> (RAM-first lazy spill, mixed/jumbo round-trip, 2Q scan resistance, KiB weights
/// above
/// 2 GiB, 0600 / exclusive permissions, CRC32C bit-flip fail-closed, disk-full capping, and cleanup).
/// Thread-safety: stateless test fixture; each test uses its own <see cref="TestRunTemp"/> folder.
/// </summary>
internal sealed class TieredSpillBackendTests
{
    #region Helpers

    /// <summary>Creates a deterministic frame with predictable payload bytes and metadata.</summary>
    private static Frame _MakeFrame(
        int id,
        int payloadLength,
        FrameInterfaceId ifaceId,
        FrameInterfaceRegistry registry)
    {
        byte[] data = payloadLength == 0
            ? []
            : new byte[payloadLength];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((id * 17 + i * 31) & 0xFF);
        }

        return Frame.Create(
            id,
            new Timestamp(1_700_000_000_000_000_000L + (id * 1_000L)),
            data,
            LinkType.Ethernet,
            ifaceId,
            registry).Value;
    }

    /// <summary>Creates a registry with one registered Ethernet interface.</summary>
    private static (FrameInterfaceRegistry Registry, FrameInterfaceId InterfaceId) _CreateRegistry()
    {
        using RandomFrameSource dummy = new(1, seed: 1);
        FrameInterfaceRegistry registry = new();
        FrameSourceId sourceId = registry.RegisterSource(dummy);
        FrameInterfaceId ifaceId = registry.Register(sourceId, "eth0", linkType: LinkType.Ethernet);
        return (registry, ifaceId);
    }

    /// <summary>Fault-injecting wrapper over <see cref="ISpillStorage"/> for deterministic disk-full and bit-flip
    /// tests.</summary>
    private sealed class FaultInjectingSpillStorage(ISpillStorage inner) : ISpillStorage
    {
        public bool FailNextAppendWithDiskFull { get; set; }

        public bool FailNextAppendWithUnauthorizedAccess { get; set; }

        public long? CorruptReadOffset { get; set; }

        public int ReadCallCount => Volatile.Read(ref _ReadCallCount);

        private int _ReadCallCount;

        public bool IsOpen => inner.IsOpen;

        public long WrittenBytes => inner.WrittenBytes;

        public void EnsureOpen() => inner.EnsureOpen();

        public long AppendBlock(ReadOnlySpan<byte> sealedBlock)
        {
            if (FailNextAppendWithDiskFull)
            {
                throw new IOException("There is not enough space on the disk.");
            }

            if (FailNextAppendWithUnauthorizedAccess)
            {
                throw new UnauthorizedAccessException("Access denied to spill directory.");
            }

            return inner.AppendBlock(sealedBlock);
        }

        public bool TryReadBlock(long fileOffset, Span<byte> destination)
        {
            _ = Interlocked.Increment(ref _ReadCallCount);
            if (!inner.TryReadBlock(fileOffset, destination))
            {
                return false;
            }

            if (CorruptReadOffset == fileOffset && destination.Length > SpillBlockFormat.HeaderSize)
            {
                destination[^1] ^= 0x01;
            }

            return true;
        }

        public void Dispose() => inner.Dispose();
    }

    #endregion

    #region RAM-first and lazy spill tests

    /// <summary>Verifies 0-frame, 1-frame, and below-budget streams create zero disk files.</summary>
    [Test]
    public async Task RamFirstCreatesZeroDiskFilesBelowMemoryBudget()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-ram-first").FullName;

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        // Case 1: 0 frames
        using (TieredSpillBackend empty = new(options))
        {
            await Assert.That(empty.IsSpillingToDisk).IsFalse();
            await Assert.That(empty.SpilledBytes).IsEqualTo(0L);
            await Assert.That(empty.TryGet(0, registry, CancellationToken.None)).IsNull();
            await Assert.That(Directory.GetFileSystemEntries(dir)).IsEmpty();
        }

        // Case 2: 1 frame and 500 frames (~512 KiB < 1 MiB)
        using (TieredSpillBackend backend = new(options))
        {
            Frame first = _MakeFrame(0, 1_024, ifaceId, registry);
            backend.Append(in first);
            Frame? readFirst = backend.TryGet(0, registry, CancellationToken.None);
            await Assert.That(readFirst).IsNotNull();
            await Assert.That(readFirst!.Value.Data.Span.SequenceEqual(first.Data.Span)).IsTrue();
            await Assert.That(backend.IsSpillingToDisk).IsFalse();

            for (int i = 1; i < 500; i++)
            {
                Frame f = _MakeFrame(i, 1_024, ifaceId, registry);
                backend.Append(in f);
            }

            await Assert.That(backend.IsSpillingToDisk).IsFalse();
            await Assert.That(backend.SpilledBytes).IsEqualTo(0L);
            await Assert.That(Directory.GetFileSystemEntries(dir)).IsEmpty();

            Frame? last = backend.TryGet(499, registry, CancellationToken.None);
            await Assert.That(last).IsNotNull();
            await Assert.That(last!.Value.Data.Span.SequenceEqual(_MakeFrame(499, 1_024, ifaceId, registry).Data.Span))
                .IsTrue();
        }

        await Assert.That(Directory.GetFileSystemEntries(dir)).IsEmpty();
    }

    #endregion

    #region Disk spill and jumbo round-trip tests

    /// <summary>Verifies mixed 0 B, 64 B, 1,518 B, 128 KiB, and 2 MiB (> MemoryBudget) frames spill and round-trip
    /// bit-for-bit.</summary>
    [Test]
    public async Task MixedAndSuperJumboFramesSpillAndRoundTripBitIdentically()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-spill").FullName;

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            SpillBlockSize = CachedFrameSourceOptions.DefaultSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        List<int> lengths = [];
        // ~10 MiB total including 0 B, 64 B, 1518 B, 128 KiB, and one 2 MiB (> 1 MiB MemoryBudget) frame.
        lengths.Add(0);
        lengths.Add(64);
        lengths.Add(1_518);
        lengths.Add(128 * 1024);
        for (int i = 0; i < 5_200; i++)
        {
            lengths.Add((i % 3) switch
            {
                0 => 64,
                1 => 1_518,
                _ => 256,
            });
        }

        lengths.Add(2 * 1024 * 1024);
        lengths.Add(0);
        lengths.Add(1_518);

        using (TieredSpillBackend backend = new(options))
        {
            for (int i = 0; i < lengths.Count; i++)
            {
                Frame frame = _MakeFrame(i, lengths[i], ifaceId, registry);
                backend.Append(in frame);
            }

            await Assert.That(backend.IsSpillingToDisk).IsTrue();
            await Assert.That(backend.SpilledBytes).IsGreaterThan(0L);
            await Assert.That(backend.ResidentPayloadBytes).IsLessThanOrEqualTo((1L << 20) + CachedFrameSourceOptions
                .DefaultSpillBlockSize);

            // Verify critical indices (empty, small, MTU, 128 KiB jumbo, mid-stream, 2 MiB super-jumbo, tail empty &
            // MTU).
            int[] checkIds = [0, 1, 2, 3, 100, 2_500, lengths.Count - 3, lengths.Count - 2, lengths.Count - 1];
            for (int c = 0; c < checkIds.Length; c++)
            {
                int id = checkIds[c];
                Frame expected = _MakeFrame(id, lengths[id], ifaceId, registry);
                Frame? actual = backend.TryGet(id, registry, CancellationToken.None);
                await Assert.That(actual).IsNotNull();
                await Assert.That(actual!.Value.Id).IsEqualTo(expected.Id);
                await Assert.That(actual.Value.Timestamp).IsEqualTo(expected.Timestamp);
                await Assert.That(actual.Value.LinkType).IsEqualTo(expected.LinkType);
                await Assert.That(actual.Value.InterfaceId).IsEqualTo(expected.InterfaceId);
                await Assert.That(actual.Value.Data.Span.SequenceEqual(expected.Data.Span)).IsTrue();
            }
        }

        await Assert.That(Directory.GetFileSystemEntries(dir)).IsEmpty();
    }

    #endregion

    #region 2Q scan resistance and >2 GiB KiB weighting tests

    /// <summary>Verifies Am-promoted blocks survive a 2 MiB jumbo read + 10x cold linear scan, memo hits, and 8 GiB
    /// budget.</summary>
    [Test]
    public async Task TwoQueuePromotedBlocksSurviveJumboAndColdScanAndLargeBudgetConstructs()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-2q").FullName;

        // Verify > 2 GiB MemoryBudget constructs cleanly without int overflow in TwoQueueCache.
        CachedFrameSourceOptions hugeBudgetOptions = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            MemoryBudget = LimitValue.Of(8L << 30),
        };
        using (TieredSpillBackend huge = new(hugeBudgetOptions))
        {
            await Assert.That(huge.IsSpillingToDisk).IsFalse();
        }

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize, // 16 KiB blocks
            MemoryBudget = LimitValue.Of(1L << 20), // 1 MiB => 252 KiB A1in, 756 KiB Am
        };

        using TieredSpillBackend backend = new(options);

        // Stream ~12 MiB (12,000 x 1 KiB frames => ~750 16-KiB blocks) + one 2 MiB jumbo frame in the middle.
        const int totalNormalFrames = 12_000;
        const int jumboFrameId = 6_000;
        for (int i = 0; i < totalNormalFrames + 1; i++)
        {
            int payloadLen = i == jumboFrameId
                ? 2 * 1024 * 1024
                : 1_000;
            Frame f = _MakeFrame(i, payloadLen, ifaceId, registry);
            backend.Append(in f);
        }

        // First read of 4 distinct early blocks (~15 frames per 16 KiB block => ids 0, 20, 40, 60) enters A1in.
        int[] hotIds = [0, 20, 40, 60];
        for (int i = 0; i < hotIds.Length; i++)
        {
            await Assert.That(backend.TryGet(hotIds[i], registry, CancellationToken.None)).IsNotNull();
        }

        // Read 25 cold blocks (~400 KiB > 252 KiB A1in) so hot blocks move from A1in into Ghost.
        for (int i = 0; i < 25; i++)
        {
            await Assert.That(backend.TryGet(2_000 + (i * 20), registry, CancellationToken.None)).IsNotNull();
        }

        // Re-read hot blocks -> found in Ghost -> promoted to Am.
        for (int i = 0; i < hotIds.Length; i++)
        {
            await Assert.That(backend.TryGet(hotIds[i], registry, CancellationToken.None)).IsNotNull();
        }

        // Read the 2 MiB super-jumbo frame (must bypass 2Q without flushing A1in or Am) and scan cold frames across 10x
        // MemoryBudget.
        await Assert.That(backend.TryGet(jumboFrameId, registry, CancellationToken.None)).IsNotNull();
        for (int id = 200; id < totalNormalFrames; id += 15)
        {
            if (id == jumboFrameId)
            {
                continue;
            }

            await Assert.That(backend.TryGet(id, registry, CancellationToken.None)).IsNotNull();
        }

        // Re-read the 4 Am-promoted blocks: 0 new disk misses, 4 shared 2Q cache hits.
        long hitsBefore = backend.CacheHitCount;
        long missesBefore = backend.CacheMissCount;
        for (int i = 0; i < hotIds.Length; i++)
        {
            await Assert.That(backend.TryGet(hotIds[i], registry, CancellationToken.None)).IsNotNull();
        }

        await Assert.That(backend.CacheMissCount - missesBefore).IsEqualTo(0L);
        await Assert.That(backend.CacheHitCount - hitsBefore).IsGreaterThanOrEqualTo(4L);

        // Sequential walk within one block hits SpillThreadMemo with <= 1 shared cache lookup.
        long lookupsBefore = backend.CacheHitCount + backend.CacheMissCount;
        long memoBefore = backend.ThreadMemoHitCount;
        for (int id = 0; id < 15; id++)
        {
            await Assert.That(backend.TryGet(id, registry, CancellationToken.None)).IsNotNull();
        }

        await Assert.That((backend.CacheHitCount + backend.CacheMissCount) - lookupsBefore).IsLessThanOrEqualTo(1L);
        await Assert.That(backend.ThreadMemoHitCount - memoBefore).IsGreaterThanOrEqualTo(14L);
    }

    #endregion

    #region Isolation, CRC32C tamper, disk-full, and cleanup tests

    /// <summary>
    /// Verifies exclusive / 0600 file permissions, CRC32C bit-flip fail-closed behavior, pre-start and double disposal,
    /// and zero leftover spill files.
    /// </summary>
    [Test]
    [Property("Card", "TEST-CACHE-ISOLATION-CLEANUP")]
    public async Task SpillFileEnforcesIsolationDetectsBitFlipAndDeletesOnDispose()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-isolation").FullName;

        // 1. Pre-start / unused disposal and repeated Dispose leave directory clean.
        using (FileSpillStorage unused = new(dir))
        {
            unused.Dispose();
            unused.Dispose();
        }

        await Assert.That(Directory.GetFileSystemEntries(dir)).IsEmpty();

        // 2. Active spill file enforces Unix 0600 / Windows FileShare.None and detects single-bit corruption via
        // CRC32C.
        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using FileSpillStorage realStorage = new(dir);
        using FaultInjectingSpillStorage faultStorage = new(realStorage);

        using (TieredSpillBackend backend = new(options, faultStorage))
        {
            // Push > 1.5 MiB so block 0 is evicted from 2Q and must be read back from disk.
            for (int i = 0; i < 2_200; i++)
            {
                Frame frame = _MakeFrame(i, 1_000, ifaceId, registry);
                backend.Append(in frame);
            }

            await Assert.That(realStorage.IsOpen).IsTrue();
            string spillPath = realStorage.FilePath!;

            if (OperatingSystem.IsWindows())
            {
                await Assert.That(() => File.Open(spillPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    .Throws<IOException>();
            }
            else
            {
                UnixFileMode mode = File.GetUnixFileMode(spillPath);
                UnixFileMode forbidden = UnixFileMode.GroupRead
                    | UnixFileMode.GroupWrite
                    | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead
                    | UnixFileMode.OtherWrite
                    | UnixFileMode.OtherExecute;
                await Assert.That(mode & forbidden).IsEqualTo(UnixFileMode.None);
            }

            // Inject a single bit flip at file offset 0 (block 0) -> FrameById must fail closed (null).
            faultStorage.CorruptReadOffset = 0;
            Frame? corrupted = backend.TryGet(0, registry, CancellationToken.None);
            await Assert.That(corrupted).IsNull();

            // Clear fault -> block 0 reads cleanly from disk and verifies CRC32C.
            faultStorage.CorruptReadOffset = null;
            Frame? intact = backend.TryGet(0, registry, CancellationToken.None);
            await Assert.That(intact).IsNotNull();
            await Assert.That(intact!.Value.Data.Span.SequenceEqual(_MakeFrame(0, 1_000, ifaceId, registry).Data.Span))
                .IsTrue();

            // Double dispose is idempotent.
            backend.Dispose();
            backend.Dispose();
        }

        await Assert.That(Directory.GetFileSystemEntries(dir)).IsEmpty();

        // 3. Invalid SpillDirectory pointing to an existing regular file fails cleanly.
        string fileAsDir = Path.Combine(dir, "existing.file");
        await File.WriteAllBytesAsync(fileAsDir, [1]);
        await Assert.That(() => new CachedFrameSourceOptions { EnableDiskSpill = true, SpillDirectory = fileAsDir })
            .Throws<ArgumentException>();
    }

    /// <summary>Verifies simulated disk-full <see cref="IOException"/> caps capture cleanly while keeping earlier
    /// frames readable.</summary>
    [Test]
    public async Task DiskFullIoExceptionCapsBackendAndKeepsEarlierFramesReadable()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-disk-full").FullName;

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using FileSpillStorage backingStorage = new(dir);
        using FaultInjectingSpillStorage faultStorage = new(backingStorage);

        using TieredSpillBackend backend = new(options, faultStorage);

        // Append frames below 1 MiB (RAM-first), then arm disk-full fault before crossing 1 MiB.
        for (int i = 0; i < 600; i++)
        {
            Frame frame = _MakeFrame(i, 1_000, ifaceId, registry);
            backend.Append(in frame);
        }

        await Assert.That(backend.IsSpillingToDisk).IsFalse();
        faultStorage.FailNextAppendWithDiskFull = true;

        int publishedBeforeCap = 600;
        InvalidOperationException? caught = null;
        for (int i = 600; i < 2_000; i++)
        {
            Frame frame = _MakeFrame(i, 1_000, ifaceId, registry);
            try
            {
                backend.Append(in frame);
                publishedBeforeCap = i + 1;
            }
            catch (InvalidOperationException ex)
            {
                caught = ex;
                break;
            }
        }

        await Assert.That(caught).IsNotNull();
        await Assert.That(caught!.InnerException is IOException).IsTrue();
        await Assert.That(backend.IsCapped).IsTrue();

        // Subsequent appends rethrow the latched failure.
        Frame extra = _MakeFrame(publishedBeforeCap, 1_000, ifaceId, registry);
        await Assert.That(() => backend.Append(in extra)).Throws<InvalidOperationException>();

        // Every previously published frame remains readable.
        Frame? early = backend.TryGet(0, registry, CancellationToken.None);
        Frame? lastPublished = backend.TryGet(publishedBeforeCap - 1, registry, CancellationToken.None);
        Frame? failed = backend.TryGet(publishedBeforeCap, registry, CancellationToken.None);
        await Assert.That(early).IsNotNull();
        await Assert.That(lastPublished).IsNotNull();
        await Assert.That(failed).IsNull();
    }

    /// <summary>Verifies <see cref="UnauthorizedAccessException"/> caps the backend without double-wrapping.</summary>
    [Test]
    public async Task UnauthorizedAccessCapsBackendWithoutDoubleWrapping()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-unauth").FullName;
        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using FileSpillStorage backingStorage = new(dir);
        using FaultInjectingSpillStorage faultStorage = new(backingStorage);
        using TieredSpillBackend backend = new(options, faultStorage);

        for (int i = 0; i < 600; i++)
        {
            Frame frame = _MakeFrame(i, 1_000, ifaceId, registry);
            backend.Append(in frame);
        }

        faultStorage.FailNextAppendWithUnauthorizedAccess = true;
        InvalidOperationException? first = null;
        int nextId = 600;
        for (; nextId < 2_000; nextId++)
        {
            Frame frame = _MakeFrame(nextId, 1_000, ifaceId, registry);
            try
            {
                backend.Append(in frame);
            }
            catch (InvalidOperationException ex)
            {
                first = ex;
                break;
            }
        }

        await Assert.That(first).IsNotNull();
        await Assert.That(first!.InnerException is UnauthorizedAccessException).IsTrue();

        InvalidOperationException? second = null;
        try
        {
            Frame extra = _MakeFrame(nextId + 1, 1_000, ifaceId, registry);
            backend.Append(in extra);
        }
        catch (InvalidOperationException ex)
        {
            second = ex;
        }

        await Assert.That(second).IsNotNull();
        await Assert.That(second!.InnerException is UnauthorizedAccessException).IsTrue();
        await Assert.That(second.Message).IsEqualTo(first.Message);
    }

    /// <summary>Verifies corrupted spill blocks set the corruption flag and increment the counter.</summary>
    [Test]
    public async Task CorruptedSpillBlockReportsCorruptionAndIncrementsCounter()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        string dir = TestRunTemp.CreateFolder("tiered-corrupt-flag").FullName;
        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = dir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using FileSpillStorage backingStorage = new(dir);
        using FaultInjectingSpillStorage faultStorage = new(backingStorage);
        using TieredSpillBackend backend = new(options, faultStorage);

        for (int i = 0; i < 1_600; i++)
        {
            Frame frame = _MakeFrame(i, 1_000, ifaceId, registry);
            backend.Append(in frame);
        }

        await Assert.That(backend.IsSpillingToDisk).IsTrue();
        faultStorage.CorruptReadOffset = 0;

        Frame? result = backend.TryGet(0, registry, out bool corrupted, CancellationToken.None);
        await Assert.That(result).IsNull();
        await Assert.That(corrupted).IsTrue();
        await Assert.That(backend.CorruptedBlockCount).IsEqualTo(1L);

        Frame? missing = backend.TryGet(999_999, registry, out bool missingCorrupted, CancellationToken.None);
        await Assert.That(missing).IsNull();
        await Assert.That(missingCorrupted).IsFalse();
    }

    /// <summary>Verifies <see cref="InMemoryCacheBackend"/> rejects duplicate frame IDs.</summary>
    [Test]
    public async Task InMemoryCacheBackendRejectsDuplicateFrameId()
    {
        (FrameInterfaceRegistry registry, FrameInterfaceId ifaceId) = _CreateRegistry();
        using InMemoryCacheBackend backend = new();
        backend.Bind(registry);
        Frame frame = _MakeFrame(0, 64, ifaceId, registry);
        backend.Append(in frame);

        await Assert.That(() => backend.Append(in frame)).Throws<InvalidOperationException>();
    }

    #endregion
}
