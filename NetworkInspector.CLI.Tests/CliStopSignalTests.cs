// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// Integration tests for two-stage stop-signal handling (<c>Ctrl+C</c> / <c>SIGTERM</c>) in <c>ni</c>: first signal
/// finalizes
/// and publishes open outputs cleanly with exit code <c>0</c>, 1-second waiting hint names the active step, and second
/// signal
/// aborts within 1 second with exit code <c>130</c> without overwriting existing targets.
/// </summary>
internal sealed class CliStopSignalTests
{
    #region Test doubles

    /// <summary>
    /// Unbounded in-memory <see cref="IFrameSource"/> that yields <paramref name="framesBeforeGate"/> synthetic frames,
    /// invokes
    /// <paramref name="onBoundaryReached"/>, and then waits cooperatively on <see cref="CancellationToken"/>.
    /// </summary>
    private sealed class GatedSyntheticLiveSource(
        int framesBeforeGate,
        RandomFrameMode mode,
        Action onBoundaryReached) : IFrameSource
    {
        private readonly RandomFrameSource _Inner = new(
            new RandomSourceOptions
            {
                FrameCount = Math.Max(1, framesBeforeGate),
                Seed = 77,
                Mode = mode,
                MinFrameSize = 64,
                MaxFrameSize = 96,
            },
            "gated-live");

        private int _Delivered;
        private int _SignaledGate;
        private volatile bool _Stopped;

        /// <inheritdoc/>
        public string UiName => "gated-live";

        /// <inheritdoc/>
        public string? Description => null;

        /// <inheritdoc/>
        public bool IsRunning => !_Stopped;

        /// <inheritdoc/>
        public int? EstimatedFrameCount => null;

        /// <inheritdoc/>
        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry interfaceRegistry) =>
            _Inner.Start(sourceId, interfaceRegistry);

        /// <inheritdoc/>
        public Frame? NextFrame(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_Stopped)
            {
                return null;
            }

            if (_Delivered < framesBeforeGate)
            {
                Frame? next = _Inner.NextFrame(cancellationToken);
                _Delivered++;
                if (_Delivered == framesBeforeGate && Interlocked.Exchange(ref _SignaledGate, 1) == 0)
                {
                    onBoundaryReached();
                }

                return next;
            }

            if (Interlocked.Exchange(ref _SignaledGate, 1) == 0)
            {
                onBoundaryReached();
            }

            // Wait cooperatively for the first stop signal, matching an idle live interface.
            _ = cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        /// <summary>Marks the source stopped.</summary>
        public void Stop() => _Stopped = true;

