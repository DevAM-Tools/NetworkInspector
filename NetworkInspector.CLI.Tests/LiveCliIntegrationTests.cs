// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>Test-only built-in plugin replacing <see cref="LiveSourcePlugin"/> with a deterministic synthetic
/// opener.</summary>
[PluginEntry("NetworkInspector.LiveSource", "Live source", "Test in-memory live capture plugin.")]
public sealed class FakeSyntheticLivePlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        builder.AddSource(LiveSourceRegistration.Create(static (selector, opts) =>
        {
            int count = opts.MaxFrames > 0
                ? (int)opts.MaxFrames
                : 3;
            RandomSourceOptions syntheticOpts = new()
            {
                FrameCount = count,
                Seed = 42,
                Mode = RandomFrameMode.UdpIPv4,
                MinFrameSize = 64,
                MaxFrameSize = 128,
            };
            return (new RandomFrameSource(syntheticOpts, opts.UiName ?? selector), null);
        }));
        builder.AddSettings(Core.Settings.SettingScope.Profile, static settings =>
        {
            foreach (LimitDefinition definition in LiveLimits.All)
            {
                settings.RegisterLimit(definition);
            }
        });
    }
}

/// <summary>Test-only built-in plugin simulating an unavailable <c>Npcap</c>/<c>libpcap</c> runtime.</summary>
[PluginEntry("NetworkInspector.LiveSource", "Live source", "Test unavailable live capture plugin.")]
public sealed class FakeUnavailableLivePlugin : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        builder.AddSource(LiveSourceRegistration.Create(static (_, _) =>
            (null, new LiveCaptureError(LiveCaptureErrorCode.DriverNotInstalled, "Npcap (wpcap.dll) was not found."))));
        builder.AddSettings(Core.Settings.SettingScope.Profile, static settings =>
        {
            foreach (LimitDefinition definition in LiveLimits.All)
            {
                settings.RegisterLimit(definition);
            }
        });
    }
}

/// <summary>
/// End-to-end integration tests for <c>NetworkInspector.LiveSource</c> in <c>ni convert</c>, <c>ni export</c>,
/// <c>ni plugins list</c>, and <c>ni settings describe --limits</c>. All live opens run strictly in-memory through
/// injected fake plugins so zero real host adapters or network packets are ever accessed.
/// </summary>
internal sealed class LiveCliIntegrationTests
{
    #region In-memory test plugin seams

    /// <summary>Builds a built-in plugin roster replacing <see cref="LiveSourcePlugin"/> with
    /// <paramref name="liveReplacement"/>.</summary>
    private static IReadOnlyList<Type> _PluginsWith(Type liveReplacement) =>
    [
        typeof(StandardProtocolsPlugin),
        typeof(FileSourcesPlugin),
        typeof(RandomSourcePlugin),
        liveReplacement,
        typeof(ExportersPlugin),
    ];

    #endregion

    #region Plugin and CLI integration tests

    [Test, Property("Card", "TEST-LIVE-PLUGIN-CLI")]
    public async Task LivePluginRegistersLimitsValidatesOptionsMapsErrorsAndConvertsAndExportsBoundedCaptures()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> syntheticPlugins = _PluginsWith(typeof(FakeSyntheticLivePlugin));
        IReadOnlyList<Type> unavailablePlugins = _PluginsWith(typeof(FakeUnavailableLivePlugin));

        // 1. ni plugins list shows NetworkInspector.LiveSource loaded with Source 1, Setting 4.
        CliResult pluginsResult = await sandbox.RunAsync("plugins", "list");
        await Assert.That(pluginsResult.Exit).IsEqualTo(0);
        string liveRow = pluginsResult.OutLines.Single(static line => line.StartsWith("NetworkInspector.LiveSource  ", StringComparison.Ordinal));
        await Assert.That(liveRow).Contains("  networkinspector  Loaded  ");
        await Assert.That(liveRow).Contains("Setting 4");
        await Assert.That(liveRow).Contains("Source 1");

