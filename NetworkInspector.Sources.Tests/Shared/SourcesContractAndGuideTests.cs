// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Shared;

/// <summary>
/// Standalone assembly hygiene, uniform source API contract, structured error contract, shared bus-frame helpers,
/// and <c>docs/agents/sources.md</c> worked-example verification tests.
/// </summary>
internal sealed class SourcesContractAndGuideTests
{
    #region Standalone assembly contract

    [Test]
    [Property("Card", "TEST-SOURCES-STANDALONE")]
    public async Task SourcesAssemblyHasOnlyCoreDependencyAndZeroTestHooks()
    {
        System.Reflection.Assembly assembly = typeof(PcapngSource).Assembly;
        System.Reflection.AssemblyName[] refs = assembly.GetReferencedAssemblies();

        // Only NetworkInspector.Core (+ its foundation packages) and .NET runtime assemblies are allowed.
        foreach (System.Reflection.AssemblyName reference in refs)
        {
            string name = reference.Name ?? string.Empty;
            if (name.StartsWith("NetworkInspector.", StringComparison.Ordinal))
            {
                bool allowed = name is "NetworkInspector.Core"
                    or "NetworkInspector.Limits"
                    or "NetworkInspector.Settings"
                    or "NetworkInspector.Values";
                await Assert.That(allowed)
                    .IsTrue()
                    .Because(Invariant($"Unexpected project dependency in NetworkInspector.Sources: {name}"));
            }
        }

        // Zero reverse dependency on NetworkInspector.Sources.Live.
        await Assert.That(refs.Any(static r => r.Name == "NetworkInspector.Sources.Live")).IsFalse();

        // Only the library's own test assembly may receive InternalsVisibleTo (no cross-production InternalsVisibleTo).
        foreach (object attribute in assembly.GetCustomAttributes(typeof(InternalsVisibleToAttribute), inherit: false))
        {
            InternalsVisibleToAttribute ivt = (InternalsVisibleToAttribute)attribute;
            await Assert.That(ivt.AssemblyName)
                .IsEqualTo("NetworkInspector.Sources.Tests")
                .Because(Invariant($"Unexpected InternalsVisibleTo target: {ivt.AssemblyName}"));
        }

        // Zero test-only mutator methods (*ForTests*) on production types.
        foreach (Type type in assembly.GetTypes())
        {
            System.Reflection.MethodInfo[] methods = type.GetMethods(
                System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Static);
            foreach (System.Reflection.MethodInfo method in methods)
            {
                await Assert.That(method.Name.Contains("ForTests", StringComparison.OrdinalIgnoreCase))
                    .IsFalse()
                    .Because(Invariant($"Production type {type.FullName} exposes test-only method {method.Name}."));
            }
        }
    }

    #endregion

    #region Uniform API contract

    [Test]
    [Property("Card", "TEST-SOURCES-UNIFORM-API")]
    public async Task AllShippedSourcesSatisfyUniformLifecycleAndDenseFrameIdContract()
    {
        byte[] pcapBytes = _BuildSimplePcapng(3);
        byte[] blfBytes = _BuildSimpleBlf(3);
        string ascText = _BuildSimpleAsc(3);
        byte[] ascBytes = Encoding.UTF8.GetBytes(ascText);

        Func<IFrameSource>[] factories =
        [
            () => PcapngSource.FromData(pcapBytes, "uniform.pcapng"),
            () => PcapngStreamSource.FromStream(new MemoryStream(pcapBytes), "uniform.pcapng"),
            () => BlfSource.FromData(blfBytes, "uniform.blf"),
            () => BlfStreamSource.FromStream(new MemoryStream(blfBytes), "uniform.blf"),
            () => AscSource.FromText(ascText, "uniform.asc"),
            () => AscStreamSource.FromStream(new MemoryStream(ascBytes), "uniform.asc"),
            () => new CachedFrameSource(
                PcapngStreamSource.FromStream(new MemoryStream(pcapBytes), "cached-inner.pcapng")),
            () => new RandomFrameSource(3, seed: 42),
        ];

        foreach (Func<IFrameSource> create in factories)
        {
            using IFrameSource source = create();

            // Calling NextFrame before Start throws InvalidOperationException.
            await Assert.That(() => source.NextFrame()).Throws<InvalidOperationException>();

            FrameInterfaceRegistry registry = new();
            FrameSourceId sourceId = registry.RegisterSource(source);
            source.Start(sourceId, registry);

            // Duplicate Start throws InvalidOperationException.
            await Assert.That(() => source.Start(sourceId, registry)).Throws<InvalidOperationException>();

            // Pre-cancelled token throws OperationCanceledException.
            using CancellationTokenSource cts = new();
            cts.Cancel();
            await Assert.That(() => source.NextFrame(cts.Token)).Throws<OperationCanceledException>();

            // Dense 0, 1, 2 FrameId sequence.
            for (int expectedId = 0; expectedId < 3; expectedId++)
            {
                Frame? frame = source.NextFrame();
                await Assert.That(frame).IsNotNull();
                await Assert.That(frame!.Value.Id.Value).IsEqualTo(expectedId);
            }

            await Assert.That(source.NextFrame()).IsNull();

            // Dispose is idempotent and blocks subsequent NextFrame.
            source.Dispose();
            source.Dispose();
            await Assert.That(() => source.NextFrame()).Throws<ObjectDisposedException>();
        }
    }

