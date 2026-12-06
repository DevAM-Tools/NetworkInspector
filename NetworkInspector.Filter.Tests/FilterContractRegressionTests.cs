
// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Tests;

/// <summary>Cross-path regression checks for filter evaluation and editor diagnostics.</summary>
internal sealed class FilterContractRegressionTests
{
    [Test]
    public async Task ChangingPortPreservesObserverParity()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        const string expression = "udp.srcport == 53 && flank(ip.ttl, changed, within: 1s)";
        Filter tree = Filter.Compile(expression, stack).Value;
        FilterObserver observer = Filter.Compile(expression, stack, FilterObserverOptions.Default).Value;
        ParseObserver[] observers = [observer.ParseDemand.Observer];
        ParseOptions options = new(FieldTreeMode.Skip, observers: observers);
        for (int id = 0; id < 2; id++)
        {
            byte[] data = FilterTestHelper.BuildUdpFrame((ushort)(id == 0 ? 99 : 53), 80, (byte)(64 - id));
            Frame frame = Frame.Create(id, Timestamp.FromNanos(id), data, LinkType.Ethernet, FrameInterfaceId.Invalid,
                stack.FrameInterfaceRegistry).Value;
            await Assert.That(Packet.TryParse(id, stack, frame, in options, out _, out ParseFailure _)).IsTrue();
            await Assert.That(observer.TryReadMatch(out bool observed, out _)).IsTrue();
            bool expected = FilterTestHelper.MatchOrThrow(tree, FilterTestHelper.Parse(stack, data, id, id));
            await Assert.That(observed).IsEqualTo(expected);
        }
    }

    [Test]
    public async Task SecondLazyAnchorIsFound()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        LazyValueProtocol protocol = new();
        ProtocolId protocolId = builder.RegisterProtocol(protocol);
        protocol.RegisterFields(builder, protocolId);
        protocol.ValueId = protocol.ContainerId;
        using Stack stack = builder.Build();
        Frame frame = Frame.Create(0, Timestamp.FromNanos(0), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new(FieldTreeMode.Build, firstProtocol: protocolId);
        await Assert.That(Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _)).IsTrue();
        Filter filter = Filter.Compile("$lazy[1] { true }", stack).Value;
        bool before = FilterTestHelper.MatchOrThrow(filter, packet!);
        packet!.MaterializeAll();
        filter.ResetState();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();
        await Assert.That(before).IsTrue();
    }

    [Test]
    public async Task ScopedEdgeRequiresTwoPackets()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter tree = Filter.Compile("$vlan { flank(vlan.id, changed, within: 1s) }", stack).Value;
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildDoubleVlanUdpFrame());
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, packet)).IsFalse();
    }

    [Test]
    public async Task ForeignPacketCannotReuseVerdict()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        using Stack other = FilterTestHelper.BuildEthernetOnlyStack();
        Filter tree = Filter.Compile("udp", stack).Value;
        byte[] data = FilterTestHelper.BuildUdpFrame(53, 80);
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, FilterTestHelper.Parse(stack, data))).IsTrue();
        bool evaluated = tree.TryIsMatch(FilterTestHelper.Parse(other, data), out bool matched, out _);
        await Assert.That(evaluated && matched).IsFalse();
    }

    [Test]
    public async Task SixByteSliceComparesByBytes()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter tree = Filter.Compile("eth.dst[0:6] == 00:11:22:33:44:55", stack).Value;
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 80));
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, packet)).IsTrue();
    }

    [Test]
    [Arguments("0x4_0", true)]
    [Arguments("0b1_0", true)]
    [Arguments("0o7_0", true)]
    [Arguments("0x_40", false)]
    [Arguments("0b1__0", false)]
    [Arguments("0o70_", false)]
    public async Task RadixSeparatorsOnlyOccurBetweenDigits(string literal, bool valid)
    {
        await Assert.That(Filter.TryParse("ip.ttl == " + literal)).IsEqualTo(valid);
    }

    [Test]
    public async Task PendingAndRolledBackIndexEntriesRemainCandidates()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        PacketIndex index = new(stack);
        Filter filter = Filter.Compile("udp", stack).Value;
        index.BeginPacket(0);
        await Assert.That(index.HasCompleteEntry(0)).IsFalse();
        index.RollbackCurrentPacket();
        index.EndPacket();
        await Assert.That(index.HasCompleteEntry(0)).IsFalse();
        await Assert.That(filter.TryIsPresenceCandidate(index, 0, out bool candidate)).IsFalse();
        await Assert.That(candidate).IsTrue();
        index.BeginPacket(1);
        index.EndPacket();
        await Assert.That(index.HasCompleteEntry(1)).IsTrue();
        await Assert.That(filter.TryIsPresenceCandidate(index, 1, out candidate)).IsTrue();
        await Assert.That(candidate).IsFalse();
    }

    [Test]
    [Arguments("eth.dst[0:6] in {00:11:22:33:44:55}")]
    [Arguments("eth.dst[0:6] in 00:11:22:33:44:54..00:11:22:33:44:56")]
    [Arguments("eth.dst == 00:11:22:33:44:55")]
    public async Task ColonLiteralsMatchBothEvaluationPaths(string expression)
    {
        using Stack stack = FilterTestHelper.BuildStack();
        byte[] data = FilterTestHelper.BuildUdpFrame(53, 80);
        Filter tree = Filter.Compile(expression, stack).Value;
        FilterObserver observer = Filter.Compile(expression, stack, FilterObserverOptions.Default).Value;
        Frame frame = Frame.Create(0, Timestamp.FromNanos(0), data, LinkType.Ethernet, FrameInterfaceId.Invalid, stack
            .FrameInterfaceRegistry).Value;
        ParseObserver[] observers = [observer.ParseDemand.Observer];
        ParseOptions options = new(FieldTreeMode.Build, observers: observers);
        await Assert.That(Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, packet!)).IsTrue();
        await Assert.That(observer.TryReadMatch(out bool matched, out _)).IsTrue();
        await Assert.That(matched).IsTrue();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task IndexedReadmeExamplePrunesTcpBeforeTestingUdpValues(bool udp)
    {
        using Stack stack = FilterTestHelper.BuildStack();
        PacketIndex index = new(stack);
        byte[] bytes = udp ? FilterTestHelper.BuildUdpFrame(100, 53) : FilterTestHelper.BuildTcpFrame(100, 53);
        Packet packet = FilterTestHelper.ParseIndexed(stack, index, bytes, 0);
        Filter filter = Filter.Compile("udp.dstport == 53 && ip.ttl > 32", stack).Value;
        await Assert.That(filter.TryIsPresenceCandidate(index, 0, out bool candidate)).IsTrue();
        await Assert.That(candidate).IsEqualTo(udp);
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet, index)).IsEqualTo(udp);
    }

    [Test]
    public async Task RadixTrailingSeparatorIsRejected()
    {
        await Assert.That(Filter.TryParse("ip.ttl == 0x40_")).IsFalse();
    }

    [Test]
    public async Task BackwardTimeDoesNotFireAcrossTheSignedBoundary()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter tree = Filter.Compile("flank(ip.ttl, changed, within: 1ns)", stack).Value;
        Packet first = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(99, 80, 64), 0, long.MaxValue);
        Packet second = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(99, 80, 63), 1, long.MinValue);
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, first)).IsFalse();
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, second)).IsFalse();
    }

    [Test]
    public async Task DefaultResultProvidesAnError()
    {
        FilterResult<int> result = default;
        await Assert.That(result.TryGetError(out FilterError? error)).IsTrue();
        await Assert.That(error).IsNotNull();
    }

    [Test]
    public async Task IncompletePacketHasNoVerdict()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterObserver observer = Filter.Compile("!tcp", stack, FilterObserverOptions.Default).Value;
        observer.BeginPacket(0, Timestamp.FromNanos(0));
        observer.EndPacket(0, complete: false);
        await Assert.That(observer.TryReadMatch(out _, out _)).IsFalse();
    }

    [Test]
    public async Task BrokenAnchorHighlightsItsName()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        const string expression = "$  udpp { true }";
        FilterError error = Filter.Compile(expression, stack).Error;
        await Assert.That(expression.Substring(error.Position, error.Length)).IsEqualTo("udpp");
    }

    [Test]
    public async Task EightTwoDigitGroupsCompareAsIpv6Hextets()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        byte[] bytes = Convert.FromHexString(
            "00112233445566778899AABB86DD" + "6000000000081140" +
            "00010002000300040005000600070008" + "00000000000000000000000000000001" + "0035005000080000");
        const string expression = "ipv6.src == 01:02:03:04:05:06:07:08";
        Filter tree = Filter.Compile(expression, stack).Value;
        FilterObserver observer = Filter.Compile(expression, stack, FilterObserverOptions.Default).Value;
        Frame frame = Frame.Create(0, Timestamp.FromSecs(0), bytes, LinkType.Ethernet, FrameInterfaceId.Invalid, stack
            .FrameInterfaceRegistry).Value;
        ParseObserver[] observers = [observer.ParseDemand.Observer];
        ParseOptions options = new(FieldTreeMode.Build, observers: observers);
        await Assert.That(Packet.TryParse(0, stack, frame, in options, out Packet? packet, out _)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(tree, packet!)).IsTrue();
        await Assert.That(observer.TryReadMatch(out bool matched, out _)).IsTrue();
        await Assert.That(matched).IsTrue();
    }

    [Test]
    public async Task MissingIndexEntryDoesNotRejectUdp()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = Filter.Compile("udp", stack).Value;
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 80));
        PacketIndex empty = new(stack);
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet, empty)).IsTrue();
    }

    [Test]
    public async Task RootHasSameVerdictInBothPaths()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = Filter.Compile("root", stack).Value;
        FilterObserver observer = Filter.Compile("root", stack, FilterObserverOptions.Default).Value;
        byte[] bytes = FilterTestHelper.BuildUdpFrame(53, 80);
        Frame frame = Frame.Create(0, Timestamp.FromNanos(0), bytes, LinkType.Ethernet, FrameInterfaceId.Invalid, stack
            .FrameInterfaceRegistry).Value;
        ParseObserver[] observers = [observer.ParseDemand.Observer];
        ParseOptions options = new(FieldTreeMode.Skip, observers: observers);
        await Assert.That(Packet.TryParse(0, stack, frame, in options, out _, out ParseFailure _)).IsTrue();
        await Assert.That(filter.TryIsMatch(FilterTestHelper.Parse(stack, bytes), out bool tree, out _)).IsTrue();
        await Assert.That(observer.IsMatch).IsEqualTo(tree);
    }

    [Test]
    public async Task CompletedEvaluationReleasesPacket()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = Filter.Compile("$udp { true }", stack).Value;
        WeakReference packet = _EvaluateOnce(stack, filter);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        await Assert.That(packet.IsAlive).IsFalse();
        GC.KeepAlive(filter);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference _EvaluateOnce(Stack stack, Filter filter)
    {
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 80));
        _ = FilterTestHelper.MatchOrThrow(filter, packet);
        return new WeakReference(packet);
    }

    [Test]
    public async Task EndOfInputSpanIsInsideExpression()
    {
        const string expression = "udp.port ==";
        await Assert.That(Filter.TryParse(expression, null, out FilterError? error)).IsFalse();
        await Assert.That(error!.Position + error.Length <= expression.Length).IsTrue();
    }

    [Test]
    public async Task RecognizedNameSurvivesLexerFailure()
    {
        List<string> names = [];
        FilterCompileOptions options = new() { OnFieldNameSpan = (expr, start, length, _) => names.Add(expr.Slice(start,
            length).ToString()) };
        await Assert.That(Filter.TryParse("udp.port == 53 && @", options)).IsFalse();
        await Assert.That(names.Contains("udp.port")).IsTrue();
    }
}