        // 2. ni settings describe --limits includes all four live.* keys.
        CliResult limitsResult = await sandbox.RunAsync("settings", "describe", "--limits");
        await Assert.That(limitsResult.Exit).IsEqualTo(0);
        await Assert.That(limitsResult.Out).Contains("live.kernelBufferSize");
        await Assert.That(limitsResult.Out).Contains("live.maxFilterLength");
        await Assert.That(limitsResult.Out).Contains("live.maxInterfaces");
        await Assert.That(limitsResult.Out).Contains("live.snapLength");

        // 3. live: without interface fails with exit 1 naming 'ni interfaces list'.
        string missingIfOut = sandbox.Combine("missing-if.pcapng");
        CliResult missingIf = await sandbox.RunAsync(
            ["convert", "live:", "-o", missingIfOut],
            io => io with { BuiltInPlugins = syntheticPlugins });
        await Assert.That(missingIf.Exit).IsEqualTo(1);
        await Assert.That(missingIf.Error).Contains("ni interfaces list");
        await Assert.That(File.Exists(missingIfOut)).IsFalse();

        // 4. Live with a file path fails with exit 1 (Live reads no files).
        string withPathOut = sandbox.Combine("with-path.pcapng");
        CliResult withPath = await sandbox.RunAsync(
            ["convert", "live:path=a.pcapng,interface=eth0", "-o", withPathOut],
            io => io with { BuiltInPlugins = syntheticPlugins });
        await Assert.That(withPath.Exit).IsEqualTo(1);

        // 5. Unavailable capture runtime maps to exit 2.
        string unavailOut = sandbox.Combine("unavail.pcapng");
        CliResult unavail = await sandbox.RunAsync(
            ["convert", "live:interface=eth0,count=3", "-o", unavailOut],
            io => io with { BuiltInPlugins = unavailablePlugins });
        await Assert.That(unavail.Exit).IsEqualTo(2);
        await Assert.That(unavail.Error).Contains("Npcap");

        // 6. Bounded ni convert writes a valid 3-frame PCAPNG file and exits 0.
        string pcapngOut = sandbox.Combine("live-capture.pcapng");
        CliResult convert = await sandbox.RunAsync(
            ["convert", "live:interface=eth0,count=3,promiscuous=false", "-o", pcapngOut],
            io => io with { BuiltInPlugins = syntheticPlugins });
        await Assert.That(convert.Exit).IsEqualTo(0);
        await Assert.That(File.Exists(pcapngOut)).IsTrue();

        using (PcapngSource verifySource = PcapngSource.Open(pcapngOut))
        {
            FrameInterfaceRegistry reg = new();
            verifySource.Start(reg.RegisterSource(verifySource), reg);
            int frames = 0;
            while (verifySource.NextFrame() is not null)
            {
                frames++;
            }

            await Assert.That(frames).IsEqualTo(3);
        }

        // 7. Bounded ni export writes a valid 3-packet JSON file and exits 0.
        string jsonOut = sandbox.Combine("live-packets.json");
        CliResult export = await sandbox.RunAsync(
            ["export", "live:interface=eth0,count=3,duration=5s", "-o", jsonOut, "-f", "json"],
            io => io with { BuiltInPlugins = syntheticPlugins });
        await Assert.That(export.Exit).IsEqualTo(0);
        await Assert.That(File.Exists(jsonOut)).IsTrue();