    #endregion

    #region Structured errors contract

    [Test]
    [Property("Card", "TEST-SOURCES-ERRORS")]
    public async Task FailurePathsSurfaceTypedErrorsAndSanitizedMessages()
    {
        // Invalid header throws format-specific exception.
        await Assert.That(() => PcapngSource.FromData([0x01, 0x02, 0x03, 0x04], "bad.pcapng"))
            .Throws<PcapException>();
        await Assert.That(() => BlfSource.FromData([0x01, 0x02, 0x03, 0x04], "bad.blf"))
            .Throws<BlfException>();

        // Unsupported BLF compression throws BlfException.
        await Assert.That(() => BlfContainer.Decompress([1, 2, 3, 4], compressionMethod: 99, uncompressedSize: 4))
            .Throws<BlfException>();

        // Hostile control + bidi characters in description are sanitized cleanly without throwing.
        string hostile = "eth0\u001B[31m\u202E\u2028\u2029\0" + new string('x', 40);
        string? cleaned = InterfaceTextSanitizer.SanitizeDescription(hostile);
        await Assert.That(cleaned).IsNotNull();
        await Assert.That(cleaned!).DoesNotContain("\u001B");
        await Assert.That(cleaned!).DoesNotContain("\u202E");
        await Assert.That(cleaned!).DoesNotContain("\u2028");
        await Assert.That(cleaned!).DoesNotContain("\u2029");
        await Assert.That(cleaned!).DoesNotContain("\0");
        await Assert.That(InterfaceTextSanitizer.IsSafeUiName("bad\u202Ename")).IsFalse();
    }

    #endregion

    #region Shared bus frame helpers

