// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Allocation tests verifying zero per-frame byte-array allocations on the <see cref="LiveSource.NextFrame"/> hot path
/// inside a warmed 64 KiB <see cref="FrameSlabAllocator"/> slab.
/// </summary>
public sealed class LiveSourceAllocationTests
{
    #region Slab allocation tests

    [Test, Property("Card", "TEST-LIVE-SLAB-PERF")]
    public async Task Sequential64ByteFramesAllocateZeroBytesInsideWarmedSlabAndRespectThresholdAndZeroSlabOption()
    {
        byte[] smallPayload = new byte[64];
        smallPayload[0] = 0xAA;
        smallPayload[63] = 0x55;
        byte[] smallHdr = FakePcapNative.LinuxHeader(1_700_000_000, 123_456, 64);

        using FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 };
        native.SetRepeatingPacket(smallHdr, smallPayload);

        LiveSourceOptions slabOpts = new() { FrameSlabSize = 65_536 };
        bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? source, out _,
            slabOpts);
        await Assert.That(opened).IsTrue();

        using (LiveSource live = source!)
        {
            FrameInterfaceRegistry registry = new();
            live.Start(registry.RegisterSource(live), registry);

            // Warm up JIT and allocate the first 64 KiB slab (5 rounds * 200 * 64 B = 64,000 B total).
            // Each individual 200-frame round uses 12,800 B, so at least 4 of 5 rounds stay inside one slab and
            // allocate 0 bytes.
            _ = live.NextFrame();

            long minRoundAllocated = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    Frame? frame = live.NextFrame();
                    if (!frame.HasValue || frame.Value.Length != 64)
                    {
                        throw new InvalidOperationException("Unexpected frame shape during slab allocation check.");
                    }
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated < minRoundAllocated)
                {
                    minRoundAllocated = allocated;
                }
            }

            await Assert.That(minRoundAllocated).IsEqualTo(0L);

            // Passing a live cancelable CancellationToken across consecutive NextFrame calls reuses one registration (0
            // B/round).
            using CancellationTokenSource cts = new();
            _ = live.NextFrame(cts.Token);

            long minCancelableRoundAllocated = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 200; i++)
                {
                    Frame? frame = live.NextFrame(cts.Token);
                    if (!frame.HasValue || frame.Value.Length != 64)
                    {
                        throw new InvalidOperationException("Unexpected frame shape during cancelable slab allocation check.");
                    }
                }

                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated < minCancelableRoundAllocated)
                {
                    minCancelableRoundAllocated = allocated;
                }
            }

            await Assert.That(minCancelableRoundAllocated).IsEqualTo(0L);

            // Oversized frame (> 65_536 / 4 = 16_384 B) gets a dedicated backing array without replacing the active
            // slab.
            byte[] largePayload = new byte[20_000];
            largePayload[0] = 0x77;
            byte[] largeHdr = FakePcapNative.LinuxHeader(1_700_000_001, 0, 20_000);

            Frame beforeLarge = live.NextFrame()!.Value;
            native.EnqueueStep(new FakePacketStep(1, largeHdr, largePayload));
            Frame largeFrame = live.NextFrame()!.Value;
            Frame afterLarge = live.NextFrame()!.Value;

            MemoryMarshal.TryGetArray(beforeLarge.Data, out ArraySegment<byte> beforeSeg);
            MemoryMarshal.TryGetArray(largeFrame.Data, out ArraySegment<byte> largeSeg);
            MemoryMarshal.TryGetArray(afterLarge.Data, out ArraySegment<byte> afterSeg);

            await Assert.That(largeSeg.Array).IsNotSameReferenceAs(beforeSeg.Array);
            await Assert.That(afterSeg.Array).IsSameReferenceAs(beforeSeg.Array);
        }

        // FrameSlabSize = 0 allocates distinct backing arrays per frame.
        using FakePcapNative unslabbedNative = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 };
        unslabbedNative.SetRepeatingPacket(smallHdr, smallPayload);

        LiveSourceOptions noSlabOpts = new() { FrameSlabSize = 0 };
        bool noSlabOk = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), unslabbedNative,
            out LiveSource? noSlabSource, out _, noSlabOpts);
        await Assert.That(noSlabOk).IsTrue();

        using (LiveSource noSlab = noSlabSource!)
        {
            FrameInterfaceRegistry registry = new();
            noSlab.Start(registry.RegisterSource(noSlab), registry);

            Frame f1 = noSlab.NextFrame()!.Value;
            Frame f2 = noSlab.NextFrame()!.Value;

            MemoryMarshal.TryGetArray(f1.Data, out ArraySegment<byte> s1);
            MemoryMarshal.TryGetArray(f2.Data, out ArraySegment<byte> s2);
            await Assert.That(s1.Array).IsNotSameReferenceAs(s2.Array);
            await Assert.That(s1.Array!.Length).IsEqualTo(64);
            await Assert.That(s2.Array!.Length).IsEqualTo(64);
        }
    }

    #endregion
}
