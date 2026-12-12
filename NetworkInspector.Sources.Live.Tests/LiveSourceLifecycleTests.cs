// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Verifies overload kernel drop counter monotonicity across 32-bit wrap-around, bounded stop/cancellation/duration
/// exits, pre-start and idempotent disposal, and concurrent <see cref="ReaderGate"/> handle safety.
/// </summary>
public sealed class LiveSourceLifecycleTests
{
    #region Overload and drop counters

    [Test, Property("Card", "TEST-LIVE-OVERLOAD")]
    public async Task DropCountersAdvanceMonotonicallyAcrossUInt32WrapAroundWithNoManagedQueue()
    {
        using FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 };
        byte[] payload = new byte[64];
        byte[] hdr = FakePcapNative.LinuxHeader(1_700_000_000, 100, (uint)payload.Length);

        // Interleave packets and timeout steps so stats poll at 0 -> 250 -> 4_294_967_290 -> 15 (32-bit wrap!).
        native.EnqueueStep(new FakePacketStep(0, StatsAfter: new NativePcapStats(10, 0, 0)));
        native.EnqueueStep(new FakePacketStep(0, StatsAfter: new NativePcapStats(500, 250, 2)));
        native.EnqueueStep(new FakePacketStep(1, hdr, payload));
        native.EnqueueStep(new FakePacketStep(0, StatsAfter: new NativePcapStats(1_000, 4_294_967_290u, 5)));
        native.EnqueueStep(new FakePacketStep(0, StatsAfter: new NativePcapStats(2_000, 15u, 7)));
        native.EnqueueStep(new FakePacketStep(-2));

