// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sessions.Tests;

internal sealed class ReviewLifecycleTests
{
    private static readonly TimeSpan _Timeout = TimeSpan.FromSeconds(10);

    [Test]
    public async Task ShutdownBeforeStartEndsTheSourceJob()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        session.TryAddFrameSource(TestFrameSource.WithUdpFrames(0), out _, out _);
        JobInfo job = session.GetJobs().Single();
        session.Shutdown();
        await Assert.That(job.Status).IsEqualTo(JobStatus.Cancelled);
        await Assert.That(job.EndTime).IsNotNull();
    }

    [Test]
    public async Task DisposedSessionDetachesSourceStop()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        session.TryAddFrameSource(TestFrameSource.WithUdpFrames(0), out FrameSourceInfo? info, out _);
        session.TryStart(out _);
        session.WaitForCompletion();
        session.Dispose();
        await Assert.That(info!.IsStoppable).IsFalse();
    }

    [Test]
    public async Task ZeroBudgetPollSeesAnAlreadyEndedSource()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        session.TryAddFrameSource(TestFrameSource.WithUdpFrames(0), out _, out _);
        session.TryStart(out _);
        session.WaitForCompletion();
        await Assert.That(session.WaitForCompletion(TimeSpan.Zero)).IsTrue();
    }

    [Test]
    public async Task LinkedCancellationPreservesTheEndReason()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        using ManualResetEventSlim running = new(false);
        session.TryAddJob("linked", "", token =>
        {
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token);
            running.Set();
            if (!linked.Token.WaitHandle.WaitOne(_Timeout))
            {
                throw new TimeoutException();
            }
            linked.Token.ThrowIfCancellationRequested();
        }, out JobInfo? job, out _);
        await Assert.That(running.Wait(_Timeout)).IsTrue();
        job!.Cancel();
        job.Join();
        await Assert.That(job.Status).IsEqualTo(JobStatus.Cancelled);
        await Assert.That(job.EndReason).IsEqualTo(JobEndReason.UserCancelled);
    }

    [Test]
    public async Task JoinCanWaitForAJobAfterTimedShutdown()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        using ManualResetEventSlim release = new(false);
        using ManualResetEventSlim running = new(false);
        session.TryAddJob("running", "", _ =>
        {
            running.Set();
            release.Wait(_Timeout, CancellationToken.None);
        }, out JobInfo? job, out _);
        await Assert.That(running.Wait(_Timeout)).IsTrue();
        session.Shutdown(TimeSpan.Zero);
        Task joined = Task.Run(job!.Join);
        release.Set();
        await joined.WaitAsync(_Timeout);
        await Assert.That(job.Status).IsNotEqualTo(JobStatus.Running);
    }

    [Test]
    public async Task ForeignViewIsRejectedWhenTwoSessionsShareTheirInitialStack()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session first = new(stack);
        using Session second = new(stack);
        await Assert.That(first.CurrentStack.IsCurrent(second)).IsFalse();
    }

    [Test]
    public async Task ARefusedDescriptionLeavesNoRegisteredJob()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        await Assert.That(() => session.TryAddJob("name", null!, static _ => { }, out _, out _))
            .ThrowsExactly<ArgumentNullException>();
        await Assert.That(session.GetJobs().Count).IsEqualTo(0);
    }

    [Test]
    public async Task UnsubscribingAnIdleSourceEndsItsRetainedHandle()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        session.TryAddFrameSource(TestFrameSource.WithUdpFrames(0), out _, out _);
        JobInfo job = session.GetJobs().Single();
        await Assert.That(session.TryUnsubscribe(job, out _)).IsTrue();
        await Task.Run(job.Join).WaitAsync(_Timeout);
        await Assert.That(job.Status).IsEqualTo(JobStatus.Cancelled);
        await Assert.That(job.EndReason).IsEqualTo(JobEndReason.UserCancelled);
    }

    [Test]
    public async Task OnlyOneCallerCanClaimAnUnsubscribe()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        using ManualResetEventSlim cancelled = new(false);
        using ManualResetEventSlim release = new(false);
        session.TryAddJob("hold", "", token =>
        {
            using CancellationTokenRegistration registration = token.Register(cancelled.Set);
            if (!release.Wait(_Timeout, CancellationToken.None))
            {
                throw new TimeoutException();
            }
        }, out JobInfo? job, out _);
        Task<bool> first = Task.Run(() => session.TryUnsubscribe(job!, out _));
        try
        {
            await Assert.That(cancelled.Wait(_Timeout)).IsTrue();
            await Assert.That(session.TryUnsubscribe(job!, out SessionFailure? failure)).IsFalse();
            await Assert.That(failure!.Value.Code).IsEqualTo(SessionErrorCode.JobTerminal);
        }
        finally
        {
            release.Set();
        }
        await Assert.That(await first.WaitAsync(_Timeout)).IsTrue();
    }

    private sealed class RestartOnShutdown(Session session) : ISessionListener
    {
        public string UiName => "restart on shutdown";
        internal SessionFailure? Failure { get; private set; }
        public void OnNewPackets(ISessionReader reader, int fromIndex, int toIndexExclusive) { }
        public void OnShuttingDown()
        {
            session.TryRestart(TestHarness.CreateStack, out _, out SessionFailure? failure);
            Failure = failure;
        }
    }

    [Test]
    public async Task ListenerCanObserveRestartRefusalDuringShutdown()
    {
        using Stack stack = TestHarness.CreateStack();
        Session session = new(stack);
        RestartOnShutdown listener = new(session);
        session.TryAddListener(listener, out _, out _);
        session.TryStart(out _);
        await Task.Run(() => session.Shutdown()).WaitAsync(_Timeout);
        session.Dispose();
        await Assert.That(listener.Failure!.Value.Code).IsEqualTo(SessionErrorCode.InvalidPhase);
    }

    private sealed class RestartingVisitor(RestartRig rig) : IPacketVisitor
    {
        public bool Visit(Packet packet)
        {
            rig.RestartOntoStandard();
            return true;
        }
    }

    [Test]
    public async Task VisitStopsWhenRestartFinishesInsideTheFirstCallback()
    {
        using RestartRig rig = new(3);
        ParseOptions options = new(FieldTreeMode.Build);
        bool ok = rig.Session.TryVisitPackets(0, 3, in options, rig.Session.CurrentStack, new RestartingVisitor(rig),
            out int visited, out SessionFailure? failure);
        await Assert.That(ok).IsFalse();
        await Assert.That(visited).IsEqualTo(1);
        await Assert.That(failure!.Value.Code).IsEqualTo(SessionErrorCode.QueriesDisabled);
    }

    [Test]
    public async Task ForeignOptionsAreRejectedOnSharedStack()
    {
        using RestartRig rig = new(1);
        using Session foreign = new(rig.InitialStack);
        ParseOptions options = new(FieldTreeMode.Build);
        bool ok = rig.Session.TryGetPacket(0, in options, foreign.CurrentStack, null, out _,
            out SessionFailure? failure);
        await Assert.That(ok).IsFalse();
        await Assert.That(failure!.Value.Code).IsEqualTo(SessionErrorCode.OptionsStackMismatch);
    }

    [Test]
    public async Task ReinstallingAnyPreviouslyUsedStackIsRefusedBeforeTakingOwnership()
    {
        using RestartRig rig = new(1);
        Stack firstOwned = rig.RestartOntoStandard();
        foreach (Stack alias in new[] { firstOwned, rig.InitialStack })
        {
            await Assert.That(() => rig.Session.TryRestart(_ => alias, out _, out _))
                .ThrowsExactly<ArgumentException>();
            await Assert.That(rig.Session.CurrentStack.Stack).IsSameReferenceAs(firstOwned);
        }
        rig.RestartOntoStandard();
        await Assert.That(() => rig.Session.TryRestart(_ => firstOwned, out _, out _))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(rig.Session.TryGetPacket(0, out _, out _)).IsTrue();
    }

    [Test]
    public async Task UndefinedReadModeFailsAtTheEntryPoint()
    {
        using RestartRig rig = new(1);
        await Assert.That(() => rig.Session.TryReadPackets(default, 0, [], (PacketReadMode)99, out _, out _, out _,
            out _))
            .ThrowsExactly<ArgumentOutOfRangeException>();
    }

    private sealed class FailingSubscription : ISessionListener, IValueCacheListener
    {
        public string UiName => "failing callback";
        public void OnNewPackets(ISessionReader session, int fromIndex, int toIndexExclusive) =>
            throw new FormatException();
        public void OnNewRows(ISessionReader session, ReadOnlyValueCache cache, int fromIndex, int toIndexExclusive) =>
            throw new FormatException();
    }

    [Test]
    public async Task FailedSubscriptionsLeaveActiveListsAndKeepTheirJobErrors()
    {
        using RestartRig rig = new(1);
        FailingSubscription listener = new();
        rig.Session.TryAddListener(listener, out ListenerInfo? info, out _);
        JobInfo job = rig.Session.GetJobs().Single(item => item.UiName == listener.UiName);
        job.Join();
        rig.Session.TryAddValueCache(listener, new ValueCacheRequest { FieldNames = ["udp.srcport"] }, out ValueCacheInfo? cache,
            out _);
        cache!.Job!.Join();
        await Assert.That(info!.Status).IsEqualTo(SubscriptionStatus.Failed);
        await Assert.That(cache.Status).IsEqualTo(SubscriptionStatus.Failed);
        await Assert.That(job.FailureException).IsTypeOf<FormatException>();
        await Assert.That(cache.Job.FailureException).IsTypeOf<FormatException>();
        await Assert.That(rig.Session.GetListeners().Count).IsEqualTo(0);
        await Assert.That(rig.Session.GetValueCaches().Count).IsEqualTo(0);
    }

    [Test]
    public async Task RestartUsesTheNamesCapturedAtRegistration()
    {
        string[] fields = ["udp.srcport"];
        ValueCacheRequest request = new() { FieldNames = fields };
        using RestartRig rig = new(1, new SessionOptions { ValueCache = request });
        rig.Session.TryAddValueCache(new NullValueCacheListener(), request, out ValueCacheInfo? cache, out _);
        fields[0] = "absent.mutated";
        rig.RestartOntoStandard();
        WaitHelper.WaitUntil(() => cache!.Cache.TryGetSeries<ulong>("udp.srcport", out ReadOnlyValueCacheSeries<ulong> series)
            && series.Handle.Count == 1);
        await Assert.That(cache!.Status).IsEqualTo(SubscriptionStatus.Active);
    }

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task GracefulShutdownDrainsSourceReads(int readKind)
    {
        using ManualResetEventSlim entered = new(false);
        using ManualResetEventSlim release = new(false);
        int overlap = 0;
        using RestartRig rig = new(1, wrapSource: inner => new HookedFrameSource(inner)
        {
            OnRead = () =>
            {
                entered.Set();
                if (!release.Wait(_Timeout))
                {
                    throw new TimeoutException();
                }
            },
            OnDispose = () => Volatile.Write(ref overlap, release.IsSet ? 0 : 1),
        });
        Task<bool> read = Task.Run(() => readKind switch
        {
            0 => rig.Session.TryGetFrame(0, out _, out _),
            1 => rig.Session.TryGetPacket(0, out _, out _),
            _ => rig.Session.ReadPackets(0, new Packet?[1]) == 1,
        });
        await Assert.That(entered.Wait(_Timeout)).IsTrue();
        Task shutdown = Task.Run(() => rig.Session.Shutdown());
        try
        {
            WaitHelper.WaitUntil(() => !rig.Session.QueriesEnabled);
        }
        finally
        {
            release.Set();
        }
        await Task.WhenAll(read, shutdown).WaitAsync(_Timeout);
        await Assert.That(overlap).IsEqualTo(0);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FinalEofAndRestartPublishOneCompletionPerListener(bool duringReplay)
    {
        using ManualResetEventSlim eof = new(false);
        using ManualResetEventSlim finish = new(false);
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        HookedFrameSource source = new(TestFrameSource.WithUdpFrames(1))
        {
            OnEnd = () =>
            {
                eof.Set();
                if (!finish.Wait(_Timeout))
                {
                    throw new TimeoutException();
                }
            },
            OnRead = () =>
            {
                if (duringReplay)
                {
                    finish.Set();
                    WaitHelper.WaitUntil(() => !session.MorePacketsExpected);
                }
            },
        };
        TestSessionListener early = new();
        session.TryAddListener(early, out _, out _);
        session.TryAddFrameSource(source, out _, out _);
        session.TryStart(out _);
        await Assert.That(eof.Wait(_Timeout)).IsTrue();
        try
        {
            session.RestartOrThrow(TestHarness.CreateStack);
        }
        finally
        {
            finish.Set();
        }
        session.WaitForCompletion();
        TestSessionListener late = new();
        session.TryAddListener(late, out _, out _);
        WaitHelper.WaitUntil(() => early.AllSourcesCompletedCount > 0 && late.AllSourcesCompletedCount > 0);
        await Assert.That(session.Phase).IsEqualTo(SessionPhase.Stopped);
        session.Shutdown();
        await Assert.That(early.AllSourcesCompletedCount).IsEqualTo(1);
        await Assert.That(late.AllSourcesCompletedCount).IsEqualTo(1);
    }

    private sealed class WatermarkListener : IValueCacheListener
    {
        private int _RowWatermark;
        private int _Delivered;
        internal int Delivered => Volatile.Read(ref _Delivered);
        internal List<int> Seen { get; } = [];
        public string UiName => "row watermark";

        public void OnStackChanged(ISessionReader session) => _RowWatermark = 0;

        public void OnNewRows(ISessionReader session, ReadOnlyValueCache cache, int fromIndex, int toIndexExclusive)
        {
            if (cache.TryGetSeries<ulong>("udp.srcport", out ReadOnlyValueCacheSeries<ulong> series))
            {
                ValueCacheSeriesHandle<ulong> handle = series.Handle;
                foreach (ValueCacheRow<ulong> row in handle.EnumerateFrom(_RowWatermark))
                {
                    Seen.Add(row.PacketId);
                }
                _RowWatermark = handle.Count;
                Volatile.Write(ref _Delivered, Seen.Count);
            }
        }
    }

    [Test]
    public async Task ReadmeWatermarkReadsEveryRowAgainAfterRestart()
    {
        using RestartRig rig = new(2);
        WatermarkListener listener = new();
        rig.Session.TryAddValueCache(listener, new ValueCacheRequest { FieldNames = ["udp.srcport"] }, out _, out _);
        WaitHelper.WaitUntil(() => listener.Delivered == 2);
        rig.RestartOntoStandard();
        WaitHelper.WaitUntil(() => listener.Delivered == 4);
        rig.Session.Shutdown();
        await Assert.That(listener.Seen.SequenceEqual([0, 1, 0, 1])).IsTrue();
    }

    private sealed class RefusedExporter : IPacketListener, IParseDemandSource, IDisposable
    {
        internal bool ThrowOnFinish { get; init; }
        internal int Finishes { get; private set; }
        internal int Disposals { get; private set; }
        public string UiName => "refused";
        public string? Description => null;
        public ParseDemand ParseDemand => throw new FormatException();
        public bool OnPacket(Packet packet) => true;
        public void OnFinish()
        {
            Finishes++;
            if (ThrowOnFinish)
            {
                throw new IOException("finish");
            }
        }
        public void Dispose() => Disposals++;
    }

    [Test]
    public async Task ExceptionalExportSetupReleasesResourcesExactlyOnce()
    {
        using RestartRig rig = new(1);
        RefusedExporter exporter = new();
        await Assert.That(() => SessionExport.TryStart(rig.Session, "export", _ => exporter, 0, 1, null, out _, out _, out _))
            .ThrowsExactly<FormatException>();
        await Assert.That(exporter.Finishes).IsEqualTo(1);
        await Assert.That(exporter.Disposals).IsEqualTo(1);
        await Assert.That(() => SessionExport.TryStart(rig.Session, " ", _ => throw new FormatException(), 0, 1, null,
            out _, out _, out _))
            .ThrowsExactly<SessionException>();
    }

    [Test]
    public async Task BothExportSetupAndCleanupFailuresRemainInspectable()
    {
        using RestartRig rig = new(1);
        RefusedExporter exporter = new() { ThrowOnFinish = true };
        AggregateException? failure = null;
        try
        {
            SessionExport.TryStart(rig.Session, "export", _ => exporter, 0, 1, null, out _, out _, out _);
        }
        catch (AggregateException error)
        {
            failure = error;
        }
        await Assert.That(failure!.InnerExceptions[0]).IsTypeOf<FormatException>();
        await Assert.That(failure.InnerExceptions[1]).IsTypeOf<IOException>();
        await Assert.That(exporter.Disposals).IsEqualTo(1);
    }

    [Test]
    [Arguments(64)]
    [Arguments(4096)]
    public async Task OnePacketTailAtTheLargestExclusiveEndTerminates(int capacity)
    {
        int start = int.MaxValue - 1;
        int end = checked(start + Session.WindowLength(start, int.MaxValue, capacity));
        await Assert.That(end).IsEqualTo(int.MaxValue);
        await Assert.That(Session.WindowLength(end, end, capacity)).IsEqualTo(0);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RetiringStackReportsItsFailureOnceAcrossShutdown(bool timed)
    {
        using RestartRig rig = new(1);
        ProbeProtocol? probe = null;
        rig.Session.RestartOrThrow(registry => ProbeStack.Create(registry, out probe, throwOnShutdown: true));
        RetirableStack holder = rig.Session.StackHolder;
        await Assert.That(holder.TryAcquire()).IsTrue();
        rig.RestartOntoStandard();
        using ManualResetEventSlim entered = new(false);
        using ManualResetEventSlim finish = new(false);
        probe!.ShutdownHook = () =>
        {
            entered.Set();
            if (!finish.Wait(_Timeout))
            {
                throw new TimeoutException();
            }
        };
        Task retirement = Task.Run(holder.Release);
        await Assert.That(entered.Wait(_Timeout)).IsTrue();
        try
        {
            if (timed)
            {
                rig.Session.Shutdown(TimeSpan.Zero);
            }
            else
            {
                Task shutdown = Task.Run(rig.Session.Dispose);
                WaitHelper.WaitUntil(() => !rig.Session.QueriesEnabled);
                finish.Set();
                await shutdown.WaitAsync(_Timeout);
            }
        }
        finally
        {
            finish.Set();
        }
        await retirement.WaitAsync(_Timeout);
        AggregateException errors = rig.Session.ShutdownErrors!;
        await Assert.That(errors.InnerExceptions.Count).IsEqualTo(1);
        await Assert.That(errors.InnerExceptions[0].Message).Contains("probe shutdown failure");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference _RunCapturedWork(Session session)
    {
        object capture = new();
        session.TryAddJob("capture", "", _ => GC.KeepAlive(capture), out JobInfo? job, out _);
        job!.Join();
        return new WeakReference(capture);
    }

    [Test]
    public async Task CompletedJobHistoryReleasesTheWorkClosure()
    {
        using Stack stack = TestHarness.CreateStack();
        using Session session = new(stack);
        WeakReference capture = _RunCapturedWork(session);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        await Assert.That(capture.IsAlive).IsFalse();
        await Assert.That(session.GetJobs().Single().Status).IsEqualTo(JobStatus.Completed);
    }

    [Test]
    public async Task BudgetAppliesIndependentlyToTwoSourcesAndKeepsAcceptedFrames()
    {
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        builder.RegisterStandardProtocols();
        using Stack stack = builder.Build();
        Setting setting = manager.GetSetting("frames.maxCachedPayload")!;
        setting.SetPendingValue(SettingValue.Limit(NetworkInspector.Limits.LimitValue.Of(64)));
        setting.Apply();
        using Session session = new(stack);
        for (int i = 0; i < 2; i++)
        {
            session.TryAddFrameSource(TestFrameSource.WithUdpFrames(2), new FrameSourceAddOptions { CacheRandomAccess =
                true }, out _, out _);
        }
        session.TryStart(out _);
        session.WaitForCompletion();
        await Assert.That(session.PacketCount).IsEqualTo(2);
        foreach (JobInfo job in session.GetJobs())
        {
            await Assert.That(job.Status).IsEqualTo(JobStatus.Failed);
            await Assert.That(job.FailureException!.Message).Contains("frames.maxCachedPayload");
        }
        await Assert.That(session.TryGetFrame(0, out _, out _)).IsTrue();
        await Assert.That(session.TryGetFrame(1, out _, out _)).IsTrue();
        await Assert.That(session.TryRestart(TestHarness.CreateStack, out _, out _)).IsTrue();
        await Assert.That(session.PacketCount).IsEqualTo(2);
    }
}