        string jsonContent = await File.ReadAllTextAsync(jsonOut);
        using JsonDocument exported = JsonDocument.Parse(jsonContent);
        await Assert.That(exported.RootElement.GetArrayLength()).IsEqualTo(3);
    }

    // Sync: docs/guides/live-capture.md § Steps 1–3
    [Test, Property("Card", "TEST-LIVE-DOCS")]
    public async Task GuideCliWorkflowsExecuteCleanly()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> syntheticPlugins = _PluginsWith(typeof(FakeSyntheticLivePlugin));

        static bool GuideProbe(
            LiveSourceOptions _,
            [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? list,
            [NotNullWhen(false)] out LiveCaptureError? err)
        {
            list = [new LiveInterfaceInfo("eth0", "eth0", "eth0", "Virtual NIC", null, ["192.0.2.10"], false, true)];
            err = null;
            return true;
        }

        // Step 1: ni interfaces list --json
        CliResult listJson = await sandbox.RunAsync(["interfaces", "list", "--json"], io => io with { InterfaceProbe = GuideProbe });
        await Assert.That(listJson.Exit).IsEqualTo(0);
        using (JsonDocument doc = JsonDocument.Parse(listJson.Out))
        {
            await Assert.That(doc.RootElement.GetProperty("available").GetBoolean()).IsTrue();
            await Assert.That(doc.RootElement.GetProperty("interfaces")[0].GetProperty("selector").GetString()).IsEqualTo("eth0");
        }

        // Step 2: ni convert live:interface=eth0,count=3 -o capture.pcapng
        string capturePath = sandbox.Combine("guide-capture.pcapng");
        CliResult convert = await sandbox.RunAsync(
            ["convert", "live:interface=eth0,count=3", "-o", capturePath],
            io => io with { BuiltInPlugins = syntheticPlugins });
        await Assert.That(convert.Exit).IsEqualTo(0);
        await Assert.That(File.Exists(capturePath)).IsTrue();

        // Step 3: ni export "live:interface=eth0,filter=udp and port 53,count=3" -o dns.json -f json
        string jsonPath = sandbox.Combine("guide-dns.json");
        CliResult export = await sandbox.RunAsync(
            ["export", "live:interface=eth0,filter=udp and port 53,count=3", "-o", jsonPath, "-f", "json"],
            io => io with { BuiltInPlugins = syntheticPlugins });
        await Assert.That(export.Exit).IsEqualTo(0);
        await Assert.That(File.Exists(jsonPath)).IsTrue();
    }

    /// <summary>
    /// Verifies that <c>ni convert</c> and <c>ni export</c> with two explicit <c>live:</c> sources deliver frames from
    /// an active
    /// adapter promptly without stalling behind a silent adapter that blocks until stopped.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-LIVE-MULTI-CLI")]
    public async Task MultipleExplicitLiveSourcesDoNotStallBehindSilentInterfaceInConvertAndExport()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> multiLivePlugins = _PluginsWith(typeof(FakeMultiAdapterLivePlugin));

        // 1. Bounded by -n 5: eth0 blocks silently until cancelled, wlan0 yields 5 UDP frames -> finishes promptly
        // with 5 records!
        string pcapngPath = sandbox.Combine("multi-live.pcapng");
        CliResult convertBounded = await sandbox.RunAsync(
            ["convert", "live:interface=eth0", "live:interface=wlan0", "-n", "5", "-o", pcapngPath],
            io => io with { BuiltInPlugins = multiLivePlugins }).WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(convertBounded.Exit).IsEqualTo(0).Because(convertBounded.Error);

        using (PcapngSource verify = PcapngSource.Open(pcapngPath))
        {
            FrameInterfaceRegistry reg = new();
            verify.Start(reg.RegisterSource(verify), reg);
            int count = 0;
            while (verify.NextFrame() is not null)
            {
                count++;
            }

            await Assert.That(count).IsEqualTo(5);
        }

        // 2. Unbounded ni export stopped after 5th packet via 1st stop signal -> writes 5 single-line packets to
        // stdout and exits 0!
        using MemoryStream stdout = new();
        CliStop? stopRef = null;
        CliResult exportStopped = await sandbox.RunAsync(
            ["export", "live:interface=eth0", "live:interface=wlan0", "--progress", "5"],
            io => io with
            {
                BuiltInPlugins = multiLivePlugins,
                OutStream = stdout,
                Error = new MultiLiveProgressStopWriter(io.Error, "Progress: 5 packets exported", () => stopRef?.Signal()),
                OnStopCreated = stop => stopRef = stop,
            }).WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(exportStopped.Exit).IsEqualTo(0).Because(exportStopped.Error);
        string[] lines = Encoding.UTF8.GetString(stdout.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(5);
    }

    // Sync: NetworkInspector.CLI/README.md § Quick Start & docs/guides/live-capture.md § Steps 2–4
    [Test, Property("Card", "TEST-CLI-LIVE-DOCS")]
    public async Task LiveStdoutAnyAndGracefulStopDocumentationSamplesAndHelpAlign()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> syntheticPlugins = _PluginsWith(typeof(FakeSyntheticLivePlugin));

        // 1. Live single-line packet view on stdout (omitted -o and explicit -f text:level=line):
        // ni export live:interface=any,count=3
        using (MemoryStream viewOut = new())
        {
            CliResult viewRes = await sandbox.RunAsync(
                ["export", "live:interface=any,count=3"],
                io => io with { BuiltInPlugins = syntheticPlugins, OutStream = viewOut });
            await Assert.That(viewRes.Exit).IsEqualTo(0).Because(viewRes.Error);
            string[] lines = Encoding.UTF8.GetString(viewOut.ToArray()).Split('\n', StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
        }

        using (MemoryStream explicitLineOut = new())
        {
            CliResult lineRes = await sandbox.RunAsync(
                ["export", "live:interface=any,count=3", "-f", "text:level=line"],
                io => io with { BuiltInPlugins = syntheticPlugins, OutStream = explicitLineOut });
            await Assert.That(lineRes.Exit).IsEqualTo(0).Because(lineRes.Error);
            string[] lines = Encoding.UTF8.GetString(explicitLineOut.ToArray()).Split('\n', StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
        }

        // 2. NDJSON on stdout:
        // ni export live:interface=any,count=3 -o - -f "json:style=lines,fields=ip.src;udp.dstport"
        using (MemoryStream ndjsonOut = new())
        {
            CliResult ndjsonRes = await sandbox.RunAsync(
                ["export", "live:interface=any,count=3", "-o", "-", "-f", "json:style=lines,fields=ip.src;udp.dstport"],
                io => io with { BuiltInPlugins = syntheticPlugins, OutStream = ndjsonOut });
            await Assert.That(ndjsonRes.Exit).IsEqualTo(0).Because(ndjsonRes.Error);
            string[] lines = Encoding.UTF8.GetString(ndjsonOut.ToArray()).Split('\n', StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
            using JsonDocument first = JsonDocument.Parse(lines[0]);
            await Assert.That(first.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
        }

        // 3. Live PCAPNG stream on stdout: ni convert live:interface=any,count=3 -o -
        using (MemoryStream pcapngOut = new())
        {
            CliResult convRes = await sandbox.RunAsync(
                ["convert", "live:interface=any,count=3", "-o", "-"],
                io => io with { BuiltInPlugins = syntheticPlugins, OutStream = pcapngOut });
            await Assert.That(convRes.Exit).IsEqualTo(0).Because(convRes.Error);
            await Assert.That(pcapngOut.Length).IsGreaterThan(0L);
        }

        // 4. Graceful 1st Ctrl+C stop preserves captured live output:
        // ni convert live:interface=any -o stopped-doc.pcapng
        string stoppedPath = sandbox.Combine("stopped-doc.pcapng");
        CliStop? docStop = null;
        CliResult stoppedConvert = await sandbox.RunAsync(
            ["convert", "live:interface=wlan0", "-o", stoppedPath, "--progress", "3"],
            io => io with
            {
                BuiltInPlugins = _PluginsWith(typeof(FakeMultiAdapterLivePlugin)),
                Error = new MultiLiveProgressStopWriter(io.Error, "Progress: 3 frames written", () => docStop?.Signal()),
                OnStopCreated = stop => docStop = stop,
            });
        await Assert.That(stoppedConvert.Exit).IsEqualTo(0).Because(stoppedConvert.Error);
        await Assert.That(File.Exists(stoppedPath)).IsTrue();

        // 5. --help on convert and export documents -o -, omitted -o on export, text:level=line, json:style=lines,
        // and live:interface=any
        // with zero stale claims that stdout is unsupported or that 1st Ctrl+C deletes open outputs.
        CliResult convertHelp = await sandbox.RunAsync("convert", "--help");
        CliResult exportHelp = await sandbox.RunAsync("export", "--help");
        await Assert.That(convertHelp.Exit).IsEqualTo(0);
        await Assert.That(exportHelp.Exit).IsEqualTo(0);
        await Assert.That(convertHelp.Error).Contains("-o -");
        await Assert.That(convertHelp.Error).Contains("live:interface=any");
        await Assert.That(exportHelp.Error).Contains("-o -");
        await Assert.That(exportHelp.Error).Contains("text:level=line");
        await Assert.That(exportHelp.Error).Contains("json:style=lines");
        await Assert.That(exportHelp.Error).Contains("live:interface=any");
        await Assert.That(convertHelp.Error.Contains("not supported", StringComparison.OrdinalIgnoreCase)).IsFalse();
        await Assert.That(exportHelp.Error.Contains("not supported", StringComparison.OrdinalIgnoreCase)).IsFalse();
    }

    /// <summary>
    /// Verifies that <c>live:interface=any</c> zero-open failures map <see cref="LiveCaptureErrorCode.InvalidFilter"/>
    /// to CLI
    /// exit code <c>1</c> and <see cref="LiveCaptureErrorCode.PermissionDenied"/> to CLI exit code <c>2</c>.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-LIVE-ANY-FAIL")]
    public async Task LiveAnyZeroOpenPrecedenceMapsInvalidFilterToOneAndPermissionDeniedToTwoInCli()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> errorPlugins = _PluginsWith(typeof(FakeAnyErrorLivePlugin));

        CliResult badFilter = await sandbox.RunAsync(
            ["convert", "live:interface=any,filter=bad syntax", "-o", "-"],
            io => io with { BuiltInPlugins = errorPlugins });
        await Assert.That(badFilter.Exit).IsEqualTo(1);
        await Assert.That(badFilter.Error).Contains("Invalid capture filter");

        CliResult permDenied = await sandbox.RunAsync(
            ["convert", "live:interface=any", "-o", "-"],
            io => io with { BuiltInPlugins = errorPlugins });
        await Assert.That(permDenied.Exit).IsEqualTo(2);
        await Assert.That(permDenied.Error).Contains("Permission denied");
    }

    /// <summary>
    /// Exercises <see cref="CliMultiLiveSourcePump"/> and <see cref="CliLiveReadySignal"/> parameter guards, 16-slot
    /// ring
    /// backpressure/wrap-around across 25 frames, <see cref="IErrorTolerantFrameSource"/> member forwarding, direct
    /// <see cref="CliMultiLiveSourcePump.NextFrame"/> reading, transient error propagation, and idempotent double
    /// disposal.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test]
    public async Task CliMultiLiveSourcePumpCoversGuardsBackpressureRingWrapErrorPropagationAndDoubleDispose()
    {
        CliLiveReadySignal signal = new();
        await Assert.That(() => new CliMultiLiveSourcePump(null!, signal)).Throws<ArgumentNullException>();
        using RandomFrameSource dummy = new(count: 1, seed: 1, mode: RandomFrameMode.UdpIPv4);
        await Assert.That(() => new CliMultiLiveSourcePump(dummy, null!)).Throws<ArgumentNullException>();

        // 1. 25 frames (> 16 ring capacity) exercises _SpaceAvailable backpressure and circular _Ring wrap-around
        // without frame loss.
        FrameInterfaceRegistry reg = new();
        TolerantBurstSource burst = new(count: 25);
        CliLiveReadySignal burstSignal = new();
        CliMultiLiveSourcePump pump = new(burst, burstSignal);
        pump.Start(reg.RegisterSource(pump), reg);
        int skippedEvents = 0;
        EventHandler<FrameReadErrorEventArgs> handler = (_, _) => skippedEvents++;
        pump.FrameSkipped += handler;
        await Assert.That(pump.UiName).IsEqualTo("burst-live");
        await Assert.That(pump.Description).IsEqualTo("burst");
        await Assert.That(pump.EstimatedFrameCount).IsEqualTo(25);
        await Assert.That(pump.IsRunning).IsTrue();
        await Assert.That(pump.ErrorTolerance).IsEqualTo(ErrorToleranceMode.Strict);
        pump.ErrorTolerance = ErrorToleranceMode.Tolerant;
        await Assert.That(pump.ErrorTolerance).IsEqualTo(ErrorToleranceMode.Tolerant);

        pump.StartPump();
        burst.RaiseSkip();
        await Assert.That(skippedEvents).IsEqualTo(1);
        await Assert.That(pump.SkippedFrameCount).IsEqualTo(1);
        await Assert.That(pump.ErrorCount).IsEqualTo(1);
        await Assert.That(pump.HasErrors).IsTrue();
        pump.FrameSkipped -= handler;

        int readCount = 0;
        while (pump.NextFrame(CancellationToken.None) is not null)
        {
            readCount++;
        }

        await Assert.That(readCount).IsEqualTo(25);
        await Assert.That(pump.ReadFrameCount).IsEqualTo(25);
        pump.Dispose();
        pump.Dispose();

        // 2. Source throwing IOException on pump thread propagates through TryDequeue and fails strict CLI run with
        // exit 3.
        FrameInterfaceRegistry errReg = new();
        ThrowingPumpSource throwing = new();
        CliLiveReadySignal errSignal = new();
        using CliMultiLiveSourcePump errPump = new(throwing, errSignal);
        errPump.Start(errReg.RegisterSource(errPump), errReg);
        errPump.StartPump();
        await Assert.That(() => errPump.NextFrame(CancellationToken.None)).Throws<IOException>();
    }

    /// <summary>
    /// The live-loss warning: nothing for zero losses and for runs without live sources, the drop line for kernel or
    /// driver
    /// drops, the cut line for snapshot-length cuts, and both lines when both happened.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test]
    public async Task LiveLossWarningNamesDropsAndCutsOnlyWhenTheyHappened()
    {
        using StringWriter none = new();
        CliCommandSupport.WriteLiveLosses(none, kernel: 0, driver: 0, cut: 0);
        using RandomFrameSource notLive = new(count: 1, seed: 1, mode: RandomFrameMode.UdpIPv4);
        CliCommandSupport.WriteLiveLosses(none, [notLive]);

        using StringWriter driverOnly = new();
        CliCommandSupport.WriteLiveLosses(driverOnly, kernel: 0, driver: 3, cut: 0);

        using StringWriter both = new();
        CliCommandSupport.WriteLiveLosses(both, kernel: 5, driver: 0, cut: 2);

        await Assert.That(none.ToString()).IsEqualTo(string.Empty);
        await Assert.That(driverOnly.ToString().TrimEnd()).IsEqualTo(
            "Warning: live capture dropped 0 packets in the kernel buffer and 3 in the driver; "
            + "raise live.kernelBufferSize or add a capture filter.");
        string[] lines = both.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(lines.Length).IsEqualTo(2);
        await Assert.That(lines[0]).StartsWith("Warning: live capture dropped 5 packets in the kernel buffer and 0 in the driver");
        await Assert.That(lines[1]).IsEqualTo(
            "Warning: live capture cut 2 packets at live.snapLength; raise live.snapLength to keep them whole.");
    }

    /// <summary>
    /// Proves the pump hand-off under contention: a fast producer keeps the 16-slot ring full while a slow consumer
    /// yields
    /// between dequeues, so late <c>_SpaceAvailable</c> signals race with the reader's re-arm. Every frame arrives
    /// exactly
    /// once, in order, and no <c>default(Frame)</c> leaks out of an overfilled ring.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test]
    [Category("Slow")]
    public async Task CliMultiLiveSourcePumpDeliversEveryFrameInOrderWhileTheRingStaysFull()
    {
        const int FrameCount = 20_000;
        FrameInterfaceRegistry registry = new();
        TolerantBurstSource burst = new(count: FrameCount);
        CliLiveReadySignal signal = new();
        using CliMultiLiveSourcePump pump = new(burst, signal);
        pump.Start(registry.RegisterSource(pump), registry);
        pump.StartPump();

        int expectedId = 0;
        int invalidFrames = 0;
        int outOfOrder = 0;
        bool exhausted = false;
        while (!exhausted)
        {
            if (!pump.TryDequeue(CancellationToken.None, out Frame? frame, out exhausted))
            {
                pump.WaitAnyReady(CancellationToken.None);
                continue;
            }

            if (exhausted)
            {
                break;
            }

            Frame value = frame!.Value; // Invariant: a consumed non-EOF item carries a frame.
            if (!value.Id.IsValid)
            {
                invalidFrames++;
            }
            else if (value.Id.Value != expectedId)
            {
                outOfOrder++;
            }

            expectedId++;

            // A slow consumer: the producer refills the freed slot before the next dequeue, so the ring stays full.
            Thread.Yield();
        }

        await Assert.That(invalidFrames).IsEqualTo(0);
        await Assert.That(outOfOrder).IsEqualTo(0);
        await Assert.That(expectedId).IsEqualTo(FrameCount);
    }

    /// <summary>Plugin returning <c>InvalidFilter</c> when a filter is set and <c>PermissionDenied</c>
    /// otherwise.</summary>
    [PluginEntry("NetworkInspector.LiveSource", "Live source", "Zero-open error mapping live plugin.")]
    public sealed class FakeAnyErrorLivePlugin : IPlugin
    {
        /// <inheritdoc/>
        public void Configure(IPluginBuilder builder)
        {
            builder.AddSource(LiveSourceRegistration.Create(static (_, opts) =>
                !string.IsNullOrEmpty(opts.CaptureFilter)
                    ? (null, new LiveCaptureError(LiveCaptureErrorCode.InvalidFilter, "Invalid capture filter 'bad syntax'."))
                    : (null, new LiveCaptureError(LiveCaptureErrorCode.PermissionDenied, "Permission denied opening any interface."))));
            builder.AddSettings(Core.Settings.SettingScope.Profile, static settings =>
            {
                foreach (LimitDefinition definition in LiveLimits.All)
                {
                    settings.RegisterLimit(definition);
                }
            });
        }
    }

    private sealed class TolerantBurstSource(int count) : IFrameSource, IErrorTolerantFrameSource
    {
        private readonly RandomFrameSource _Inner = new(count: count, seed: 7, mode: RandomFrameMode.UdpIPv4);
        private int _Skipped;
        private int _Read;

        public string UiName => "burst-live";

        public string? Description => "burst";

        public int? EstimatedFrameCount => count;

        public bool IsRunning => true;

        public ErrorToleranceMode ErrorTolerance { get; set; } = ErrorToleranceMode.Strict;

        public int ReadFrameCount => Volatile.Read(ref _Read);

        public int SkippedFrameCount => Volatile.Read(ref _Skipped);

        public int ErrorCount => Volatile.Read(ref _Skipped);

        public bool HasErrors => ErrorCount > 0;

        public event EventHandler<FrameReadErrorEventArgs>? FrameSkipped;

        public void RaiseSkip()
        {
            _ = Interlocked.Increment(ref _Skipped);
            FrameSkipped?.Invoke(this, new FrameReadErrorEventArgs { Kind = FrameReadErrorKind.CorruptedBlock, Message =
                "test skip" });
        }

        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry interfaceRegistry) =>
            _Inner.Start(sourceId, interfaceRegistry);

        public Frame? NextFrame(CancellationToken cancellationToken = default)
        {
            Frame? next = _Inner.NextFrame(cancellationToken);
            if (next is not null)
            {
                _ = Interlocked.Increment(ref _Read);
            }

            return next;
        }

        public void Dispose() => _Inner.Dispose();
    }

    private sealed class ThrowingPumpSource : IFrameSource
    {
        public string UiName => "throwing-live";

        public string? Description => null;

        public int? EstimatedFrameCount => null;

        public bool IsRunning => true;

        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry interfaceRegistry)
        {
        }

        public Frame? NextFrame(CancellationToken cancellationToken = default) =>
            throw new IOException("adapter read fault");

        public void Dispose()
        {
        }
    }

    /// <summary>Plugin opening a silent blocking source for <c>eth0</c> and a 5-frame UDP source for
    /// <c>wlan0</c>.</summary>
    [PluginEntry("NetworkInspector.LiveSource", "Live source", "Multi-adapter in-memory live plugin.")]
    public sealed class FakeMultiAdapterLivePlugin : IPlugin
    {
        /// <inheritdoc/>
        public void Configure(IPluginBuilder builder)
        {
            builder.AddSource(LiveSourceRegistration.Create(static (selector, _) =>
            {
                if (string.Equals(selector, "eth0", StringComparison.OrdinalIgnoreCase))
                {
                    return (new SilentBlockingLiveSource("eth0"), null);
                }

                IFrameSource active = new ActiveThenIdleLiveSource("wlan0", 5);
                return (active, null);
            }));
            builder.AddSettings(Core.Settings.SettingScope.Profile, static settings =>
            {
                foreach (LimitDefinition definition in LiveLimits.All)
                {
                    settings.RegisterLimit(definition);
                }
            });
        }
    }

    /// <summary>Simulates a live capture adapter with zero arriving packets that blocks cooperatively until
    /// cancelled.</summary>
    private sealed class SilentBlockingLiveSource(string name) : IFrameSource
    {
        private volatile bool _Running;

        /// <inheritdoc/>
        public string UiName => name;

        /// <inheritdoc/>
        public string? Description => null;

        /// <inheritdoc/>
        public bool IsRunning => _Running;

        /// <inheritdoc/>
        public int? EstimatedFrameCount => null;

        /// <inheritdoc/>
        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry interfaceRegistry)
        {
            _Running = true;
            _ = interfaceRegistry.Register(sourceId, name, null, LinkType.Ethernet, null);
        }

        /// <inheritdoc/>
        public Frame? NextFrame(CancellationToken cancellationToken = default)
        {
            _ = cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        /// <inheritdoc/>
        public void Dispose() => _Running = false;
    }

    /// <summary>Simulates a live capture adapter yielding <paramref name="count"/> UDP frames then waiting
    /// cooperatively until cancelled.</summary>
    private sealed class ActiveThenIdleLiveSource(string name, int count) : IFrameSource
    {
        private readonly RandomFrameSource _Inner = new(
            new RandomSourceOptions
            {
                FrameCount = count,
                Seed = 55,
                Mode = RandomFrameMode.UdpIPv4,
                MinFrameSize = 64,
                MaxFrameSize = 96,
            },
            name);

        private int _Read;
        private volatile bool _Running;

        /// <inheritdoc/>
        public string UiName => name;

        /// <inheritdoc/>
        public string? Description => null;

        /// <inheritdoc/>
        public bool IsRunning => _Running;

        /// <inheritdoc/>
        public int? EstimatedFrameCount => null;

        /// <inheritdoc/>
        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry interfaceRegistry)
        {
            _Running = true;
            _Inner.Start(sourceId, interfaceRegistry);
        }

        /// <inheritdoc/>
        public Frame? NextFrame(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_Read < count)
            {
                _Read++;
                return _Inner.NextFrame(cancellationToken);
            }

            _ = cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(30));
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _Running = false;
            _Inner.Dispose();
        }
    }

    /// <summary>Fires <paramref name="onMatch"/> once <paramref name="needle"/> appears in a written line.</summary>
    private sealed class MultiLiveProgressStopWriter(TextWriter inner, string needle, Action onMatch) : TextWriter
    {
        private int _Fired;

        /// <inheritdoc/>
        public override Encoding Encoding => Encoding.UTF8;

        /// <inheritdoc/>
        public override void WriteLine(string? value)
        {
            inner.WriteLine(value);
            if (value is not null && value.Contains(needle, StringComparison.Ordinal) && Interlocked.Exchange(
                ref _Fired, 1) == 0)
            {
                onMatch();
            }
        }
    }

    #endregion
}
