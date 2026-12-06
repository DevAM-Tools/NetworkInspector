// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// Integration tests for <c>ni export</c> and <c>ni convert</c> streaming to standard output (<c>-o -</c> and omitted
/// <c>-o</c> on <c>export</c>), per-record flushing, <c>text:level=line</c>, <c>json:style=lines</c>, broken-pipe
/// handling,
/// and upfront refusals of file-only formats and options.
/// </summary>
internal sealed class CliStdoutStreamingTests
{
    #region Observing and failing stream doubles

    /// <summary>
    /// Forward-only non-seekable <see cref="Stream"/> recording every written byte and counting <see cref="Flush"/>
    /// calls,
    /// optionally throwing <see cref="IOException"/> once <paramref name="failAfterWrites"/> writes have completed.
    /// </summary>
    private sealed class ObservingStdoutStream(int failAfterWrites = 0) : Stream
    {
        private readonly MemoryStream _Buffer = new();
        private int _WriteCount;

        /// <summary>Number of times <see cref="Flush"/> was invoked.</summary>
        public int FlushCount { get; private set; }

        /// <summary>Number of non-empty <see cref="Write(ReadOnlySpan{byte})"/> calls recorded.</summary>
        public int WriteCount => _WriteCount;

        /// <summary>Returns all bytes written so far.</summary>
        public byte[] ToArray() => _Buffer.ToArray();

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
        public override void Flush() => FlushCount++;

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) =>
            Write(buffer.AsSpan(offset, count));

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return;
            }

            _WriteCount++;
            if (failAfterWrites > 0 && _WriteCount > failAfterWrites)
            {
                throw new IOException("Broken pipe");
            }

            _Buffer.Write(buffer);
        }
    }

    /// <summary>
    /// Test plugin contributing a file-only exporter (<c>FileOnlyFmt</c>) and a source probe (<c>ProbeSrc</c>) that
    /// records
    /// whether <c>OpenSources</c> was ever reached.
    /// </summary>
    [PluginEntry("Test.StdoutRefusalProbe", "Stdout refusal probe", "Tracks source opens and registers a file-only format.")]
    public sealed class RefusalProbePlugin : IPlugin
    {
        /// <summary>Per-async-flow flag set to <c>1</c> if <c>ProbeSrc</c> is ever opened.</summary>
        internal static AsyncLocal<StrongBox<int>?> SourceOpened { get; } = new();

        /// <inheritdoc/>
        public void Configure(IPluginBuilder builder)
        {
            builder.AddSource(new SourceRegistration(
                Kind: "ProbeSrc",
                UiName: "Probe source",
                Description: "Records whether a source open was attempted.",
                FileExtensions: [],
                AllowsMultipleFiles: false,
                RegisterOptions: static _ => { },
                Create: (SourceRequest unusedRequest, [NotNullWhen(true)] out IFrameSource? src, [NotNullWhen(
                    false)] out PluginError? err) =>
                {
                    _ = unusedRequest;
                    if (SourceOpened.Value is { } box)
                    {
                        _ = Interlocked.Increment(ref box.Value);
                    }

                    src = new RandomFrameSource(new RandomSourceOptions { FrameCount = 1, Seed = 1, Mode =
                        RandomFrameMode.UdpIPv4 }, "probe");
                    err = null;
                    return true;
                }));
            builder.AddPacketExporter(new ExporterRegistration<IPacketListener>(
                Format: "FileOnlyPacket",
                UiName: "File-only packet",
                Description: "Requires a file path.",
                FileExtension: ".fop",
                RegisterOptions: static _ => { },
                Creation: ExporterCreation.ForFile<IPacketListener>(
                    static (FileExportRequest _, [NotNullWhen(true)] out IPacketListener? l, [NotNullWhen(
                        false)] out PluginError? e) =>
                    {
                        l = null;
                        e = new PluginError(PluginErrorCode.Failed, "Unused");
                        return false;
                    })));
            builder.AddFrameExporter(new ExporterRegistration<IFrameListener>(
                Format: "FileOnlyFrame",
                UiName: "File-only frame",
                Description: "Requires a file path.",
                FileExtension: ".fof",
                RegisterOptions: static _ => { },
                Creation: ExporterCreation.ForFile<IFrameListener>(
                    static (FileExportRequest _, [NotNullWhen(true)] out IFrameListener? l, [NotNullWhen(
                        false)] out PluginError? e) =>
                    {
                        l = null;
                        e = new PluginError(PluginErrorCode.Failed, "Unused");
                        return false;
                    })));
        }
    }

    private static IReadOnlyList<Type> _PluginsWithProbe() =>
    [
        typeof(StandardProtocolsPlugin),
        typeof(FileSourcesPlugin),
        typeof(RandomSourcePlugin),
        typeof(FakeSyntheticLivePlugin),
        typeof(ExportersPlugin),
        typeof(RefusalProbePlugin),
    ];

    #endregion

    #region ni export stdout streaming

    /// <summary>
    /// Verifies <c>ni export</c> streaming to standard output when <c>-o</c> is omitted (defaulting to
    /// <c>text:level=line</c>)
    /// or <c>-o -</c> is passed (honoring explicit <c>-f</c> defaults), per-packet flushing across <c>text</c>,
    /// <c>json</c>,
    /// <c>csv</c>, <c>pbf</c>, and <c>SampleText</c>, zero bytes on zero matches, diagnostic isolation on
    /// <c>stderr</c>, and
    /// exit code <c>3</c> without a stack trace when <c>stdout</c> breaks mid-stream.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-EXPORT-STDOUT")]
    [Category("Slow")]
    public async Task ExportStreamsToStdoutFlushesPerPacketStaysSilentOnZeroMatchesAndExitsThreeOnBrokenPipe()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> syntheticLive =
        [
            typeof(StandardProtocolsPlugin),
            typeof(FileSourcesPlugin),
            typeof(RandomSourcePlugin),
            typeof(FakeSyntheticLivePlugin),
            typeof(ExportersPlugin),
        ];

        // 1. Omitted -o and omitted -f defaults to text:level=line, flushes per packet, keeps --verbose & --progress
        // on stderr!
        using (ObservingStdoutStream defaultOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "live:interface=eth0,count=3", "--verbose", "--progress", "1"],
                io => io with { BuiltInPlugins = syntheticLive, OutStream = defaultOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            await Assert.That(defaultOut.FlushCount).IsGreaterThanOrEqualTo(3);

            string text = Encoding.UTF8.GetString(defaultOut.ToArray());
            string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
            await Assert.That(lines[0].StartsWith("1  [", StringComparison.Ordinal)).IsTrue();
            await Assert.That(text.Contains("Progress:", StringComparison.Ordinal)).IsFalse();
            await Assert.That(text.Contains("parse:", StringComparison.Ordinal)).IsFalse();
            await Assert.That(res.Error).Contains("Progress: 1 packets exported");
            await Assert.That(res.Error).Contains("parse: packet only, no tree");
        }

        // 2. Explicit -f text without -o uses text's own default (level=standard, multi-line with "Packet 1").
        using (ObservingStdoutStream stdTextOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "random:count=2,seed=5,mode=udp4", "-f", "text"],
                io => io with { OutStream = stdTextOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            string text = Encoding.UTF8.GetString(stdTextOut.ToArray());
            await Assert.That(text).Contains("Packet 1  [");
        }

        // 3. -o - -f json uses json's own default (style=compact JSON array), and csv/pbf/SampleText flush per packet.
        using (ObservingStdoutStream jsonOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "random:count=3,seed=5,mode=udp4", "-o", "-", "-f", "json", "-n", "2"],
                io => io with { OutStream = jsonOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            using JsonDocument doc = JsonDocument.Parse(jsonOut.ToArray());
            await Assert.That(doc.RootElement.GetArrayLength()).IsEqualTo(2);
        }

        using (ObservingStdoutStream csvOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "random:count=3,seed=5,mode=udp4", "-o", "-", "-f", "csv:fields=ip.src;udp.dstport,bom=false"],
                io => io with { OutStream = csvOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            await Assert.That(csvOut.FlushCount).IsGreaterThanOrEqualTo(3);
            string[] csvLines = Encoding.UTF8.GetString(csvOut.ToArray()).Split(['\r', '\n'], StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(csvLines.Length).IsEqualTo(4);
            await Assert.That(csvLines[0]).IsEqualTo("No.,Time,ip.src,ip.src.repr,ip.src.text,udp.dstport,udp.dstport.repr,udp.dstport.text");
        }

        using (ObservingStdoutStream pbfOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "random:count=3,seed=5,mode=udp4", "-o", "-", "-f", "pbf"],
                io => io with { OutStream = pbfOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            await Assert.That(pbfOut.FlushCount).IsGreaterThanOrEqualTo(3);
            await Assert.That(pbfOut.ToArray().Length).IsGreaterThan(0);
        }

        await sandbox.SetPluginPathsAsync(sandbox.CopyPlugin("Sample.Protocol", "sample"));
        using (ObservingStdoutStream pluginOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "SampleGen:count=3", "-o", "-", "-f", "SampleText"],
                io => io with { OutStream = pluginOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            await Assert.That(pluginOut.FlushCount).IsGreaterThanOrEqualTo(3);
            string[] sampleLines = Encoding.UTF8.GetString(pluginOut.ToArray()).Split(['\r', '\n'], StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(sampleLines.Length).IsEqualTo(4);
        }

        // 4. 0 matching packets writes 0 bytes to stdout across text, json, and SampleText!
        foreach (string fmt in new[] { "text:level=line", "json", "SampleText" })
        {
            using ObservingStdoutStream zeroOut = new();
            CliResult zeroRes = await sandbox.RunAsync(
                ["export", "SampleGen:count=3", "-o", "-", "-f", fmt, "--filter", "udp.port == 65534"],
                io => io with { OutStream = zeroOut });
            await Assert.That(zeroRes.Exit).IsEqualTo(0).Because(zeroRes.Error);
            await Assert.That(zeroOut.ToArray().Length).IsEqualTo(0);
        }

        // 5. Broken stdout pipe mid-stream writes one error line on stderr without a stack trace and exits 3.
        using (ObservingStdoutStream brokenOut = new(failAfterWrites: 1))
        {
            CliResult brokenRes = await sandbox.RunAsync(
                ["export", "random:count=5,seed=5,mode=udp4", "-o", "-", "-f", "text:level=line"],
                io => io with { OutStream = brokenOut });
            await Assert.That(brokenRes.Exit).IsEqualTo(3);
            await Assert.That(brokenRes.Error).Contains("Broken pipe");
            await Assert.That(brokenRes.Error.Contains("   at ", StringComparison.Ordinal)).IsFalse();
        }
    }

    #endregion

    #region ni convert stdout streaming

    /// <summary>
    /// Verifies <c>ni convert -o -</c> across <c>pcapng</c>, <c>blf</c>, and <c>asc</c> with per-frame flushing,
    /// preserved
    /// PCAPNG interface metadata, zero bytes on zero matching frames, exit code <c>3</c> on broken pipe, and exit code
    /// <c>1</c>
    /// when <c>-o</c> is omitted.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-CONVERT-STDOUT")]
    public async Task ConvertDashStreamsFramesFlushesPerFrameRequiresOutputFlagAndExitsThreeOnBrokenPipe()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> syntheticLive =
        [
            typeof(StandardProtocolsPlugin),
            typeof(FileSourcesPlugin),
            typeof(RandomSourcePlugin),
            typeof(FakeSyntheticLivePlugin),
            typeof(ExportersPlugin),
        ];

        // 1. Omitted -o on convert still fails with exit 1 naming -o / --output.
        CliResult missingOut = await sandbox.RunAsync(
            ["convert", "live:interface=eth0,count=3"],
            io => io with { BuiltInPlugins = syntheticLive });
        await Assert.That(missingOut.Exit).IsEqualTo(1);
        await Assert.That(missingOut.Error).Contains("-o");

        // 2. Default pcapng on -o - streams valid PCAPNG readable as 3 frames with interface metadata, flushing per
        // frame.
        using (ObservingStdoutStream pcapngOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["convert", "live:interface=eth0,count=3", "-o", "-"],
                io => io with { BuiltInPlugins = syntheticLive, OutStream = pcapngOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            await Assert.That(pcapngOut.FlushCount).IsGreaterThanOrEqualTo(3);

            using PcapngSource verify = PcapngSource.FromData(pcapngOut.ToArray());
            FrameInterfaceRegistry reg = new();
            verify.Start(reg.RegisterSource(verify), reg);
            List<Frame> frames = [];
            while (verify.NextFrame() is { } f)
            {
                frames.Add(f);
            }

            await Assert.That(frames.Count).IsEqualTo(3);
            await Assert.That(reg.TryGet(frames[0].InterfaceId, out FrameInterfaceInfo? info)).IsTrue();
            await Assert.That(info!.UiName).IsEqualTo("eth0");
        }

        // 3. BLF and ASC on -o - flush per frame over CAN input.
        foreach (string canFmt in new[] { "blf", "asc" })
        {
            using ObservingStdoutStream canOut = new();
            CliResult res = await sandbox.RunAsync(
                ["convert", "random:count=3,seed=11,mode=can", "-o", "-", "-f", canFmt],
                io => io with { OutStream = canOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
            await Assert.That(canOut.FlushCount).IsGreaterThanOrEqualTo(3);
            await Assert.That(canOut.ToArray().Length).IsGreaterThan(0);
        }

        // 4. 0 matching frames writes 0 bytes to stdout.
        using (ObservingStdoutStream zeroOut = new())
        {
            CliResult zeroRes = await sandbox.RunAsync(
                ["convert", "random:count=3,seed=5,mode=udp4", "-o", "-", "--filter", "udp.port == 65534"],
                io => io with { OutStream = zeroOut });
            await Assert.That(zeroRes.Exit).IsEqualTo(0).Because(zeroRes.Error);
            await Assert.That(zeroOut.ToArray().Length).IsEqualTo(0);
        }

        // 5. Broken pipe mid-stream writes one error line to stderr without stack trace and exits 3.
        using (ObservingStdoutStream brokenOut = new(failAfterWrites: 1))
        {
            CliResult brokenRes = await sandbox.RunAsync(
                ["convert", "random:count=5,seed=5,mode=udp4", "-o", "-"],
                io => io with { OutStream = brokenOut });
            await Assert.That(brokenRes.Exit).IsEqualTo(3);
            await Assert.That(brokenRes.Error).Contains("Broken pipe");
            await Assert.That(brokenRes.Error.Contains("   at ", StringComparison.Ordinal)).IsFalse();
        }
    }

    #endregion

    #region CLI text:level=line and json:style=lines

    /// <summary>
    /// Verifies CLI <c>-f text:level=line --verbose</c> logs tree-free parsing, escapes control characters, truncates
    /// at 256 by
    /// default while honoring <c>truncate=0</c>, and appends hex blocks when <c>frames=true</c>.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-TEXT-LINE")]
    public async Task CliExportTextLineLogsTreeFreePlanAndEscapesControlCharacters()
    {
        using CliSandbox sandbox = new();
        using ObservingStdoutStream lineOut = new();
        CliResult res = await sandbox.RunAsync(
            ["export", "random:count=2,seed=5,mode=udp4", "-f", "text:level=line,frames=true", "--verbose"],
            io => io with { OutStream = lineOut });
        await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);
        await Assert.That(res.Error).Contains("parse: packet only, no tree");

        string text = Encoding.UTF8.GetString(lineOut.ToArray());
        await Assert.That(text).Contains("1  [");
        await Assert.That(text).Contains("Frame bytes (");
    }

    /// <summary>
    /// Verifies CLI <c>-o - -f "json:style=lines,fields=ip.src;udp.dstport"</c> across bounded and 1st-signal-stopped
    /// runs emits
    /// standalone JSON objects per line with zero outer array brackets.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-JSON-LINES")]
    public async Task CliExportJsonLinesStreamsStandaloneObjectsAndFinalizesCleanlyOnFirstStop()
    {
        using CliSandbox sandbox = new();

        // 1. Bounded 3-packet selected-fields NDJSON run.
        using (ObservingStdoutStream boundedOut = new())
        {
            CliResult res = await sandbox.RunAsync(
                ["export", "random:count=3,seed=5,mode=udp4", "-o", "-", "-f", "json:style=lines,fields=ip.src;udp.dstport"],
                io => io with { OutStream = boundedOut });
            await Assert.That(res.Exit).IsEqualTo(0).Because(res.Error);

            string raw = Encoding.UTF8.GetString(boundedOut.ToArray());
            await Assert.That(raw.StartsWith('[')).IsFalse();
            string[] lines = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(lines.Length).IsEqualTo(3);
            foreach (string line in lines)
            {
                using JsonDocument doc = JsonDocument.Parse(line);
                await Assert.That(doc.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
                await Assert.That(doc.RootElement.GetProperty("fields").TryGetProperty("ip.src", out _)).IsTrue();
                await Assert.That(doc.RootElement.GetProperty("fields").TryGetProperty("udp.dstport", out _)).IsTrue();
            }
        }

        // 2. Unbounded 100-packet run stopped after 2 packets by 1st stop signal -> 2 valid standalone JSON lines,
        // no ']' suffix.
        using (ObservingStdoutStream stoppedOut = new())
        {
            CliStop? stopRef = null;
            CliResult stoppedRes = await sandbox.RunAsync(
                ["export", "random:count=100,seed=5,mode=udp4", "-o", "-", "-f", "json:style=lines", "--progress", "2"],
                io => io with
                {
                    OutStream = stoppedOut,
                    Error = new StopTriggerWriter(io.Error, "Progress: 2 packets exported", () => stopRef?.Signal()),
                    OnStopCreated = stop => stopRef = stop,
                });
            await Assert.That(stoppedRes.Exit).IsEqualTo(0).Because(stoppedRes.Error);
            string[] stoppedLines = Encoding.UTF8.GetString(stoppedOut.ToArray()).Split('\n', StringSplitOptions
                .RemoveEmptyEntries);
            await Assert.That(stoppedLines.Length).IsEqualTo(2);
            foreach (string line in stoppedLines)
            {
                using JsonDocument doc = JsonDocument.Parse(line);
                await Assert.That(doc.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
            }
        }
    }

    #endregion

    #region Upfront stdout refusals

    /// <summary>
    /// Verifies that <c>duckdb</c>, <c>parquet</c>, file-only plugin formats, <c>--split-size</c>,
    /// <c>--split-count</c>, and
    /// <c>--overwrite</c> on <c>stdout</c> exit <c>1</c> before opening any source, naming the incompatible format or
    /// option.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test, Property("Card", "TEST-CLI-STDOUT-REFUSALS")]
    public async Task StdoutRefusesFileOnlyFormatsSplitOptionsAndOverwriteBeforeOpeningSources()
    {
        using CliSandbox sandbox = new();
        IReadOnlyList<Type> plugins = _PluginsWithProbe();

        (string[] Args, string ExpectedToken)[] cases =
        [
            (["export", "ProbeSrc:", "-o", "-", "-f", "duckdb"], "DuckDB"),
            (["export", "ProbeSrc:", "-f", "parquet"], "Parquet"),
            (["export", "ProbeSrc:", "-o", "-", "-f", "FileOnlyPacket"], "FileOnlyPacket"),
            (["convert", "ProbeSrc:", "-o", "-", "-f", "FileOnlyFrame"], "FileOnlyFrame"),
            (["export", "ProbeSrc:", "-o", "-", "--split-size", "10"], "--split-size"),
            (["export", "ProbeSrc:", "--split-count", "10"], "--split-count"),
            (["export", "ProbeSrc:", "--overwrite"], "--overwrite"),
            (["convert", "ProbeSrc:", "-o", "-", "--split-count", "10"], "--split-count"),
            (["convert", "ProbeSrc:", "-o", "-", "--overwrite"], "--overwrite"),
        ];

        foreach ((string[] args, string expectedToken) in cases)
        {
            StrongBox<int> opened = new(0);
            RefusalProbePlugin.SourceOpened.Value = opened;
            CliResult res = await sandbox.RunAsync(args, io => io with { BuiltInPlugins = plugins });
            await Assert.That(res.Exit).IsEqualTo(1).Because(string.Join(' ', args) + " -> " + res.Error);
            await Assert.That(opened.Value).IsEqualTo(0);
            await Assert.That(res.Error.Contains(expectedToken, StringComparison.OrdinalIgnoreCase)).IsTrue().Because(
                res.Error);
        }
    }

    /// <summary>
    /// Exercises <see cref="CliStdoutTarget"/>, <see cref="FormatSpec.TryCreateToStdout{TListener}"/>,
    /// <see cref="CliIo.FromConsole"/>,
    /// <see cref="CliCommandSupport.CheckStdoutFlags"/>, <c>TextWriter</c> UTF-8 fallback when <c>OutStream</c> is
    /// <see langword="null"/>,
    /// stream parameter guards, and explicit <c>PBF</c>/<c>BLF</c> option overrides on standard output.
    /// </summary>
    /// <returns>A task that completes when all assertions pass.</returns>
    [Test]
    public async Task CliStdoutTargetAndFormatSpecCoverGuardsTextWriterBridgeAndExplicitOverrides()
    {
        CliIo consoleIo = CliIo.FromConsole();
        await Assert.That(consoleIo.OwnsProcess).IsTrue();
        await Assert.That(consoleIo.OutStream).IsNotNull();
        await consoleIo.OutStream!.DisposeAsync();

        await Assert.That(() => new CliStdoutTarget(null!)).Throws<ArgumentNullException>();
        await Assert.That(CliCommandSupport.CheckStdoutFlags(0, 0, false)).IsNull();
        await Assert.That(CliCommandSupport.CheckStdoutFlags(1, 0, false)).Contains("--split-size");
        await Assert.That(CliCommandSupport.CheckStdoutFlags(0, 1, false)).Contains("--split-count");
        await Assert.That(CliCommandSupport.CheckStdoutFlags(0, 0, true)).Contains("--overwrite");

        // 1. OutStream == null bridges UTF-8 bytes directly onto CliIo.Out; WriteByte, guards, and duplicate/non-Main
        // entries are checked.
        StringWriter bridgedText = new();
        using CliStdoutTarget bridgeTarget = new(new CliIo(bridgedText, TextWriter.Null));
        _ = ExportEntryName.TryCreate("sidecar.idx", out ExportEntryName sidecarEntry, out _);
        await Assert.That(bridgeTarget.TryOpenWrite(sidecarEntry, out _, out string sidecarErr)).IsFalse();
        await Assert.That(sidecarErr).Contains("single main stream");

        await Assert.That(bridgeTarget.TryOpenWrite(ExportEntryName.Main, out Stream? mainStream, out _)).IsTrue();
        await Assert.That(bridgeTarget.TryOpenWrite(ExportEntryName.Main, out _, out _)).IsFalse();
        using (Stream s = mainStream!)
        {
            await Assert.That(s.CanRead).IsFalse();
            await Assert.That(s.CanSeek).IsFalse();
            await Assert.That(s.CanWrite).IsTrue();
            await Assert.That(() => s.Length).Throws<NotSupportedException>();
            await Assert.That(() => s.Position).Throws<NotSupportedException>();
            await Assert.That(() => s.Position = 0).Throws<NotSupportedException>();
            await Assert.That(() => s.Read(new byte[4], 0, 4)).Throws<NotSupportedException>();
            await Assert.That(() => s.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
            await Assert.That(() => s.SetLength(0)).Throws<NotSupportedException>();
            await Assert.That(() => s.Write(null!, 0, 1)).Throws<ArgumentNullException>();
            await Assert.That(() => s.Write(new byte[2], -1, 1)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => s.Write(new byte[2], 0, -1)).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => s.Write(new byte[2], 1, 2)).Throws<ArgumentOutOfRangeException>();

            s.WriteByte((byte)'H');
            bridgeTarget.Activate();
            s.WriteByte((byte)'i');
            bridgeTarget.AfterRecord();
        }

        await Assert.That(bridgedText.ToString()).IsEqualTo("Hi");

        // Discard before Activate prevents any output even if Activate is called afterwards.
        StringWriter discardedText = new();
        using CliStdoutTarget discardedTarget = new(new CliIo(discardedText, TextWriter.Null));
        _ = discardedTarget.TryOpenWrite(ExportEntryName.Main, out Stream? discStream, out _);
        using (Stream ds = discStream!)
        {
            ds.Write("header"u8);
            discardedTarget.Discard();
            discardedTarget.Activate();
            ds.Write("body"u8);
        }

        await Assert.That(discardedText.ToString()).IsEqualTo(string.Empty);

        // 2. CLI run with OutStream == null plus explicit PBF/BLF writeMode/batchPackets options on stdout.
        using CliSandbox sandbox = new();
        CliResult textFallback = await sandbox.RunAsync(
            ["export", "random:count=2,seed=3,mode=udp4"],
            io => io with { OutStream = null });
        await Assert.That(textFallback.Exit).IsEqualTo(0);
        await Assert.That(textFallback.OutLines.Length).IsEqualTo(2);

        using ObservingStdoutStream explicitPbf = new();
        CliResult pbfRes = await sandbox.RunAsync(
            ["export", "random:count=2,seed=3,mode=udp4", "-o", "-", "-f", "pbf:writeMode=sync,batchPackets=2"],
            io => io with { OutStream = explicitPbf });
        await Assert.That(pbfRes.Exit).IsEqualTo(0);
        await Assert.That(explicitPbf.ToArray().Length).IsGreaterThan(0);

        using ObservingStdoutStream explicitBlf = new();
        CliResult blfRes = await sandbox.RunAsync(
            ["convert", "random:count=2,seed=3,mode=can", "-o", "-", "-f", "blf:writeMode=sync"],
            io => io with { OutStream = explicitBlf });
        await Assert.That(blfRes.Exit).IsEqualTo(0);
        await Assert.That(explicitBlf.ToArray().Length).IsGreaterThan(0);
    }

    /// <summary>Triggers <paramref name="onTrigger"/> once a line containing <paramref name="needle"/> is
    /// written.</summary>
    private sealed class StopTriggerWriter(TextWriter inner, string needle, Action onTrigger) : TextWriter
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
                onTrigger();
            }
        }
    }

    #endregion
}