        /// <inheritdoc/>
        public void Dispose() => _Inner.Dispose();
    }

    /// <summary>In-memory built-in plugin exposing <see cref="GatedSyntheticLiveSource"/> under the <c>Live</c> source
    /// kind.</summary>
    [PluginEntry("NetworkInspector.LiveSource", "Live source", "Test gated live plugin.")]
    public sealed class GatedLivePlugin : IPlugin
    {
        /// <summary>Per-async-flow opener factory configured by the active test.</summary>
        internal static AsyncLocal<Func<string, LiveSourceOptions, IFrameSource>?> Opener { get; } = new();

        /// <summary>Per-async-flow counter incremented when <see cref="StopAsync"/> executes cleanly.</summary>
        internal static AsyncLocal<StrongBox<int>?> StopCounter { get; } = new();

        /// <inheritdoc/>
        public void Configure(IPluginBuilder builder)
        {
            builder.AddSource(LiveSourceRegistration.Create((selector, opts) =>
            {
                Func<string, LiveSourceOptions, IFrameSource>? factory = Opener.Value;
                if (factory is null)
                {
                    return (null, new LiveCaptureError(LiveCaptureErrorCode.ActivationFailed, "No test opener configured."));
                }

                return (factory(selector, opts), null);
            }));
            builder.AddSettings(SettingScope.Profile, static settings =>
            {
                foreach (LimitDefinition definition in LiveLimits.All)
                {
                    settings.RegisterLimit(definition);
                }
            });
        }

        /// <inheritdoc/>
        public ValueTask StopAsync(CancellationToken cancellationToken)
        {
            if (StopCounter.Value is { } box)
            {
                _ = Interlocked.Increment(ref box.Value);
            }

            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// Test plugin contributing a stream frame exporter (<c>HungFrame</c>) and packet exporter (<c>HungPacket</c>)
    /// whose
    /// <c>OnFinish</c> blocks on a gate so the 1-second waiting hint and 2nd-signal forced exit <c>130</c> can be
    /// verified deterministically.
    /// </summary>
    [PluginEntry("Test.HungExporter", "Hung exporter", "Blocks in OnFinish until released by the test.")]
    public sealed class HungFinishExporterPlugin : IPlugin
    {
        /// <summary>Gate set when <c>OnFinish</c> is entered.</summary>
        internal static AsyncLocal<ManualResetEventSlim?> FinishEntered { get; } = new();

        /// <summary>Gate the test sets in <c>finally</c> to let the background finish return.</summary>
        internal static AsyncLocal<ManualResetEventSlim?> ReleaseFinish { get; } = new();

        /// <inheritdoc/>
        public void Configure(IPluginBuilder builder)
        {
            builder.AddFrameExporter(new ExporterRegistration<IFrameListener>(
                Format: "HungFrame",
                UiName: "Hung frame",
                Description: "Writes frame count and blocks in OnFinish.",
                FileExtension: ".hungf",
                RegisterOptions: static _ => { },
                Creation: ExporterCreation.ForStreams<IFrameListener>(_CreateFrame)));
            builder.AddPacketExporter(new ExporterRegistration<IPacketListener>(
                Format: "HungPacket",
                UiName: "Hung packet",
                Description: "Writes packet count and blocks in OnFinish.",
                FileExtension: ".hungp",
                RegisterOptions: static _ => { },
                Creation: ExporterCreation.ForStreams<IPacketListener>(_CreatePacket)));
        }

        private static bool _CreateFrame(StreamExportRequest req, [NotNullWhen(true)] out IFrameListener? listener,
            [NotNullWhen(false)] out PluginError? err)
        {
            if (!req.Target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure))
            {
                listener = null;
                err = new PluginError(PluginErrorCode.FileUnreadable, failure);
                return false;
            }

            listener = new HungListener(stream);
            err = null;
            return true;
        }

        private static bool _CreatePacket(StreamExportRequest req, [NotNullWhen(true)] out IPacketListener? listener,
            [NotNullWhen(false)] out PluginError? err)
        {
            if (!req.Target.TryOpenWrite(ExportEntryName.Main, out Stream? stream, out string failure))
            {
                listener = null;
                err = new PluginError(PluginErrorCode.FileUnreadable, failure);
                return false;
            }

            listener = new HungListener(stream);
            err = null;
            return true;
        }

        /// <summary>Writes partial staging bytes on item arrival and blocks inside <see cref="OnFinish"/>.</summary>
        private sealed class HungListener(Stream stream) : IFrameListener, IPacketListener, IDisposable
        {
            /// <inheritdoc/>
            public string UiName => "HungListener";

            /// <inheritdoc/>
            public string? Description => null;

            /// <inheritdoc/>
            public bool OnFrame(Frame frame)
            {
                stream.Write("staged-partial"u8);
                return true;
            }

            /// <inheritdoc/>
            public bool OnPacket(Packet packet)
            {
                stream.Write("staged-partial"u8);
                return true;
            }

            /// <inheritdoc/>
            public void OnFinish()
            {
                FinishEntered.Value?.Set();
                _ = ReleaseFinish.Value?.Wait(TimeSpan.FromSeconds(60));
                stream.Write("-completed"u8);
                stream.Flush();
            }

            /// <inheritdoc/>
            public void Dispose() => stream.Dispose();
        }
    }

    private static IReadOnlyList<Type> _PluginsWithGatedLive(bool includeHungExporter = false) =>
        includeHungExporter
            ?
            [
                typeof(StandardProtocolsPlugin),
                typeof(FileSourcesPlugin),
                typeof(RandomSourcePlugin),
                typeof(GatedLivePlugin),
                typeof(ExportersPlugin),
                typeof(HungFinishExporterPlugin),
            ]
            :
            [
                typeof(StandardProtocolsPlugin),
                typeof(FileSourcesPlugin),
                typeof(RandomSourcePlugin),
                typeof(GatedLivePlugin),
                typeof(ExportersPlugin),
            ];

    #endregion

    #region Graceful 1st stop signal

    /// <summary>
    /// Verifies that the first stop signal stops reading at the earliest frame boundary while keeping exporter
    /// finalization
    /// uncancelled, publishes valid 3-record outputs across <c>pcapng</c>, <c>blf</c>, <c>json</c>, <c>parquet</c>,
    /// <c>duckdb</c>,
    /// <c>stdout</c>, and <c>--split-count</c> on both live and file/random inputs with exit code <c>0</c>, and leaves
    /// zero-match
    /// runs empty without touching <c>--overwrite</c> targets.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-STOP-GRACEFUL")]
    [Category("Slow")]
    public async Task FirstStopSignalFinalizesAndPublishesOpenOutputsAcrossFormatsAndPreservesOverwriteOnZeroMatches()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> plugins = _PluginsWithGatedLive();

        // Helper running a command where the 1st stop signal fires right after 3 frames are read from an unbounded live
        // source.
        async Task<CliResult> RunStoppedLiveAsync(RandomFrameMode mode, params string[] args)
        {
            CliStop? capturedStop = null;
            StrongBox<int> stopCount = new(0);
            GatedLivePlugin.StopCounter.Value = stopCount;
            GatedLivePlugin.Opener.Value = (_, _) => new GatedSyntheticLiveSource(3, mode, () => capturedStop
                ?.Signal());
            using MemoryStream outBuf = new();
            CliResult res = await sandbox.RunAsync(
                args,
                io => io with
                {
                    BuiltInPlugins = plugins,
                    OutStream = outBuf,
                    OnStopCreated = stop => capturedStop = stop,
                });
            await Assert.That(stopCount.Value).IsEqualTo(1);
            string stdoutText = outBuf.Length > 0
                ? Encoding.UTF8.GetString(outBuf.ToArray())
                : res.Out;
            return new CliResult(res.Exit, stdoutText, res.Error);
        }

        // 1. Live ni convert -> pcapng & blf (3 frames finalized and readable).
        string pcapngLive = sandbox.Combine("live-stop.pcapng");
        CliResult convPcapng = await RunStoppedLiveAsync(RandomFrameMode.UdpIPv4, "convert", "live:interface=eth0", "-o", pcapngLive);
        await Assert.That(convPcapng.Exit).IsEqualTo(0).Because(convPcapng.Error);
        await Assert.That(convPcapng.Error).Contains("Stopping");
        await Assert.That(convPcapng.Error).Contains("3 frames");
        await Assert.That(_CountPcapngFrames(pcapngLive)).IsEqualTo(3);

        string blfLive = sandbox.Combine("live-stop.blf");
        CliResult convBlf = await RunStoppedLiveAsync(RandomFrameMode.Can, "convert", "live:interface=can0", "-o", blfLive, "-f", "blf");
        await Assert.That(convBlf.Exit).IsEqualTo(0).Because(convBlf.Error);
        await Assert.That(await _CountConvertedFramesViaCliAsync(sandbox, blfLive)).IsEqualTo(3);

        // 2. Live ni export -> json, parquet, duckdb, and stdout (3 packets finalized and readable).
        string jsonLive = sandbox.Combine("live-stop.json");
        CliResult expJson = await RunStoppedLiveAsync(RandomFrameMode.UdpIPv4, "export", "live:interface=eth0", "-o", jsonLive, "-f", "json");
        await Assert.That(expJson.Exit).IsEqualTo(0).Because(expJson.Error);
        using (JsonDocument jsonDoc = JsonDocument.Parse(await File.ReadAllTextAsync(jsonLive)))
        {
            await Assert.That(jsonDoc.RootElement.GetArrayLength()).IsEqualTo(3);
        }

        string parquetLive = sandbox.Combine("live-stop-parquet");
        CliResult expParquet = await RunStoppedLiveAsync(RandomFrameMode.UdpIPv4, "export", "live:interface=eth0", "-o", parquetLive, "-f", "parquet");
        await Assert.That(expParquet.Exit).IsEqualTo(0).Because(expParquet.Error);
        await Assert.That(_CountParquetRows(parquetLive)).IsEqualTo(3L);

        string duckLive = sandbox.Combine("live-stop.duckdb");
        CliResult expDuck = await RunStoppedLiveAsync(RandomFrameMode.UdpIPv4, "export", "live:interface=eth0", "-o", duckLive, "-f", "duckdb");
        await Assert.That(expDuck.Exit).IsEqualTo(0).Because(expDuck.Error);
        await Assert.That(_CountDuckDbPackets(duckLive)).IsEqualTo(3L);

        CliResult expStdout = await RunStoppedLiveAsync(RandomFrameMode.UdpIPv4, "export", "live:interface=eth0", "-o", "-", "-f", "json:style=lines");
        await Assert.That(expStdout.Exit).IsEqualTo(0).Because(expStdout.Error);
        await Assert.That(expStdout.OutLines.Length).IsEqualTo(3);

        // 3. 100-frame random/file source stopped after 3 records via --progress 3 callback -> keeps 3-record file,
        // plus --split-count 2 keeps both splits!
        string randomSplitBase = sandbox.Combine("split.pcapng");
        CliStop? splitStop = null;
        CliResult splitRes = await sandbox.RunAsync(
            ["convert", "random:count=100,seed=9,mode=udp4", "-o", randomSplitBase, "--split-count", "2", "--progress", "3"],
            io => io with
            {
                Error = new SignalingWriter(io.Error, "Progress: 3 frames written", () => splitStop?.Signal()),
                OnStopCreated = stop => splitStop = stop,
            });
        await Assert.That(splitRes.Exit).IsEqualTo(0).Because(splitRes.Error);
        string split1 = sandbox.Combine("split_00001.pcapng");
        string split2 = sandbox.Combine("split_00002.pcapng");
        await Assert.That(_CountPcapngFrames(split1)).IsEqualTo(2);
        await Assert.That(_CountPcapngFrames(split2)).IsEqualTo(1);

        string randomJson = sandbox.Combine("random-stop.json");
        CliStop? randomExportStop = null;
        CliResult randomExpRes = await sandbox.RunAsync(
            ["export", "random:count=100,seed=9,mode=udp4", "-o", randomJson, "-f", "json", "--progress", "3"],
            io => io with
            {
                Error = new SignalingWriter(io.Error, "Progress: 3 packets exported", () => randomExportStop?.Signal()),
                OnStopCreated = stop => randomExportStop = stop,
            });
        await Assert.That(randomExpRes.Exit).IsEqualTo(0).Because(randomExpRes.Error);
        using (JsonDocument rDoc = JsonDocument.Parse(await File.ReadAllTextAsync(randomJson)))
        {
            await Assert.That(rDoc.RootElement.GetArrayLength()).IsEqualTo(3);
        }

        // 4. 0 matched records when 1st stop signal arrives: creates no new file, writes 0 bytes to stdout, and leaves
        // --overwrite untouched!
        string untouchedNew = sandbox.Combine("zero-new.json");
        CliResult zeroNew = await RunStoppedLiveAsync(
            RandomFrameMode.UdpIPv4,
            "export",
            "live:interface=eth0",
            "-o",
            untouchedNew,
            "--filter",
            "udp.port == 65534");
        await Assert.That(zeroNew.Exit).IsEqualTo(0);
        await Assert.That(File.Exists(untouchedNew)).IsFalse();

        string existingOverwrite = sandbox.Combine("existing-keep.json");
        await File.WriteAllTextAsync(existingOverwrite, "keep-original");
        CliResult zeroOverwrite = await RunStoppedLiveAsync(
            RandomFrameMode.UdpIPv4,
            "export",
            "live:interface=eth0",
            "-o",
            existingOverwrite,
            "--overwrite",
            "--filter",
            "udp.port == 65534");
        await Assert.That(zeroOverwrite.Exit).IsEqualTo(0);
        await Assert.That(await File.ReadAllTextAsync(existingOverwrite)).IsEqualTo("keep-original");

        CliResult zeroStdout = await RunStoppedLiveAsync(
            RandomFrameMode.UdpIPv4,
            "export",
            "live:interface=eth0",
            "-o",
            "-",
            "--filter",
            "udp.port == 65534");
        await Assert.That(zeroStdout.Exit).IsEqualTo(0);
        await Assert.That(zeroStdout.Out.Length).IsEqualTo(0);
    }

    #endregion

    #region Forced 2nd stop signal

    /// <summary>
    /// Verifies that when CLI shutdown still waits 1 second after the first stop signal, standard error names the
    /// active step
    /// with the <c>Ctrl+C</c> hint, and a second stop signal returns exit code <c>130</c> within 1 second while
    /// preserving
    /// pre-existing <c>--overwrite</c> destination files.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-STOP-FORCE")]
    [NotInParallel] // Asserts forced exit completes within 1 s; parallel CLI tests stretch wall-clock time.
    public async Task SecondStopSignalPrintsWaitingHintExitsOneHundredThirtyWithinOneSecondAndPreservesOverwriteTarget()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> plugins = _PluginsWithGatedLive(includeHungExporter: true);

        foreach ((string verb, string formatName, string ext) in new[] { ("convert", "HungFrame", ".hungf"), ("export", "HungPacket", ".hungp") })
        {
            string targetFile = sandbox.Combine("keep-me" + ext);
            await File.WriteAllTextAsync(targetFile, "intact-original-bytes");

            using ManualResetEventSlim finishEntered = new(false);
            using ManualResetEventSlim releaseFinish = new(false);
            HungFinishExporterPlugin.FinishEntered.Value = finishEntered;
            HungFinishExporterPlugin.ReleaseFinish.Value = releaseFinish;

            CliManualTimers timers = new();
            CliStop? activeStop = null;
            GatedLivePlugin.StopCounter.Value = null;
            GatedLivePlugin.Opener.Value = (_, _) => new GatedSyntheticLiveSource(2, RandomFrameMode.UdpIPv4, () =>
                activeStop?.Signal());

            StringWriter errWriter = new();
            StringWriter outWriter = new();
            string[] fullArgs = [verb, "live:interface=eth0", "-o", targetFile, "-f", formatName, "--overwrite", "--settings-path", sandbox.Base];
            CliIo io = new(TextWriter.Synchronized(outWriter), TextWriter.Synchronized(errWriter))
            {
                BaseDirectory = sandbox.Root,
                BuiltInPlugins = plugins,
                Time = timers,
                OnStopCreated = stop => activeStop = stop,
            };

            Task<int> runTask = Task.Run(() => CliEntry.RunAsync(fullArgs, io, CancellationToken.None));
            try
            {
                // Wait until 1st signal stopped reading and entered OnFinish ("finalizing output").
                bool entered = await Task.Run(() => finishEntered.Wait(TimeSpan.FromSeconds(15)));
                await Assert.That(entered).IsTrue();
                await Assert.That(runTask.IsCompleted).IsFalse();

                // Advance clock by 1 second -> waiting hint appears naming the active step.
                timers.Advance(TimeSpan.FromSeconds(1));
                string errAfterOneSecond = errWriter.ToString();
                await Assert.That(errAfterOneSecond).Contains("finalizing output");
                await Assert.That(errAfterOneSecond).Contains("Press Ctrl+C again to end at once.");

                // 2nd stop signal -> completes within 1 second with exit code 130 without publishing staging file!
                System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                activeStop!.Signal();
                int exit = await runTask.WaitAsync(TimeSpan.FromSeconds(1));
                sw.Stop();

                await Assert.That(exit).IsEqualTo(130);
                await Assert.That(sw.Elapsed).IsLessThan(TimeSpan.FromSeconds(1));
                await Assert.That(errWriter.ToString()).Contains("Ended at once while finalizing output.");
                await Assert.That(await File.ReadAllTextAsync(targetFile)).IsEqualTo("intact-original-bytes");
            }
            finally
            {
                releaseFinish.Set();
                if (activeStop is not null)
                {
                    await activeStop.RunEnded.WaitAsync(TimeSpan.FromSeconds(30));
                }
            }
        }
    }

    #endregion

    #region Verification helpers

    /// <summary>
    /// Exercises <see cref="CliStop"/> and <see cref="CliCommandSupport.RunWithStopAsync"/> guards, null-step messages,
    /// third-signal idempotency, timer disarm on disposal, callback exception containment, pre-cancelled outer token
    /// escalation,
    /// and orderly stop across <c>plugins</c>, <c>interfaces</c>, and <c>settings</c>.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test]
    public async Task CliStopCoversGuardsNullStepIdempotencyCallbackWarningAndInspectionCommands()
    {
        StringWriter err = new();
        CliManualTimers timers = new();
        CliIo io = new(TextWriter.Null, TextWriter.Synchronized(err))
        {
            Time = timers,
        };

        await Assert.That(() => CliStop.Create(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => CliCommandSupport.RunWithStopAsync(null!, static _ => Task.FromResult(0),
            CancellationToken.None))
            .Throws<ArgumentNullException>();
        await Assert.That(() => CliCommandSupport.RunWithStopAsync(io, null!, CancellationToken.None))
            .Throws<ArgumentNullException>();

        // 1. Null step waiting hint + forced end + 3rd signal idempotency + throwing callback warning.
        using (CliStop stop = CliStop.Create(io, CancellationToken.None))
        {
            await Assert.That(async () => await stop.UntilEndAsync(null!)).Throws<ArgumentNullException>();

            int forcedCode = 0;
            stop.ForcedEnd = code => forcedCode = code;
            using CancellationTokenRegistration throwingReg = stop.InputStopToken.Register(
                static () => throw new InvalidOperationException("callback boom"));

            stop.Signal();
            await Assert.That(stop.IsStopSignaled).IsTrue();
            await Assert.That(err.ToString()).Contains("Warning: a cancellation callback failed: callback boom");

            timers.Advance(TimeSpan.FromSeconds(1));
            await Assert.That(err.ToString()).Contains("Still stopping. Press Ctrl+C again to end at once.");

            stop.Signal();
            stop.Signal();
            await Assert.That(forcedCode).IsEqualTo(130);
            string text = err.ToString();
            int firstIdx = text.IndexOf("Ended at once while shutting down.", StringComparison.Ordinal);
            int lastIdx = text.LastIndexOf("Ended at once while shutting down.", StringComparison.Ordinal);
            await Assert.That(firstIdx).IsGreaterThanOrEqualTo(0);
            await Assert.That(lastIdx).IsEqualTo(firstIdx);
        }

        // 2. Dispose disarms waiting timer before 1 second elapses.
        StringWriter disposedErr = new();
        CliIo disposedIo = new(TextWriter.Null, disposedErr) { Time = timers };
        CliStop shortStop = CliStop.Create(disposedIo, CancellationToken.None);
        shortStop.Signal();
        shortStop.Dispose();
        await shortStop.RunEnded;
        timers.Advance(TimeSpan.FromSeconds(5));
        await Assert.That(disposedErr.ToString().Contains("Still stopping", StringComparison.Ordinal)).IsFalse();

        // 3. Outer token already cancelled -> 1st Signal escalates immediately to 130.
        using CancellationTokenSource preCancelled = new();
        await preCancelled.CancelAsync();
        using (CliStop preStop = CliStop.Create(disposedIo, preCancelled.Token))
        {
            await Assert.That(preStop.IsStopSignaled).IsTrue();
            Task<int> neverEnding = new TaskCompletionSource<int>().Task;
            preStop.Signal();
            int code = await preStop.UntilEndAsync(neverEnding);
            await Assert.That(code).IsEqualTo(130);
        }

        // 4. Pre-cancelled token on plugins, interfaces, and settings commands exits 0 cleanly.
        using CliSandbox sandbox = new();
        CliResult pluginsStopped = await sandbox.RunAsync(["plugins", "list"], preCancelled.Token);
        CliResult interfacesStopped = await sandbox.RunAsync(["interfaces", "list"], preCancelled.Token);
        CliResult settingsStopped = await sandbox.RunAsync(["settings", "list"], preCancelled.Token);
        await Assert.That(pluginsStopped.Exit).IsEqualTo(0);
        await Assert.That(interfacesStopped.Exit).IsEqualTo(0);
        await Assert.That(settingsStopped.Exit).IsEqualTo(0);
    }

    /// <summary>
    /// Forwards lines to an inner <see cref="TextWriter"/> and fires <paramref name="onTrigger"/> once a line contains
    /// <paramref name="trigger"/>.
    /// </summary>
    private sealed class SignalingWriter(TextWriter inner, string trigger, Action onTrigger) : TextWriter
    {
        private int _Triggered;

        /// <inheritdoc/>
        public override Encoding Encoding => Encoding.UTF8;

        /// <inheritdoc/>
        public override void WriteLine(string? value)
        {
            inner.WriteLine(value);
            if (value is not null
                && value.Contains(trigger, StringComparison.Ordinal)
                && Interlocked.Exchange(ref _Triggered, 1) == 0)
            {
                onTrigger();
            }
        }
    }

    private static int _CountPcapngFrames(string path)
    {
        using PcapngSource reader = PcapngSource.Open(path);
        FrameInterfaceRegistry reg = new();
        reader.Start(reg.RegisterSource(reader), reg);
        int count = 0;
        while (reader.NextFrame() is not null)
        {
            count++;
        }

        return count;
    }

    private static async Task<int> _CountConvertedFramesViaCliAsync(CliSandbox sandbox, string blfPath)
    {
        string roundTrip = sandbox.Combine(Invariant($"{Guid.NewGuid():N}.pcapng"));
        CliResult res = await sandbox.RunAsync("convert", blfPath, "-o", roundTrip);
        if (res.Exit != 0)
        {
            throw new InvalidOperationException(res.Error);
        }

        return _CountPcapngFrames(roundTrip);
    }

    private static long _CountParquetRows(string directory)
    {
        string packetsFile = Path.Combine(directory, "packets.parquet")
            .Replace('\\', '/')
            .Replace("'", "''", StringComparison.Ordinal);
        using DuckDB.NET.Data.DuckDBConnection conn = new("Data Source=:memory:");
        conn.Open();
        using DuckDB.NET.Data.DuckDBCommand cmd = conn.CreateCommand();
        cmd.CommandText = Invariant($"SELECT COUNT(*) FROM read_parquet('{packetsFile}')");
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static long _CountDuckDbPackets(string path)
    {
        using DuckDB.NET.Data.DuckDBConnection conn = new(Invariant($"Data Source={path};access_mode=READ_ONLY"));
        conn.Open();
        using DuckDB.NET.Data.DuckDBCommand cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM packets";
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    #endregion
}