        LiveSourceOptions opts = new() { KernelBufferSize = LimitValue.Of(32L << 20) };
        bool opened = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? source,
            out LiveCaptureError? err, opts);
        await Assert.That(opened).IsTrue();
        await Assert.That(err).IsNull();
        await Assert.That(native.LastBufferSize).IsEqualTo((int)(32L << 20));

        using (LiveSource live = source!)
        {
            FrameInterfaceRegistry registry = new();
            FrameSourceId sourceId = registry.RegisterSource(live);
            live.Start(sourceId, registry);

            Frame? first = live.NextFrame();
            await Assert.That(first.HasValue).IsTrue();
            await Assert.That(live.KernelDroppedFrameCount).IsEqualTo(250L);
            await Assert.That(live.InterfaceDroppedFrameCount).IsEqualTo(2L);

            Frame? end = live.NextFrame();
            await Assert.That(end.HasValue).IsFalse();

            // 4_294_967_290 + (15 - 4_294_967_290 mod 2^32) = 2^32 + 15 = 4_294_967_311.
            await Assert.That(live.KernelDroppedFrameCount).IsEqualTo(4_294_967_311L);
            await Assert.That(live.InterfaceDroppedFrameCount).IsEqualTo(7L);
        }
    }

    #endregion

    #region Stop, duration, cancellation, disposal, and concurrency

    [Test, Property("Card", "TEST-LIVE-STOP")]
    public async Task MaxFramesMaxDurationCancellationStopPreStartDisposeAndConcurrentRaceAreSafe()
    {
        byte[] payload = new byte[64];
        byte[] hdr = FakePcapNative.LinuxHeader(1_700_000_000, 100, (uint)payload.Length);

        // 1. MaxFrames = 2 returns two frames then null.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            native.EnqueueStep(new FakePacketStep(1, hdr, payload));
            native.EnqueueStep(new FakePacketStep(1, hdr, payload));
            native.EnqueueStep(new FakePacketStep(1, hdr, payload));

            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _,
                new LiveSourceOptions { MaxFrames = 2 });
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                await Assert.That(live.EstimatedFrameCount).IsEqualTo(2);
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                await Assert.That(live.NextFrame().HasValue).IsTrue();
                await Assert.That(live.NextFrame().HasValue).IsTrue();
                await Assert.That(live.NextFrame().HasValue).IsFalse();
                await Assert.That(live.ReadFrameCount).IsEqualTo(2);
                await Assert.That(live.IsRunning).IsFalse();
            }
        }

        // 2. MaxDuration = 20 ms on a silent link (timeout rc=0) exits cleanly once elapsed.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64, TimeoutWhenEmpty = true })
        {
            native.OnNextEx = static () => Thread.SpinWait(500);

            bool ok = LiveSource.TryOpenCore(
                FakePcapNative.SampleInterface(),
                native,
                out LiveSource? src,
                out _,
                new LiveSourceOptions { MaxDuration = TimeSpan.FromMilliseconds(20) });
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                Frame? frame = live.NextFrame();
                await Assert.That(frame.HasValue).IsFalse();
                await Assert.That(live.IsRunning).IsFalse();
            }
        }

        // 2b. Pre-cancelled token stops the capture permanently so a subsequent NextFrame returns null.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            native.EnqueueStep(new FakePacketStep(1, hdr, payload));
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                using CancellationTokenSource canceled = new();
                canceled.Cancel();

                await Assert.That(() => live.NextFrame(canceled.Token)).Throws<OperationCanceledException>();
                await Assert.That(live.IsRunning).IsFalse();
                await Assert.That(live.NextFrame().HasValue).IsFalse();
                await Assert.That(live.ReadFrameCount).IsEqualTo(0L);
            }
        }

        // 2c. Reaching MaxFrames releases the prior token registration so cancelling it later does not call BreakLoop.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            native.EnqueueStep(new FakePacketStep(1, hdr, payload));
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _,
                new LiveSourceOptions { MaxFrames = 1 });
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);
                using CancellationTokenSource cts = new();
                await Assert.That(live.NextFrame(cts.Token).HasValue).IsTrue();
                await Assert.That(live.NextFrame(cts.Token).HasValue).IsFalse();
                int breakCountBeforeCancel = native.BreakLoopCount;
                cts.Cancel();
                await Assert.That(native.BreakLoopCount).IsEqualTo(breakCountBeforeCancel);
            }
        }

        // 2d. Failed Start (unregistered source ID) leaves IsRunning == false and registers zero interfaces.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                await Assert.That(() => live.Start(new FrameSourceId(99), reg)).Throws<ArgumentException>();
                await Assert.That(live.IsRunning).IsFalse();
                await Assert.That(reg.Count).IsEqualTo(0);
            }
        }

        // 3. CancellationToken cancels a blocked NextEx via BreakLoop and throws OperationCanceledException.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            using ManualResetEventSlim enteredNextEx = new(false);
            using ManualResetEventSlim releaseNextEx = new(false);
            native.NextExEntered = enteredNextEx;
            native.BlockNextExUntilBreakLoop = releaseNextEx;

            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);

                using CancellationTokenSource cts = new();
                Task<Frame?> reader = Task.Run(() => live.NextFrame(cts.Token));
                await Assert.That(enteredNextEx.Wait(TimeSpan.FromSeconds(5))).IsTrue();
                cts.Cancel();

                await Assert.That(async () => await reader).Throws<OperationCanceledException>();
                await Assert.That(native.BreakLoopCount).IsGreaterThanOrEqualTo(1);
            }
        }

        // 4. Cross-thread Stop() triggers BreakLoop and makes NextFrame return null.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            using ManualResetEventSlim enteredNextEx = new(false);
            using ManualResetEventSlim releaseNextEx = new(false);
            native.NextExEntered = enteredNextEx;
            native.BlockNextExUntilBreakLoop = releaseNextEx;

            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _);
            await Assert.That(ok).IsTrue();
            using (LiveSource live = src!)
            {
                FrameInterfaceRegistry reg = new();
                live.Start(reg.RegisterSource(live), reg);

                Task<Frame?> reader = Task.Run(() => live.NextFrame());
                await Assert.That(enteredNextEx.Wait(TimeSpan.FromSeconds(5))).IsTrue();
                live.Stop();

                Frame? stopped = await reader;
                await Assert.That(stopped.HasValue).IsFalse();
                await Assert.That(native.BreakLoopCount).IsGreaterThanOrEqualTo(1);
            }
        }

        // 5. Pre-Start Dispose() and repeated Dispose() close the native handle exactly once.
        using (FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 })
        {
            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _);
            await Assert.That(ok).IsTrue();
            src!.Dispose();
            src.Dispose();
            await Assert.That(native.CloseCount).IsEqualTo(1);
        }

        // 6. Multi-thread race: reader + Stop() + Dispose() + drop-counter readers never overlap Close with active
        // NextEx.
        for (int round = 0; round < 20; round++)
        {
            using FakePcapNative native = new() { HeaderLayout = PcapHeaderLayout.LinuxLp64 };
            native.SetRepeatingPacket(hdr, payload);
            native.OnNextEx = static () => Thread.SpinWait(100);

            bool ok = LiveSource.TryOpenCore(FakePcapNative.SampleInterface(), native, out LiveSource? src, out _);
            await Assert.That(ok).IsTrue();

            LiveSource live = src!;
            FrameInterfaceRegistry reg = new();
            live.Start(reg.RegisterSource(live), reg);

            using Barrier startBarrier = new(3);
            Task readerTask = Task.Run(() =>
            {
                startBarrier.SignalAndWait();
                try
                {
                    for (int i = 0; i < 200; i++)
                    {
                        if (live.NextFrame() is null)
                        {
                            break;
                        }
                    }
                }
                catch (ObjectDisposedException)
                {
                    // Expected when concurrent Dispose closes the source mid-loop.
                }
            });

            Task statsTask = Task.Run(() =>
            {
                startBarrier.SignalAndWait();
                for (int i = 0; i < 200; i++)
                {
                    _ = live.KernelDroppedFrameCount;
                    _ = live.InterfaceDroppedFrameCount;
                    _ = live.IsRunning;
                }
            });

            Task disposerTask = Task.Run(() =>
            {
                startBarrier.SignalAndWait();
                Thread.SpinWait(250);
                live.Stop();
                live.Dispose();
            });

            await Task.WhenAll(readerTask, statsTask, disposerTask);
            await Assert.That(native.CloseCount).IsEqualTo(1);
            await Assert.That(native.CloseOverlappedActiveCall).IsFalse();
        }
    }

    #endregion
}