    [Test]
    [Property("Card", "TEST-SOURCES-BUS-FRAMES")]
    public async Task LinProtectedIdAndFlexRayLinkTypeFrameMatchCanonicalVectorsAndBounds()
    {
        // Canonical LIN protected ID vectors and upper-bit masking.
        await Assert.That(LinProtectedId.Compute(0x00)).IsEqualTo((byte)0x80);
        await Assert.That(LinProtectedId.Compute(0x01)).IsEqualTo((byte)0xC1);
        await Assert.That(LinProtectedId.Compute(0x05)).IsEqualTo((byte)0x85);
        await Assert.That(LinProtectedId.Compute(0x10)).IsEqualTo((byte)0x50);
        await Assert.That(LinProtectedId.Compute(0x3C)).IsEqualTo((byte)0x3C);
        await Assert.That(LinProtectedId.Compute(0x3D)).IsEqualTo((byte)0x7D);
        await Assert.That(LinProtectedId.Compute(0xFF)).IsEqualTo((byte)0xBF);

        // FlexRay round-trip across 0-byte, odd-length (zero-padded to even), and 254-byte payloads.
        byte[] oddPayload = [0xAA, 0xBB, 0xCC];
        byte[] oddFrame = FlexRayLinkTypeFrame.BuildFrame(
            channelB: true, frameId: 42, cycle: 7, headerCrc: 0x3AB, oddPayload,
            ppi: true, nfi: true, sfi: false, stfi: true);
        bool oddParsed = FlexRayLinkTypeFrame.TryParseDataFrame(
            oddFrame, out FlexRayLinkTypeFrame.Fields oddFields, out ReadOnlySpan<byte> oddOutSpan);
        byte[] oddOut = oddOutSpan.ToArray();
        await Assert.That(oddParsed).IsTrue();
        await Assert.That(oddFields.ChannelB).IsTrue();
        await Assert.That(oddFields.FrameId).IsEqualTo((ushort)42);
        await Assert.That(oddFields.Cycle).IsEqualTo((byte)7);
        await Assert.That(oddFields.HeaderCrc).IsEqualTo((ushort)0x3AB);
        await Assert.That(oddFields.Ppi).IsTrue();
        await Assert.That(oddFields.Nfi).IsTrue();
        await Assert.That(oddFields.Sfi).IsFalse();
        await Assert.That(oddFields.Stfi).IsTrue();
        await Assert.That(oddOut.SequenceEqual(new byte[] { 0xAA, 0xBB, 0xCC, 0x00 })).IsTrue();

        byte[] emptyFrame = FlexRayLinkTypeFrame.BuildFrame(false, 1, 0, 0, ReadOnlySpan<byte>.Empty);
        bool emptyParsed = FlexRayLinkTypeFrame.TryParseDataFrame(
            emptyFrame, out _, out ReadOnlySpan<byte> emptyOutSpan);
        int emptyOutLength = emptyOutSpan.Length;
        await Assert.That(emptyParsed).IsTrue();
        await Assert.That(emptyOutLength).IsEqualTo(0);

        byte[] maxPayload = new byte[254];
        maxPayload[0] = 0x11;
        maxPayload[253] = 0xEE;
        byte[] maxFrame = FlexRayLinkTypeFrame.BuildFrame(false, 2047, 63, 0x7FF, maxPayload);
        bool maxParsed = FlexRayLinkTypeFrame.TryParseDataFrame(maxFrame, out _, out ReadOnlySpan<byte> maxOutSpan);
        int maxOutLength = maxOutSpan.Length;
        await Assert.That(maxParsed).IsTrue();
        await Assert.That(maxOutLength).IsEqualTo(254);

        // Invalid slices fail TryParseDataFrame.
        await Assert.That(FlexRayLinkTypeFrame.TryParseDataFrame(new byte[6], out _, out _)).IsFalse();
        byte[] wrongType = (byte[])emptyFrame.Clone();
        wrongType[0] = 0x02;
        await Assert.That(FlexRayLinkTypeFrame.TryParseDataFrame(wrongType, out _, out _)).IsFalse();

        // Dispatch key round-trip & bounds validation.
        ulong key = FlexRayLinkTypeFrame.EncodeDispatchKey(frameId: 0x555, channelB: true, cycle: 19);
        FlexRayLinkTypeFrame.DecodeDispatchKey(key, out ushort fid, out bool chB, out byte cyc);
        await Assert.That(chB).IsTrue();
        await Assert.That(fid).IsEqualTo((ushort)0x555);
        await Assert.That(cyc).IsEqualTo((byte)19);

        await Assert.That(() => FlexRayLinkTypeFrame.BuildFrame(false, 0x800, 0, 0, []))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FlexRayLinkTypeFrame.BuildFrame(false, 1, 64, 0, []))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => FlexRayLinkTypeFrame.BuildFrame(false, 1, 0, 0, new byte[255]))
            .Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region Agent guide worked examples

    /// <summary>
    /// Executes all three worked C# API calls documented in <c>docs/agents/sources.md</c>.
    /// Sync: <c>docs/agents/sources.md</c>.
    /// </summary>
    [Test]
    [Property("Card", "TEST-SOURCES-AGENT-GUIDE")]
    public async Task AgentGuideWorkedExamplesExecuteCleanly()
    {
        // Example 1: PCAPNG random-access read (Open / FromData -> Start -> NextFrame -> FrameById / FramesById).
        byte[] pcapBytes = _BuildSimplePcapng(4);
        using TempCaptureFile pcapFile = new(pcapBytes, ".pcapng");
        using (PcapngSource pcap = PcapngSource.Open(
            pcapFile.Path, new PcapngSourceOptions { ScanMode = ScanMode.Lazy }))
        {
            FrameInterfaceRegistry registry = new();
            FrameSourceId sourceId = registry.RegisterSource(pcap);
            pcap.Start(sourceId, registry);
            int count = 0;
            while (pcap.NextFrame() is not null)
            {
                count++;
            }

            await Assert.That(count).IsEqualTo(4);
            await Assert.That(pcap.FrameById(2)).IsNotNull();
            Frame?[] batch = new Frame?[2];
            await Assert.That(pcap.FramesById(1, batch)).IsEqualTo(2);
        }

        // Example 2: BLF and ASC stream read with ErrorToleranceMode.Tolerant and FrameSkipped.
        byte[] blfBytes = _BuildSimpleBlf(2);
        using (BlfStreamSource blfStream = BlfStreamSource.FromStream(
            new MemoryStream(blfBytes),
            "capture.blf",
            options: new BlfSourceOptions { ErrorTolerance = ErrorToleranceMode.Tolerant }))
        {
            List<FrameReadErrorEventArgs> blfErrors = [];
            blfStream.FrameSkipped += (_, e) => blfErrors.Add(e);
            SourceTestFixture.InitializeAndStartSource(blfStream);
            int blfCount = 0;
            while (blfStream.NextFrame() is not null)
            {
                blfCount++;
            }

            await Assert.That(blfCount).IsEqualTo(2);
            await Assert.That(blfErrors).IsEmpty();
        }

        byte[] ascBytes = Encoding.UTF8.GetBytes(_BuildSimpleAsc(2));
        using (AscStreamSource ascStream = AscStreamSource.FromStream(
            new MemoryStream(ascBytes),
            "capture.asc",
            options: new AscSourceOptions { UiName = "capture.asc" }))
        {
            SourceTestFixture.InitializeAndStartSource(ascStream);
            int ascCount = 0;
            while (ascStream.NextFrame() is not null)
            {
                ascCount++;
            }

            await Assert.That(ascCount).IsEqualTo(2);
        }

        // Example 3: Disk-spilling CachedFrameSource wrap with TryFrameById and CorruptedBlockCount.
        string spillDir = TestRunTemp.CreateFolder("agent-guide-spill").FullName;
        using CachedFrameSource cached = new(
            PcapngStreamSource.FromStream(new MemoryStream(pcapBytes), "spill.pcapng"),
            new CachedFrameSourceOptions
            {
                EnableDiskSpill = true,
                SpillDirectory = spillDir,
                MemoryBudget = LimitValue.Of(1L << 20),
            });
        SourceTestFixture.InitializeAndStartSource(cached);
        while (cached.NextFrame() is not null)
        {
        }

        bool found = cached.TryFrameById(0, out Frame? cachedFrame, out bool corrupted);
        await Assert.That(found).IsTrue();
        await Assert.That(cachedFrame).IsNotNull();
        await Assert.That(corrupted).IsFalse();
        await Assert.That(cached.CorruptedBlockCount).IsEqualTo(0L);
    }

    #endregion

    #region Helpers

    private static byte[] _BuildSimplePcapng(int count)
    {
        byte[] eth = TestFrames.BuildEthernetFrame(
            [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],
            [0x00, 0x11, 0x22, 0x33, 0x44, 0x55],
            0x0800,
            [0xDE, 0xAD]);
        using PcapngCaptureBuilder writer = new();
        writer.AddInterface(LinkType.Ethernet, nanosecondResolution: true);
        for (int i = 0; i < count; i++)
        {
            writer.WriteFrame(0, (i + 1) * 1_000_000L, eth);
        }

        return writer.Build();
    }

    private static byte[] _BuildSimpleBlf(int count)
    {
        byte[] can = TestFrames.BuildSocketCanClassic(0x123, [1, 2, 3, 4]);
        BlfCaptureBuilder builder = new();
        for (int i = 0; i < count; i++)
        {
            _ = builder.AddCanFrame(1, can, (i + 1) * 1_000_000L);
        }

        return builder.Build();
    }

    private static string _BuildSimpleAsc(int count)
    {
        AscCaptureBuilder builder = new AscCaptureBuilder().Header(relative: false);
        for (int i = 0; i < count; i++)
        {
            _ = builder.Can(Invariant($"{(i + 1) * 0.001:F6}"), 1, 0x123, [1, 2, 3, 4]);
        }

        return builder.Build();
    }

    #endregion
}
