// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Cached;

/// <summary>
/// End-to-end tests for <see cref="CachedFrameSource"/> across RAM-only compatibility, RAM-first lazy spill,
/// mixed/jumbo disk spill, compact index footprint, 2Q scan resistance, accelerated
/// <see cref="CachedFrameSource.FramesById"/>,
/// trust-boundary limits, and multi-thread writer/reader/<see cref="CachedFrameSource.FrameSkipped"/>/disposal
/// concurrency.
/// Thread-safety: stateless test fixture; each test uses its own <see cref="TestRunTemp"/> folder.
/// </summary>
internal sealed class CachedFrameSourceSpillTests
{
    #region Test doubles

    /// <summary>Forward-only deterministic synthetic frame source with configurable payload lengths and optional
    /// skips.</summary>
    private sealed class SyntheticStreamSource(
        int[] payloadLengths,
        int skipEvery = 0) : IFrameSource, IErrorTolerantFrameSource
    {
        private FrameInterfaceRegistry? _Registry;
        private FrameInterfaceId _InterfaceId = FrameInterfaceId.Invalid;
        private int _NextIndex;
        private int _ReadCount;
        private int _SkippedCount;
        private int _ErrorCount;
        private bool _Started;
        private bool _Disposed;

        public string UiName => "synthetic-stream";

        public string? Description => "Synthetic forward-only stream for cache tests.";

        public int? EstimatedFrameCount => payloadLengths.Length;

        public bool IsRunning => _Started && !_Disposed;

        public int ReadFrameCount => Volatile.Read(ref _ReadCount);

        public int SkippedFrameCount => Volatile.Read(ref _SkippedCount);

        public int ErrorCount => Volatile.Read(ref _ErrorCount);

        public bool HasErrors => ErrorCount > 0;

        public ErrorToleranceMode ErrorTolerance { get; set; } = ErrorToleranceMode.Tolerant;

        public event EventHandler<FrameReadErrorEventArgs>? FrameSkipped;

        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
        {
            _Registry = registry;
            _InterfaceId = registry.Register(sourceId, "eth0", linkType: LinkType.Ethernet);
            _Started = true;
        }

        public Frame? NextFrame(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_NextIndex >= payloadLengths.Length)
            {
                return null;
            }

            if (skipEvery > 0 && _NextIndex > 0 && (_NextIndex % skipEvery) == 0)
            {
                _ = Interlocked.Increment(ref _SkippedCount);
                _ = Interlocked.Increment(ref _ErrorCount);
                FrameSkipped?.Invoke(
                    this,
                    new FrameReadErrorEventArgs
                    {
                        FrameIndex = _NextIndex,
                        Kind = FrameReadErrorKind.CorruptedBlock,
                        Message = "Synthetic skip",
                    });
            }

            int id = _NextIndex++;
            int length = payloadLengths[id];
            byte[] payload = length == 0
                ? []
                : _BuildPayload(id, length);

            _ = Interlocked.Increment(ref _ReadCount);
            return Frame.Create(
                id,
                new Timestamp(1_700_000_000_000_000_000L + (id * 500L)),
                payload,
                LinkType.Ethernet,
                _InterfaceId,
                _Registry!).Value;
        }

        public void Dispose() => _Disposed = true;
    }

    /// <summary>Counting wrapper around <see cref="ISpillStorage"/> for verifying block-coalesced reads and fault
    /// injection.</summary>
    private sealed class CountingSpillStorage(ISpillStorage inner) : ISpillStorage
    {
        private int _ReadCalls;

        public bool FailNextAppendWithDiskFull { get; set; }

        public int ReadCalls => Volatile.Read(ref _ReadCalls);

        public bool IsOpen => inner.IsOpen;

        public long WrittenBytes => inner.WrittenBytes;

        public void EnsureOpen() => inner.EnsureOpen();

        public long AppendBlock(ReadOnlySpan<byte> sealedBlock)
        {
            if (FailNextAppendWithDiskFull)
            {
                throw new IOException("Simulated ENOSPC disk full.");
            }

            return inner.AppendBlock(sealedBlock);
        }

        public bool TryReadBlock(long fileOffset, Span<byte> destination)
        {
            _ = Interlocked.Increment(ref _ReadCalls);
            return inner.TryReadBlock(fileOffset, destination);
        }

        public void Dispose() => inner.Dispose();
    }

    /// <summary>Builds a deterministic byte payload for <paramref name="id"/> of length
    /// <paramref name="length"/>.</summary>
    private static byte[] _BuildPayload(int id, int length)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((id * 19 + i * 37) & 0xFF);
        }

        return data;
    }

    #endregion

    #region Compatibility and RAM-first tests

    /// <summary>Proves RAM-only compatibility: zero allocations in chunk, exact index bytes, zero disk files, and
    /// payload cap.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-COMPAT")]
    public async Task DefaultRamOnlyModePreservesZeroCopyAllocationsIndexBytesAndPayloadLimit()
    {
        string tempDir = TestRunTemp.CreateFolder("compat").FullName;

        // 1. Default constructor + EnableDiskSpill = false create zero disk files and preserve EstimatedIndexBytes
        // & 0 alloc.
        int[] lengths = new int[2_000];
        Array.Fill(lengths, 64);

        using (CachedFrameSource source = new(
            new SyntheticStreamSource(lengths),
            new CachedFrameSourceOptions { EnableDiskSpill = false, SpillDirectory = tempDir }))
        {
            SourceTestFixture.InitializeAndStartSource(source);
            await Assert.That(source.EnableDiskSpill).IsFalse();
            await Assert.That(source.IsSpillingToDisk).IsFalse();

            for (int i = 0; i < 5; i++)
            {
                await Assert.That(source.NextFrame()).IsNotNull();
            }

            await Assert.That(source.EstimatedIndexBytes).IsEqualTo((16384L * Unsafe.SizeOf<Frame>()) + 16384L);
            await Assert.That(source.SpilledBytes).IsEqualTo(0L);
            await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();
        }

        // 2. Verify zero allocations inside an allocated chunk using prebuilt frames (lowest of 3 rounds).
        using RandomFrameSource generator = new(500, seed: 11);
        SourceTestFixture.InitializeAndStartSource(generator);
        Frame[] prebuilt = new Frame[500];
        for (int i = 0; i < prebuilt.Length; i++)
        {
            prebuilt[i] = generator.NextFrame()!.Value;
        }

        long bestAllocated = long.MaxValue;
        for (int round = 0; round < 3; round++)
        {
            using CachedFrameSource cached = new(new PrebuiltReplaySource(prebuilt));
            SourceTestFixture.InitializeAndStartSource(cached);
            _ = cached.NextFrame();
            _ = cached.NextFrame();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 2; i < prebuilt.Length; i++)
            {
                _ = cached.NextFrame();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated < bestAllocated)
            {
                bestAllocated = allocated;
            }
        }

        await Assert.That(bestAllocated).IsEqualTo(0L);

        // 3. Verify frames.maxCachedPayload cap throws InvalidOperationException with HitMessage while earlier frames
        // remain readable.
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new());
        Setting payloadSetting = manager.GetSetting("frames.maxCachedPayload")!;
        _ = SettingValueText.TryParse(payloadSetting, "256 B", out SettingValue smallCap, out _);
        payloadSetting.SetPendingValue(smallCap);
        _ = manager.ApplyChanges();

        using Stack stack = builder.Build();
        int[] capLengths = [100, 100, 100];
        using CachedFrameSource capped = new(new SyntheticStreamSource(capLengths));
        FrameSourceId srcId = stack.FrameInterfaceRegistry.RegisterSource(capped);
        capped.Start(srcId, stack.FrameInterfaceRegistry);

        await Assert.That(capped.NextFrame()).IsNotNull();
        await Assert.That(capped.NextFrame()).IsNotNull();

        InvalidOperationException? capError = await Assert.That(() => capped.NextFrame())
            .Throws<InvalidOperationException>();
        await Assert.That(capError!.Message).Contains("frames.maxCachedPayload");
        await Assert.That(capped.IsCacheCapped).IsTrue();
        await Assert.That(capped.FrameById(0)).IsNotNull();
        await Assert.That(capped.FrameById(1)).IsNotNull();
        await Assert.That(capped.FrameById(2)).IsNull();
    }

    /// <summary>Proves RAM-first behavior over 0, 1, and 500 frames totaling 512 KiB (&lt; 1 MiB) creates zero disk
    /// files.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-RAM-FIRST")]
    public async Task DiskSpillEnabledStaysPurelyInRamWithZeroFilesBelowMemoryBudget()
    {
        string tempDir = TestRunTemp.CreateFolder("ram-first").FullName;
        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        // 0 frames
        using (CachedFrameSource empty = new(new SyntheticStreamSource([]), options))
        {
            SourceTestFixture.InitializeAndStartSource(empty);
            await Assert.That(empty.NextFrame()).IsNull();
            await Assert.That(empty.IsSpillingToDisk).IsFalse();
            await Assert.That(empty.SpilledBytes).IsEqualTo(0L);
            await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();
        }

        // 1 frame
        using (CachedFrameSource one = new(new SyntheticStreamSource([256]), options))
        {
            SourceTestFixture.InitializeAndStartSource(one);
            Frame? f0 = one.NextFrame();
            await Assert.That(f0).IsNotNull();
            await Assert.That(one.NextFrame()).IsNull();
            await Assert.That(one.IsSpillingToDisk).IsFalse();
            await Assert.That(one.SpilledBytes).IsEqualTo(0L);
            await Assert.That(one.FrameById(0)!.Value.Data.Span.SequenceEqual(f0!.Value.Data.Span)).IsTrue();
            await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();
        }

        // 500 frames totaling 512 KiB (< 1 MiB)
        int[] lengths = new int[500];
        Array.Fill(lengths, 1_024);
        using (CachedFrameSource medium = new(new SyntheticStreamSource(lengths), options))
        {
            SourceTestFixture.InitializeAndStartSource(medium);
            int read = 0;
            while (medium.NextFrame() is not null)
            {
                read++;
            }

            await Assert.That(read).IsEqualTo(500);
            await Assert.That(medium.IsSpillingToDisk).IsFalse();
            await Assert.That(medium.SpilledBytes).IsEqualTo(0L);
            await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();

            Frame?[] batch = new Frame?[50];
            int batchRead = medium.FramesById(450, batch);
            await Assert.That(batchRead).IsEqualTo(50);
            await Assert.That(batch[49]!.Value.Data.Span.SequenceEqual(_BuildPayload(499, 1_024))).IsTrue();
        }

        await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();
    }

    #endregion

    #region Disk spill, compact index, and 2Q scan resistance tests

    /// <summary>Proves 10 MiB mixed (0 B..2 MiB super-jumbo) capture spills sequentially and round-trips
    /// bit-for-bit.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-DISK-SPILL")]
    public async Task MixedAndSuperJumboStreamSpillsSequentiallyAndRoundTripsBitForBit()
    {
        string tempDir = TestRunTemp.CreateFolder("disk-spill").FullName;
        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            SpillBlockSize = CachedFrameSourceOptions.DefaultSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        List<int> lengths = [0, 64, 1_518, 128 * 1024];
        for (int i = 0; i < 6_000; i++)
        {
            lengths.Add((i % 3) switch
            {
                0 => 64,
                1 => 1_518,
                _ => 512,
            });
        }

        lengths.Add(2 * 1024 * 1024);
        lengths.Add(0);
        lengths.Add(1_518);

        using (CachedFrameSource source = new(new SyntheticStreamSource([.. lengths]), options))
        {
            SourceTestFixture.InitializeAndStartSource(source);
            int count = 0;
            while (source.NextFrame() is not null)
            {
                count++;
            }

            await Assert.That(count).IsEqualTo(lengths.Count);
            await Assert.That(source.IsSpillingToDisk).IsTrue();
            await Assert.That(source.SpilledBytes).IsGreaterThan(0L);
            await Assert.That(source.ResidentPayloadBytes).IsLessThanOrEqualTo((1L << 20) + CachedFrameSourceOptions
                .DefaultSpillBlockSize);

            // Forward, reverse, and pseudo-random sampling across all frame categories.
            int[] samples = [0, 1, 2, 3, 50, 500, 3_000, lengths.Count - 3, lengths.Count - 2, lengths.Count - 1];
            for (int i = samples.Length - 1; i >= 0; i--)
            {
                int id = samples[i];
                Frame? frame = source.FrameById(id);
                await Assert.That(frame).IsNotNull();
                await Assert.That(frame!.Value.Id).IsEqualTo(new FrameId(id));
                await Assert.That(frame.Value.Timestamp).IsEqualTo(new Timestamp(1_700_000_000_000_000_000L + (id
                    * 500L)));
                await Assert.That(frame.Value.LinkType).IsEqualTo(LinkType.Ethernet);
                await Assert.That(frame.Value.Data.Span.SequenceEqual(_BuildPayload(id, lengths[id]))).IsTrue();
            }

            // Batch read across boundaries.
            Frame?[] batch = new Frame?[16];
            int got = source.FramesById(0, batch);
            await Assert.That(got).IsEqualTo(16);
            await Assert.That(batch[3]!.Value.Length).IsEqualTo(128 * 1024);
        }

        await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();
    }

    /// <summary>Proves 200,000 spilled frames use under 4 bytes per frame in index memory.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-COMPACT-INDEX")]
    public async Task TwoHundredThousandSpilledFramesKeepIndexBelowFourBytesPerFrame()
    {
        const int frameCount = 200_000;
        string tempDir = TestRunTemp.CreateFolder("compact-index").FullName;
        int[] lengths = new int[frameCount];
        Array.Fill(lengths, 64);

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using CachedFrameSource source = new(new SyntheticStreamSource(lengths), options);
        SourceTestFixture.InitializeAndStartSource(source);

        int read = 0;
        while (source.NextFrame() is not null)
        {
            read++;
        }

        await Assert.That(read).IsEqualTo(frameCount);
        await Assert.That(source.IsSpillingToDisk).IsTrue();
        await Assert.That(source.EstimatedIndexBytes).IsLessThan(800_000L);

        int[] probes = [0, 63, 64, 65, 99_999, frameCount - 1];
        for (int i = 0; i < probes.Length; i++)
        {
            int id = probes[i];
            Frame? frame = source.FrameById(id);
            await Assert.That(frame).IsNotNull();
            await Assert.That(frame!.Value.Timestamp).IsEqualTo(new Timestamp(1_700_000_000_000_000_000L + (id
                * 500L)));
            await Assert.That(frame.Value.Data.Span.SequenceEqual(_BuildPayload(id, 64))).IsTrue();
        }
    }

    /// <summary>Proves 2Q scan resistance, jumbo admission bypass, per-thread memo, and &gt;2 GiB KiB weight
    /// safety.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-2Q-SCAN")]
    public async Task TwoQueueWorkingSetSurvivesJumboReadAndColdScanWithMemoAndLargeBudget()
    {
        string tempDir = TestRunTemp.CreateFolder("2q-scan").FullName;

        // 8 GiB (> int.MaxValue) constructs without int overflow.
        using (CachedFrameSource largeBudget = new(
            new SyntheticStreamSource([]),
            new CachedFrameSourceOptions { EnableDiskSpill = true, SpillDirectory = tempDir, MemoryBudget = LimitValue
                .Of(8L << 30) }))
        {
            await Assert.That(largeBudget.EnableDiskSpill).IsTrue();
        }

        const int totalFrames = 12_001;
        const int jumboId = 6_000;
        int[] lengths = new int[totalFrames];
        for (int i = 0; i < lengths.Length; i++)
        {
            lengths[i] = i == jumboId
                ? 2 * 1024 * 1024
                : 1_000;
        }

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using CachedFrameSource source = new(new SyntheticStreamSource(lengths), options);
        SourceTestFixture.InitializeAndStartSource(source);
        while (source.NextFrame() is not null)
        {
        }

        int[] hotIds = [0, 20, 40, 60];
        for (int i = 0; i < hotIds.Length; i++)
        {
            await Assert.That(source.FrameById(hotIds[i])).IsNotNull();
        }

        for (int i = 0; i < 25; i++)
        {
            await Assert.That(source.FrameById(2_000 + (i * 20))).IsNotNull();
        }

        for (int i = 0; i < hotIds.Length; i++)
        {
            await Assert.That(source.FrameById(hotIds[i])).IsNotNull();
        }

        // Jumbo read + 10x cold linear scan.
        await Assert.That(source.FrameById(jumboId)).IsNotNull();
        for (int id = 200; id < totalFrames; id += 15)
        {
            if (id != jumboId)
            {
                await Assert.That(source.FrameById(id)).IsNotNull();
            }
        }

        long hitsBefore = source.CacheHitCount;
        long missesBefore = source.CacheMissCount;
        for (int i = 0; i < hotIds.Length; i++)
        {
            await Assert.That(source.FrameById(hotIds[i])).IsNotNull();
        }

        await Assert.That(source.CacheMissCount - missesBefore).IsEqualTo(0L);
        await Assert.That(source.CacheHitCount - hitsBefore).IsGreaterThanOrEqualTo(4L);
        await Assert.That(source.ResidentPayloadBytes).IsLessThanOrEqualTo((1L << 20) + CachedFrameSourceOptions
            .MinSpillBlockSize);

        // Sequential walk within one block hits per-thread memo (<= 1 shared cache lookup).
        long sharedBefore = source.CacheHitCount + source.CacheMissCount;
        for (int id = 0; id < 15; id++)
        {
            await Assert.That(source.FrameById(id)).IsNotNull();
        }

        await Assert.That((source.CacheHitCount + source.CacheMissCount) - sharedBefore).IsLessThanOrEqualTo(1L);
    }

    #endregion

    #region Batch read, concurrency, and limits tests

    /// <summary>Proves <see cref="CachedFrameSource.FramesById"/> parity in both modes and &lt;= 1 block read per
    /// spanned block.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-BATCH-READ")]
    public async Task FramesByIdMatchesFrameByIdInBothModesAndReusesSpillBlocks()
    {
        // 1. RAM-only mode crossing the 16,384-slot chunk boundary.
        int[] ramLengths = new int[17_000];
        Array.Fill(ramLengths, 32);
        using (CachedFrameSource ramSource = new(new SyntheticStreamSource(ramLengths)))
        {
            List<Frame> frames = RandomAccessEquivalence.StartAndReadAll(ramSource);
            await Assert.That(frames.Count).IsEqualTo(17_000);

            foreach ((string name, FrameId first, int len) in new (string, FrameId, int)[]
            {
                ("empty", 0, 0),
                ("chunk-boundary", 16_370, 32),
                ("tail-and-oob", 16_990, 20),
                ("invalid", FrameId.Invalid, 4),
            })
            {
                string? mismatch = RandomAccessEquivalence.FindBatchMismatch(ramSource, first, len, name);
                await Assert.That(mismatch).IsNull();
            }
        }

        // 2. Disk-spill mode: parity + <= 1 disk read per spanned 64 KiB block across 500 contiguous frames.
        string tempDir = TestRunTemp.CreateFolder("batch-read").FullName;
        int[] spillLengths = new int[3_000];
        Array.Fill(spillLengths, 512);

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            SpillBlockSize = CachedFrameSourceOptions.DefaultSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using FileSpillStorage backing = new(tempDir);
        using CountingSpillStorage counting = new(backing);
        using SyntheticStreamSource innerSpill = new(spillLengths);
        using CachedFrameSource spillSource = new(innerSpill, options, counting);
        SourceTestFixture.InitializeAndStartSource(spillSource);

        // Read 2,500 frames (leaving 500 future unindexed IDs).
        for (int i = 0; i < 2_500; i++)
        {
            await Assert.That(spillSource.NextFrame()).IsNotNull();
        }

        await Assert.That(spillSource.IsSpillingToDisk).IsTrue();

        foreach ((string name, FrameId first, int len) in new (string, FrameId, int)[]
        {
            ("empty", 0, 0),
            ("spilled-block-boundary", 100, 180),
            ("active-tail-and-unindexed", 2_480, 40),
            ("invalid-id", FrameId.Invalid, 5),
        })
        {
            string? mismatch = RandomAccessEquivalence.FindBatchMismatch(spillSource, first, len, name);
            await Assert.That(mismatch).IsNull();
        }

        // Force block reads on 500 contiguous cold frames (~266 KiB across ~5 contiguous 64 KiB blocks -> 1 coalesced
        // positional read).
        int readsBefore = counting.ReadCalls;
        Frame?[] span500 = new Frame?[500];
        int got500 = spillSource.FramesById(0, span500);
        int deltaReads = counting.ReadCalls - readsBefore;

        await Assert.That(got500).IsEqualTo(500);
        await Assert.That(deltaReads).IsEqualTo(1);

        // Cancellation is observed cleanly.
        using CancellationTokenSource cts = new();
        cts.Cancel();
        await Assert.That(() =>
        {
            Frame?[] dst = new Frame?[128];
            _ = spillSource.FramesById(0, dst, cts.Token);
        }).Throws<OperationCanceledException>();
    }

    /// <summary>Proves 1 writer + 6 concurrent readers + FrameSkipped + racing Dispose and
    /// Dispose-in-FrameSkipped.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-CONCURRENCY")]
    public async Task ConcurrentWriterReadersFrameSkippedAndDisposeHaveNoRacesOrDeadlocks()
    {
        string tempDir = TestRunTemp.CreateFolder("concurrency").FullName;
        const int frameCount = 5_000;
        int[] lengths = new int[frameCount];
        for (int i = 0; i < lengths.Length; i++)
        {
            lengths[i] = 256 + ((i % 5) * 128);
        }

        CachedFrameSourceOptions options = new()
        {
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
        };

        using (CachedFrameSource source = new(new SyntheticStreamSource(lengths, skipEvery: 250), options))
        {
            int observedSkips = 0;
            source.FrameSkipped += (_, _) => Interlocked.Increment(ref observedSkips);
            SourceTestFixture.InitializeAndStartSource(source);

            int published = -1;
            Exception? fault = null;
            using ManualResetEventSlim doneWriting = new(initialState: false);

            Thread writer = new(() =>
            {
                try
                {
                    for (int i = 0; i < frameCount; i++)
                    {
                        Frame? next = source.NextFrame();
                        if (next is null)
                        {
                            throw new InvalidOperationException("Unexpected premature EOF.");
                        }

                        Volatile.Write(ref published, i);
                    }
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref fault, ex);
                }
                finally
                {
                    doneWriting.Set();
                }
            })
            {
                Name = "spill-cache-writer",
            };
            writer.Start();

            List<Task> readers = [];
            for (int r = 0; r < 6; r++)
            {
                int readerIndex = r;
                readers.Add(Task.Run(() =>
                {
                    Frame?[] batch = new Frame?[32];
                    int cursor = 0;
                    while (true)
                    {
                        int currentPublished = Volatile.Read(ref published);
                        if (currentPublished < 0)
                        {
                            if (doneWriting.IsSet)
                            {
                                break;
                            }

                            Thread.Yield();
                            continue;
                        }

                        if ((readerIndex & 1) == 0)
                        {
                            int target = (cursor * 13 + readerIndex * 7) % (currentPublished + 1);
                            Frame? frame = source.FrameById(target);
                            if (frame is null || !frame.Value.Data.Span.SequenceEqual(_BuildPayload(target, lengths[
                                target])))
                            {
                                throw new InvalidOperationException(Invariant($"Torn or missing frame at id {target}."));
                            }
                        }
                        else
                        {
                            int start = Math.Max(0, currentPublished - 31);
                            int got = source.FramesById(start, batch);
                            for (int j = 0; j < got; j++)
                            {
                                int id = start + j;
                                Frame? item = batch[j];
                                if (item is null || !item.Value.Data.Span.SequenceEqual(_BuildPayload(id, lengths[id])))
                                {
                                    throw new InvalidOperationException(Invariant($"Torn batch frame at id {id}."));
                                }
                            }
                        }

                        cursor++;
                        if (doneWriting.IsSet && cursor >= 120)
                        {
                            break;
                        }
                    }
                }));
            }

            await Task.WhenAll(readers).ConfigureAwait(false);
            writer.Join();

            await Assert.That(Volatile.Read(ref fault)).IsNull();
            await Assert.That(source.IsSpillingToDisk).IsTrue();
            await Assert.That(observedSkips).IsGreaterThan(0);

            // Race concurrent readers against Dispose().
            using ManualResetEventSlim startRace = new(initialState: false);
            List<Task> raceReaders = [];
            for (int r = 0; r < 4; r++)
            {
                raceReaders.Add(Task.Run(() =>
                {
                    startRace.Wait();
                    for (int i = 0; i < 300; i++)
                    {
                        try
                        {
                            _ = source.FrameById(i * 10);
                        }
                        catch (ObjectDisposedException)
                        {
                            break;
                        }
                    }
                }));
            }

            startRace.Set();
            source.Dispose();
            await Assert.That(async () => await Task.WhenAll(raceReaders).ConfigureAwait(false)).ThrowsNothing();
        }

        // Calling Dispose() directly from a FrameSkipped subscriber must not self-deadlock ReaderGate.
        int[] skipLengths = new int[400];
        Array.Fill(skipLengths, 1_024);
        CachedFrameSource selfDisposing = new(new SyntheticStreamSource(skipLengths, skipEvery: 10), options);
        selfDisposing.FrameSkipped += (_, _) => selfDisposing.Dispose();
        SourceTestFixture.InitializeAndStartSource(selfDisposing);

        for (int i = 0; i < 10; i++)
        {
            _ = selfDisposing.NextFrame();
        }

        // NextFrame triggers FrameSkipped -> Dispose() and must return null without mutating or spilling to the
        // disposed store.
        Frame? afterSelfDispose = selfDisposing.NextFrame();
        await Assert.That(afterSelfDispose).IsNull();
        await Assert.That(() => selfDisposing.NextFrame()).Throws<ObjectDisposedException>();
        await Assert.That(Directory.GetFileSystemEntries(tempDir)).IsEmpty();
    }

    /// <summary>Proves <c>cache.maxSpillSize + 1</c>, disk-full <see cref="IOException"/>, <c>off</c>, and opted-in
    /// fallback.</summary>
    [Test]
    [Property("Card", "TEST-CACHE-LIMITS")]
    public async Task CacheLimitsCapCleanlyAtMaxSpillSizeAndDiskFullWhilePreservingReadability()
    {
        // 1. Catalog check & texts
        await Assert.That(LimitCatalog.Check(SourcesLimits.Cache)).IsEmpty();

        // 2. Exceeding cache.maxSpillSize (16 MiB minimum) caps cleanly and preserves earlier frames +
        // AllowRandomAccessInner fallback.
        string tempDir = TestRunTemp.CreateFolder("limits-max-spill").FullName;
        CachedFrameSourceOptions capOptions = new()
        {
            AllowRandomAccessInner = true,
            EnableDiskSpill = true,
            SpillDirectory = tempDir,
            SpillBlockSize = CachedFrameSourceOptions.DefaultSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
            MaxSpillSize = LimitValue.Of(16L << 20), // 16 MiB
        };

        // 18 x 1 MiB frames via RandomFrameSource-like RA inner source so we cross 16 MiB fast and test RA fallback.
        using CachedFrameSource capped = new(new FixedSizeRandomAccessSource(20, 1024 * 1024), capOptions);
        SourceTestFixture.InitializeAndStartSource(capped);

        int readBeforeCap = 0;
        InvalidOperationException? limitEx = null;
        for (int i = 0; i < 20; i++)
        {
            try
            {
                _ = capped.NextFrame();
                readBeforeCap++;
            }
            catch (InvalidOperationException ex)
            {
                limitEx = ex;
                break;
            }
        }

        await Assert.That(limitEx).IsNotNull();
        await Assert.That(limitEx!.Message).Contains("cache.maxSpillSize");
        await Assert.That(capped.IsCacheCapped).IsTrue();
        await Assert.That(readBeforeCap).IsGreaterThan(0);

        // Repeat NextFrame throws the latched failure.
        await Assert.That(() => capped.NextFrame()).Throws<InvalidOperationException>();

        // Earlier published frames stay readable AND uncached future IDs fall back to the opted-in RA inner source.
        await Assert.That(capped.FrameById(0)).IsNotNull();
        await Assert.That(capped.FrameById(readBeforeCap - 1)).IsNotNull();
        await Assert.That(capped.FrameById(19)).IsNotNull();

        Frame?[] range = new Frame?[3];
        int rangeCount = capped.FramesById(17, range);
        await Assert.That(rangeCount).IsEqualTo(3);

        // 3. Simulated disk-full IOException caps cleanly with InnerException is IOException.
        string ioDir = TestRunTemp.CreateFolder("limits-enospc").FullName;
        using FileSpillStorage enospcBacking = new(ioDir);
        using CountingSpillStorage enospcStorage = new(enospcBacking) { FailNextAppendWithDiskFull = true };
        int[] ioLengths = new int[2_000];
        Array.Fill(ioLengths, 1_024);

        using SyntheticStreamSource ioInner = new(ioLengths);
        using CachedFrameSource ioCapped = new(
            ioInner,
            new CachedFrameSourceOptions
            {
                EnableDiskSpill = true,
                SpillDirectory = ioDir,
                MemoryBudget = LimitValue.Of(1L << 20),
            },
            enospcStorage);
        SourceTestFixture.InitializeAndStartSource(ioCapped);

        InvalidOperationException? ioEx = null;
        int ioPublished = 0;
        for (int i = 0; i < ioLengths.Length; i++)
        {
            try
            {
                _ = ioCapped.NextFrame();
                ioPublished++;
            }
            catch (InvalidOperationException ex)
            {
                ioEx = ex;
                break;
            }
        }

        await Assert.That(ioEx).IsNotNull();
        await Assert.That(ioEx!.InnerException is IOException).IsTrue();
        await Assert.That(ioCapped.IsCacheCapped).IsTrue();
        await Assert.That(ioCapped.FrameById(0)).IsNotNull();
        await Assert.That(ioCapped.FrameById(ioPublished - 1)).IsNotNull();
        await Assert.That(ioCapped.FrameById(ioPublished)).IsNull();

        // 4. LimitValue.Off for MemoryBudget keeps > 1 MiB entirely in RAM without spilling.
        string offDir = TestRunTemp.CreateFolder("limits-off").FullName;
        int[] offLengths = new int[1_500];
        Array.Fill(offLengths, 1_024);
        using CachedFrameSource offSource = new(
            new SyntheticStreamSource(offLengths),
            new CachedFrameSourceOptions
            {
                EnableDiskSpill = true,
                SpillDirectory = offDir,
                MemoryBudget = LimitValue.Off,
                MaxSpillSize = LimitValue.Off,
            });
        SourceTestFixture.InitializeAndStartSource(offSource);
        while (offSource.NextFrame() is not null)
        {
        }

        await Assert.That(offSource.IsSpillingToDisk).IsFalse();
        await Assert.That(Directory.GetFileSystemEntries(offDir)).IsEmpty();
    }

    /// <summary>Minimal zero-allocation prebuilt frame replay source for allocation checks.</summary>
    private sealed class PrebuiltReplaySource(Frame[] frames) : IFrameSource
    {
        private int _Index;

        public string UiName => "prebuilt-replay";

        public string? Description => null;

        public int? EstimatedFrameCount => frames.Length;

        public bool IsRunning => true;

        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
        {
        }

        public Frame? NextFrame(CancellationToken cancellationToken = default) => _Index < frames.Length
            ? frames[_Index++]
            : null;

        public void Dispose()
        {
        }
    }

    /// <summary>Deterministic fixed-payload random-access source used to test spill ceilings and RA fallback.</summary>
    private sealed class FixedSizeRandomAccessSource(int count, int payloadLength) : IRandomAccessFrameSource
    {
        private FrameInterfaceRegistry? _Registry;
        private FrameInterfaceId _InterfaceId = FrameInterfaceId.Invalid;
        private int _Next;

        public string UiName => "fixed-ra";

        public string? Description => null;

        public int? EstimatedFrameCount => count;

        public bool IsRunning => _Registry is not null;

        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
        {
            _Registry = registry;
            _InterfaceId = registry.Register(sourceId, "ra0", linkType: LinkType.Ethernet);
        }

        public Frame? NextFrame(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_Next >= count)
            {
                return null;
            }

            return _Build(_Next++);
        }

        public Frame? FrameById(FrameId id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!id.IsValid || id.Value >= count || _Registry is null)
            {
                return null;
            }

            return _Build(id.Value);
        }

        public void Dispose()
        {
        }

        private Frame _Build(int id)
        {
            byte[] payload = new byte[payloadLength];
            payload[0] = (byte)(id & 0xFF);
            payload[^1] = (byte)((id * 7) & 0xFF);
            return Frame.Create(
                id,
                new Timestamp(1_700_000_000_000_000_000L + (id * 1_000L)),
                payload,
                LinkType.Ethernet,
                _InterfaceId,
                _Registry!).Value;
        }
    }

    #endregion
}
