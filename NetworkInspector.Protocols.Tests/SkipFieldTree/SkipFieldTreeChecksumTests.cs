// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests;

/// <summary>
/// Skip-tree UDP/TCP checksum and stream fields match Build when IPv4 caches are populated;
/// sibling-walk fallbacks do not run when <see cref="MutField.HasFieldTree"/> is false.
/// </summary>
internal sealed class SkipFieldTreeChecksumTests
{
    #region Helpers

    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x66, 0x77, 0x88, 0x99, 0xAA, 0xBB]);

    private static Stack _BuildStandardStack()
    {
        using SettingsManager settingsManager = new();
        StackBuilder builder = new(settingsManager, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        return builder.Build();
    }

    private static Frame _Frame(Stack stack, byte[] data) =>
        Frame.Create(
            1,
            Timestamp.FromSecs(1),
            data,
            LinkType.Ethernet,
            FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;

    private static byte[] _UdpFrame()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xAC100164), new IPv4Address(0xAC100101));
        UdpLayer udp = new(12345, 53);
        byte[] payload = [0x01, 0x02, 0x03, 0x04];
        return FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().EmitFrame(payload);
    }

    private static byte[] _TcpFrame()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002));
        TcpLayer tcp = new(49152, 80, seqNum: 1000, ackNum: 0, flags: TcpFlags.Syn);
        return FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().EmitFrame([]);
    }

    private static byte[] _BareUdpDatagram()
    {
        byte[] udp = new byte[8];
        BinaryPrimitives.WriteUInt16BigEndian(udp.AsSpan(0, 2), 12345);
        BinaryPrimitives.WriteUInt16BigEndian(udp.AsSpan(2, 2), 53);
        BinaryPrimitives.WriteUInt16BigEndian(udp.AsSpan(4, 2), 8);
        return udp;
    }

    #endregion

    [Test]
    public async Task ParseFrame_Skip_UdpChecksumAndStream_MatchBuild()
    {
        using Stack stack = _BuildStandardStack();
        Frame frame = _Frame(stack, _UdpFrame());
        FieldId checksumId = stack.GetFieldId("udp.checksum")!.Value;
        FieldId streamId = stack.GetFieldId("udp.stream")!.Value;
        ValueCacheFieldConfig[] configs = [new(checksumId), new(streamId)];

        ValueCache build = new(stack, configs);
        _ = _ParseExpected(stack, frame, 0, FieldTreeMode.Build, build);

        ValueCache skip = new(stack, configs);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        await Assert.That(skip.GetSeries<ulong>(checksumId).Count).IsEqualTo(build.GetSeries<ulong>(checksumId).Count);
        await Assert.That(skip.GetSeries<ulong>(checksumId)[0].Value).IsEqualTo(build.GetSeries<ulong>(checksumId)[0]
            .Value);
        await Assert.That(skip.GetSeries<ulong>(streamId).Count).IsEqualTo(build.GetSeries<ulong>(streamId).Count);
        await Assert.That(skip.GetSeries<ulong>(streamId)[0].Value).IsEqualTo(build.GetSeries<ulong>(streamId)[0]
            .Value);
    }

    [Test]
    public async Task ParseFrame_Skip_TcpChecksum_MatchBuild()
    {
        using Stack stack = _BuildStandardStack();
        Frame frame = _Frame(stack, _TcpFrame());
        FieldId checksumId = stack.GetFieldId("tcp.checksum")!.Value;
        ValueCacheFieldConfig[] configs = [new(checksumId)];

        ValueCache build = new(stack, configs);
        _ = _ParseExpected(stack, frame, 0, FieldTreeMode.Build, build);

        ValueCache skip = new(stack, configs);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        await Assert.That(skip.GetSeries<ulong>(checksumId).Count).IsEqualTo(build.GetSeries<ulong>(checksumId).Count);
        await Assert.That(skip.GetSeries<ulong>(checksumId)[0].Value).IsEqualTo(build.GetSeries<ulong>(checksumId)[0]
            .Value);
    }

    [Test]
    public async Task ParseFrame_Skip_UdpWithoutIpCache_DoesNotThrow()
    {
        using Stack stack = _BuildStandardStack();
        ProtocolId udpId = stack.GetProtocolId("udp")!.Value;
        Frame frame = _Frame(stack, _BareUdpDatagram());

        Packet packet = _ParseExpected(stack, frame, 0, FieldTreeMode.Skip, firstProtocol: udpId);

        await Assert.That(packet.HasFieldTree).IsFalse();
        await Assert.That(packet.FieldCount(materialize: false)).IsEqualTo(1);
    }

    [Test]
    public async Task ParseFrame_Skip_UdpChecksumStatus_MatchBuildWhenVerifyOn()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(
            ("udp.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, _UdpFrame());
        FieldId statusId = stack.GetFieldId("udp.checksum.status")!.Value;
        ValueCacheFieldConfig[] configs = [new(statusId)];

        ValueCache build = new(stack, configs);
        _ = _ParseExpected(stack, frame, 0, FieldTreeMode.Build, build);

        ValueCache skip = new(stack, configs);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        await Assert.That(_StringRow(skip, statusId)).IsEqualTo(_StringRow(build, statusId));
        await Assert.That(_StringRow(skip, statusId)).IsNotEqualTo("[Unverified]");
    }

    [Test]
    public async Task ParseFrame_Skip_TcpChecksumStatus_MatchBuildWhenVerifyOn()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(
            ("tcp.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, _TcpFrame());
        FieldId checksumId = stack.GetFieldId("tcp.checksum")!.Value;
        FieldId statusId = stack.GetFieldId("tcp.checksum.status")!.Value;
        ValueCacheFieldConfig[] configs = [new(checksumId), new(statusId)];

        ValueCache build = new(stack, configs);
        _ = _ParseExpected(stack, frame, 0, FieldTreeMode.Build, build);

        ValueCache skip = new(stack, configs);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        // tcp.checksum.status is numeric (0 bad, 1 good, 2 unverified), so the cache holds an unsigned series.
        await Assert.That(_U64Row(skip, statusId)).IsEqualTo(_U64Row(build, statusId));
        await Assert.That(_U64Row(skip, statusId)).IsEqualTo(1UL);
    }

    [Test]
    public async Task ParseFrame_Skip_Icmpv6ChecksumStatus_MatchBuildWhenVerifyOn()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(
            ("icmpv6.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, _Icmpv6EchoFrame());
        FieldId typeId = stack.GetFieldId("icmpv6.type")!.Value;
        FieldId statusId = stack.GetFieldId("icmpv6.checksum.status")!.Value;
        ValueCacheFieldConfig[] configs = [new(typeId), new(statusId)];

        ValueCache build = new(stack, configs);
        _ = _ParseExpected(stack, frame, 0, FieldTreeMode.Build, build);

        ValueCache skip = new(stack, configs);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        await Assert.That(_StringRow(skip, statusId)).IsEqualTo(_StringRow(build, statusId));
        await Assert.That(_StringRow(skip, statusId)).IsNotEqualTo("[Bad]");
        await Assert.That(_StringRow(skip, statusId)).IsEqualTo("[Good]");
    }

    #region ICMP enclosing-header parity and facts

    /// <summary>
    /// Verifies that an ICMP echo request cut short by the capture length reports <c>[Unverified]</c> in a
    /// <see cref="FieldTreeMode.Skip"/> parse with an observer (and a value cache) just as in
    /// <see cref="FieldTreeMode.Build"/>.
    /// </summary>
    [Test]
    public async Task CutIcmpMessageIsUnverifiedInSkipAsInBuild()
    {
        byte[] cutFrame = _CutIcmpEchoFrame();
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("icmp.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, cutFrame);

        string build = _BuildStringField(stack, frame, 0, "icmp.checksum.status");
        string skipObserved = _ParseSkipWatchingString(stack, frame, 1, "icmp.checksum.status");
        FieldId statusId = stack.GetFieldId("icmp.checksum.status")!.Value; // Invariant: standard stack registers icmp.checksum.status.
        ValueCache skipCache = new(stack, [new(statusId)]);
        _ = _ParseExpected(stack, frame, 2, FieldTreeMode.Skip, skipCache);

        await Assert.That(skipObserved).IsEqualTo(build);
        await Assert.That(skipObserved).IsEqualTo("[Unverified]");
        await Assert.That(_StringRow(skipCache, statusId)).IsEqualTo("[Unverified]");
    }

    /// <summary>
    /// Verifies that complete ICMP messages keep <c>[Good]</c> and <c>[Bad]</c> statuses and record the
    /// <c>icmp.checksum.status</c> index group in <see cref="FieldTreeMode.Skip"/> as in
    /// <see cref="FieldTreeMode.Build"/>.
    /// </summary>
    /// <param name="corruptChecksum">Whether to flip a checksum byte so verification reports <c>[Bad]</c>.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CompleteIcmpMessageChecksumStatusAgreesInSkipAndBuild(bool corruptChecksum)
    {
        byte[] raw = _IcmpEchoFrame(new byte[16]);
        if (corruptChecksum)
        {
            raw[14 + 20 + 2] ^= 0xFF;
        }
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("icmp.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, raw);
        PacketIndex index = new(stack);
        ParseOptions indexedSkip = new(FieldTreeMode.Skip, index: index);

        string build = _BuildStringField(stack, frame, 0, "icmp.checksum.status");
        string skip = _ParseSkipWatchingString(stack, frame, 1, "icmp.checksum.status");
        bool parsedIndexed = Packet.TryParse(2, stack, frame, in indexedSkip, out _, out ParseFailure failure);

        string expected = corruptChecksum
            ? "[Bad]"
            : "[Good]";
        await Assert.That(parsedIndexed).IsTrue();
        await Assert.That(failure).IsEqualTo(ParseFailure.None);
        await Assert.That(skip).IsEqualTo(build);
        await Assert.That(skip).IsEqualTo(expected);
        IndexGroupId groupId = stack.GetIndexGroupId("icmp.checksum.status")!.Value; // Invariant: standard stack registers group.
        await Assert.That(index.GroupCardinality(groupId)).IsEqualTo(1L);
    }

    /// <summary>
    /// Verifies that bare ICMP messages without an enclosing IPv4 dispatch and exact-length vs one-byte-short IPv4
    /// payload
    /// boundaries classify truncation accurately in <see cref="FieldTreeMode.Skip"/>.
    /// </summary>
    [Test]
    public async Task BareIcmpAndExactLengthBoundaryClassifyCutAccuratelyInSkip()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("icmp.verify_checksum", SettingValue.Bool(true)));
        byte[] fullFrame = _IcmpEchoFrame([1, 2, 3, 4]);
        byte[] bareIcmp = fullFrame[(14 + 20)..];
        Frame bareFrame = _Frame(stack, bareIcmp);
        ProtocolId icmpId = stack.GetProtocolId("icmp")!.Value; // Invariant: standard stack registers icmp.
        byte[] oneByteShort = [.. fullFrame];
        BinaryPrimitives.WriteUInt16BigEndian(oneByteShort.AsSpan(14 + 2, 2), (ushort)(20 + 8 + 4 + 1));

        string bareStatus = _ParseSkipWatchingString(stack, bareFrame, 0, "icmp.checksum.status", icmpId);
        string exactStatus = _ParseSkipWatchingString(stack, _Frame(stack, fullFrame), 1, "icmp.checksum.status");
        string oneOverStatus = _ParseSkipWatchingString(stack, _Frame(stack, oneByteShort), 2, "icmp.checksum.status");

        await Assert.That(bareStatus).IsEqualTo("[Good]");
        await Assert.That(exactStatus).IsEqualTo("[Good]");
        await Assert.That(oneOverStatus).IsEqualTo("[Unverified]");
    }

    /// <summary>
    /// Verifies that <see cref="IPv4Protocol.TryGetCachedDeclaredPayload"/> returns <see langword="false"/> outside an
    /// active
    /// IPv4 parse and for a non-matching packet instance.
    /// </summary>
    [Test]
    public async Task TryGetCachedDeclaredPayloadReturnsFalseOutsideActiveIpv4Parse()
    {
        using Stack stack = _BuildStandardStack();
        Packet first = _ParseExpected(stack, _Frame(stack, _IcmpEchoFrame([1, 2, 3, 4])), 0);
        Packet other = _ParseExpected(stack, _Frame(stack, _UdpFrame()), 1);

        bool afterParse = IPv4Protocol.TryGetCachedDeclaredPayload(first, out int firstDeclared);
        bool wrongOwner = IPv4Protocol.TryGetCachedDeclaredPayload(other, out int otherDeclared);

        await Assert.That(afterParse).IsFalse();
        await Assert.That(firstDeclared).IsEqualTo(0);
        await Assert.That(wrongOwner).IsFalse();
        await Assert.That(otherDeclared).IsEqualTo(0);
    }

    /// <summary>
    /// Verifies that <see cref="EnclosingIpFacts"/> interns one immutable instance per <c>(cut, hopLimit)</c> pair,
    /// including
    /// under concurrent first-use races, and keeps <see cref="EnclosingIpFacts.Unknown"/> distinct.
    /// </summary>
    [Test]
    public async Task EnclosingIpFactsInternsDistinctSlotsThreadSafely()
    {
        EnclosingIpFacts unknown = EnclosingIpFacts.Unknown;
        EnclosingIpFacts[] results = new EnclosingIpFacts[16];

        await Parallel.ForAsync(0, results.Length, (index, _) =>
        {
            results[index] = EnclosingIpFacts.Get(cut: (index & 1) == 0, hopLimit: 127);
            return ValueTask.CompletedTask;
        }).ConfigureAwait(false);

        EnclosingIpFacts cut127 = EnclosingIpFacts.Get(cut: true, hopLimit: 127);
        EnclosingIpFacts uncut127 = EnclosingIpFacts.Get(cut: false, hopLimit: 127);
        EnclosingIpFacts uncut255 = EnclosingIpFacts.Get(cut: false, hopLimit: 255);
        await Assert.That(unknown.Known).IsFalse();
        await Assert.That(unknown.Cut).IsFalse();
        await Assert.That(unknown.HopLimit).IsEqualTo((byte)0);
        await Assert.That(cut127.Known && cut127.Cut).IsTrue();
        await Assert.That(cut127.HopLimit).IsEqualTo((byte)127);
        await Assert.That(uncut255.Known && !uncut255.Cut).IsTrue();
        await Assert.That(uncut255.HopLimit).IsEqualTo((byte)255);
        await Assert.That(ReferenceEquals(cut127, uncut127)).IsFalse();
        for (int index = 0; index < results.Length; index++)
        {
            EnclosingIpFacts expected = (index & 1) == 0
                ? cut127
                : uncut127;
            await Assert.That(results[index]).IsSameReferenceAs(expected);
        }
    }

    /// <summary>Builds a complete Ethernet + IPv4 + ICMP Echo Request frame with the supplied echo payload.</summary>
    /// <param name="payload">Echo payload bytes placed after the 8-byte ICMP header.</param>
    /// <returns>Serialized Ethernet frame bytes with valid IPv4 and ICMP checksums.</returns>
    private static byte[] _IcmpEchoFrame(byte[] payload)
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0xC0A80101), new IPv4Address(0xC0A80102));
        IcmpV4EchoLayer icmp = new(identifier: 1, sequenceNumber: 1, isReply: false);
        return FrameStack.Start(eth).Then(ip).Then(icmp).CreateWithFixedValues().EmitFrame(payload);
    }

    /// <summary>
    /// Builds an Ethernet + IPv4 + ICMP Echo Request frame whose IPv4 header declares 16 bytes more than the captured
    /// slice holds.
    /// </summary>
    /// <returns>Snaplen-cut Ethernet frame bytes matching the Build truncation test.</returns>
    private static byte[] _CutIcmpEchoFrame()
    {
        byte[] frame = _IcmpEchoFrame(new byte[32]);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(14 + 2, 2), (ushort)(20 + 8 + 32 + 16));
        return frame[..^16];
    }

    /// <summary>Parses <paramref name="frame"/> in <see cref="FieldTreeMode.Build"/> and reads a string
    /// field.</summary>
    /// <param name="stack">Protocol stack used to parse.</param>
    /// <param name="frame">Frame to parse.</param>
    /// <param name="packetId">Packet identifier for the parse.</param>
    /// <param name="fieldName">Registered string field name.</param>
    /// <returns>Materialized string value, or <see cref="string.Empty"/> when absent.</returns>
    private static string _BuildStringField(Stack stack, Frame frame, int packetId, string fieldName)
    {
        Packet packet = _ParseExpected(stack, frame, packetId, FieldTreeMode.Build);
        FieldId id = stack.GetFieldId(fieldName)!.Value; // Invariant: caller supplies a registered field name.
        if (packet.TryGetFieldValue(id, out FieldValue value, materialize: true)
            && value.Data.TryGetAsString(out string? text))
        {
            return text;
        }

        return string.Empty;
    }

    /// <summary>
    /// Parses <paramref name="frame"/> in <see cref="FieldTreeMode.Skip"/> with an observer watching
    /// <paramref name="fieldName"/>
    /// (both value and display text) and returns the observed string value.
    /// </summary>
    /// <param name="stack">Protocol stack used to parse.</param>
    /// <param name="frame">Frame to parse.</param>
    /// <param name="packetId">Packet identifier for the parse.</param>
    /// <param name="fieldName">Registered string field name to watch.</param>
    /// <param name="firstProtocol">Optional entry protocol override.</param>
    /// <returns>First string value observed for <paramref name="fieldName"/>, or <see cref="string.Empty"/> when
    /// absent.</returns>
    private static string _ParseSkipWatchingString(
        Stack stack,
        Frame frame,
        int packetId,
        string fieldName,
        ProtocolId? firstProtocol = null)
    {
        FieldId id = stack.GetFieldId(fieldName)!.Value; // Invariant: caller supplies a registered field name.
        SingleStringFieldObserver collector = new(id);
        ParseObserver observer = new()
        {
            Observer = collector,
            Watch = FieldWatch.ForExtraction(stack, id),
            DisplayText = FieldWatch.Only(stack, id),
        };
        ParseOptions options = new(FieldTreeMode.Skip, firstProtocol: firstProtocol, observers: new[] { observer });
        PacketId pid = packetId;
        if (!Packet.TryParse(pid, stack, frame, in options, out Packet? packet, out ParseFailure failure)
            || packet is null)
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return collector.Recorded;
    }

    /// <summary>Captures the first string value emitted for a single watched field during a parse.</summary>
    /// <param name="targetFieldId">Field identifier to capture.</param>
    private sealed class SingleStringFieldObserver(FieldId targetFieldId) : IFieldObserver
    {
        /// <summary>Captured string value, or <see cref="string.Empty"/> when the field was not emitted.</summary>
        internal string Recorded { get; private set; } = string.Empty;

        /// <inheritdoc/>
        public void BeginPacket(PacketId id, Timestamp timestamp)
        {
        }

        /// <inheritdoc/>
        public void EndPacket(PacketId id, bool complete)
        {
        }

        /// <inheritdoc/>
        public void OnField(in FieldVisit visit)
        {
            if (visit.FieldId == targetFieldId
                && Recorded.Length == 0
                && visit.Value.Data.TryGetAsString(out string? text))
            {
                Recorded = text;
            }
        }
    }

    #endregion

    #region ICMPv6 enclosing-header parity

    /// <summary>
    /// Verifies that an ICMPv6 echo request cut short by the capture length reports <c>[Unverified]</c> in
    /// <see cref="FieldTreeMode.Skip"/> (observer and value cache) just as in <see cref="FieldTreeMode.Build"/>.
    /// </summary>
    [Test]
    public async Task CutIcmpv6MessageIsUnverifiedInSkipAsInBuild()
    {
        byte[] fullFrame = _Icmpv6EchoFrameWithPayload(new byte[32]);
        BinaryPrimitives.WriteUInt16BigEndian(fullFrame.AsSpan(14 + 4, 2), (ushort)(8 + 32 + 16));
        byte[] cutFrame = fullFrame[..^16];
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("icmpv6.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, cutFrame);

        string build = _BuildStringField(stack, frame, 0, "icmpv6.checksum.status");
        string skipObserved = _ParseSkipWatchingString(stack, frame, 1, "icmpv6.checksum.status");
        FieldId statusId = stack.GetFieldId("icmpv6.checksum.status")!.Value; // Invariant: standard stack registers icmpv6.checksum.status.
        ValueCache skipCache = new(stack, [new(statusId)]);
        _ = _ParseExpected(stack, frame, 2, FieldTreeMode.Skip, skipCache);

        await Assert.That(skipObserved).IsEqualTo(build);
        await Assert.That(skipObserved).IsEqualTo("[Unverified]");
        await Assert.That(_StringRow(skipCache, statusId)).IsEqualTo("[Unverified]");
    }

    /// <summary>
    /// Verifies ICMPv6 checksum verification in <see cref="FieldTreeMode.Skip"/> across corrupt complete messages,
    /// extension-header length subtraction, bare ICMPv6 without IPv6 dispatch, and zero-payload-length jumbograms.
    /// </summary>
    [Test]
    public async Task Icmpv6ExtensionHeaderJumbogramAndBadChecksumBoundariesInSkip()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("icmpv6.verify_checksum", SettingValue.Bool(true)));
        byte[] badFrame = _Icmpv6EchoFrameWithPayload([1, 2, 3, 4]);
        badFrame[14 + 40 + 2] ^= 0xFF;
        byte[] bareIcmpv6 = _Icmpv6EchoFrameWithPayload([1, 2, 3, 4])[(14 + 40)..];
        ProtocolId icmpv6Id = stack.GetProtocolId("icmpv6")!.Value; // Invariant: standard stack registers icmpv6.
        byte[] extFitFrame = _Ipv6DestinationOptionsIcmpv6Frame(extraDeclaredBytes: 0);
        byte[] extCutFrame = _Ipv6DestinationOptionsIcmpv6Frame(extraDeclaredBytes: 1);
        byte[] jumboFrame = _Ipv6JumbogramIcmpv6Frame(declaredJumboPayload: 70_000, capturedBodyLength: 16);

        string badSkip = _ParseSkipWatchingString(stack, _Frame(stack, badFrame), 0, "icmpv6.checksum.status");
        string badBuild = _BuildStringField(stack, _Frame(stack, badFrame), 1, "icmpv6.checksum.status");
        string bareSkip = _ParseSkipWatchingString(stack, _Frame(stack, bareIcmpv6), 2, "icmpv6.checksum.status", icmpv6Id);
        string extFitSkip = _ParseSkipWatchingString(stack, _Frame(stack, extFitFrame), 3, "icmpv6.checksum.status");
        string extCutSkip = _ParseSkipWatchingString(stack, _Frame(stack, extCutFrame), 4, "icmpv6.checksum.status");
        string extCutBuild = _BuildStringField(stack, _Frame(stack, extCutFrame), 5, "icmpv6.checksum.status");
        string jumboSkip = _ParseSkipWatchingString(stack, _Frame(stack, jumboFrame), 6, "icmpv6.checksum.status");
        string jumboBuild = _BuildStringField(stack, _Frame(stack, jumboFrame), 7, "icmpv6.checksum.status");

        await Assert.That(badSkip).IsEqualTo(badBuild);
        await Assert.That(badSkip).IsEqualTo("[Bad]");
        await Assert.That(bareSkip).IsEqualTo("[Unverified]");
        await Assert.That(extFitSkip).IsEqualTo("[Good]");
        await Assert.That(extCutSkip).IsEqualTo(extCutBuild);
        await Assert.That(extCutSkip).IsEqualTo("[Unverified]");
        await Assert.That(jumboSkip).IsEqualTo(jumboBuild);
        await Assert.That(jumboSkip).IsEqualTo("[Bad]");
    }

    /// <summary>
    /// Verifies that <see cref="IPv6Protocol.TryGetCachedUpperLayerLength"/> returns <see langword="false"/> outside an
    /// active
    /// IPv6 parse and for a non-matching packet instance.
    /// </summary>
    [Test]
    public async Task TryGetCachedUpperLayerLengthReturnsFalseOutsideActiveIpv6Parse()
    {
        using Stack stack = _BuildStandardStack();
        Packet first = _ParseExpected(stack, _Frame(stack, _Icmpv6EchoFrame()), 0);
        Packet other = _ParseExpected(stack, _Frame(stack, _UdpFrame()), 1);

        bool afterParse = IPv6Protocol.TryGetCachedUpperLayerLength(first, out int firstUpper);
        bool wrongOwner = IPv6Protocol.TryGetCachedUpperLayerLength(other, out int otherUpper);

        await Assert.That(afterParse).IsFalse();
        await Assert.That(firstUpper).IsEqualTo(0);
        await Assert.That(wrongOwner).IsFalse();
        await Assert.That(otherUpper).IsEqualTo(0);
    }

    /// <summary>
    /// Verifies that an NDP Neighbor Solicitation arriving with hop limit 64 emits <c>icmpv6.nd.error.hop_limit</c> and
    /// records
    /// the <c>icmpv6.nd.error</c> index group in both <see cref="FieldTreeMode.Build"/> and
    /// <see cref="FieldTreeMode.Skip"/>.
    /// </summary>
    [Test]
    public async Task NdpHopLimitErrorIsEmittedInSkipAsInBuild()
    {
        const string expectedError = "IPv6 hop limit must be 255 for this message (found 64)";
        using Stack stack = _BuildStandardStack();
        Frame frame = _Frame(stack, _NdpNeighborSolicitationFrame(hopLimit: 64));
        IndexGroupId errorGroupId = stack.GetIndexGroupId("icmpv6.nd.error")!.Value; // Invariant: standard stack registers group.
        PacketIndex buildIndex = new(stack);
        PacketIndex skipIndex = new(stack);

        ParseOptions buildOptions = new(FieldTreeMode.Build, index: buildIndex);
        bool parsedBuild = Packet.TryParse(0, stack, frame, in buildOptions, out Packet? buildPacket,
            out ParseFailure buildFailure);
        FieldId hopLimitErrorId = stack.GetFieldId("icmpv6.nd.error.hop_limit")!.Value; // Invariant: standard stack registers field.
        string buildText = buildPacket is not null
            && buildPacket.TryGetFieldValue(hopLimitErrorId, out FieldValue buildVal, materialize: true)
            && buildVal.Data.TryGetAsString(out string? bText)
                ? bText
                : string.Empty;

        SingleStringFieldObserver collector = new(hopLimitErrorId);
        ParseObserver observer = new()
        {
            Observer = collector,
            Watch = FieldWatch.ForExtraction(stack, hopLimitErrorId),
            DisplayText = FieldWatch.Only(stack, hopLimitErrorId),
        };
        ValueCache skipCache = new(stack, [new(hopLimitErrorId)]);
        ParseOptions skipOptions = new(FieldTreeMode.Skip, cache: skipCache, index: skipIndex,
            observers: new[] { observer });
        bool parsedSkip = Packet.TryParse(1, stack, frame, in skipOptions, out _, out ParseFailure skipFailure);

        await Assert.That(parsedBuild).IsTrue();
        await Assert.That(buildFailure).IsEqualTo(ParseFailure.None);
        await Assert.That(parsedSkip).IsTrue();
        await Assert.That(skipFailure).IsEqualTo(ParseFailure.None);
        await Assert.That(collector.Recorded).IsEqualTo(buildText);
        await Assert.That(collector.Recorded).IsEqualTo(expectedError);
        await Assert.That(_StringRow(skipCache, hopLimitErrorId)).IsEqualTo(expectedError);
        await Assert.That(buildIndex.GroupCardinality(errorGroupId)).IsEqualTo(1L);
        await Assert.That(skipIndex.GroupCardinality(errorGroupId)).IsEqualTo(1L);
    }

    /// <summary>
    /// Verifies that NDP Neighbor Solicitations with hop limit 255 or without an enclosing IPv6 caller emit neither
    /// <c>icmpv6.nd.error.hop_limit</c> nor the <c>icmpv6.nd.error</c> index group in <see cref="FieldTreeMode.Skip"/>
    /// or
    /// <see cref="FieldTreeMode.Build"/>.
    /// </summary>
    [Test]
    public async Task NdpHopLimit255AndNonIpv6CallerEmitNoHopLimitError()
    {
        using Stack stack = _BuildStandardStack();
        IndexGroupId errorGroupId = stack.GetIndexGroupId("icmpv6.nd.error")!.Value; // Invariant: standard stack registers group.
        byte[] validNdpBytes = _NdpNeighborSolicitationFrame(hopLimit: 255);
        Frame validFrame = _Frame(stack, validNdpBytes);
        PacketIndex validSkipIndex = new(stack);
        ParseOptions validIndexedSkip = new(FieldTreeMode.Skip, index: validSkipIndex);
        byte[] bareNdp = validNdpBytes[(14 + 40)..];
        ProtocolId icmpv6Id = stack.GetProtocolId("icmpv6")!.Value; // Invariant: standard stack registers icmpv6.
        PacketIndex bareIndex = new(stack);
        ParseOptions bareIndexedSkip = new(FieldTreeMode.Skip, index: bareIndex, firstProtocol: icmpv6Id);

        string buildValid = _BuildStringField(stack, validFrame, 0, "icmpv6.nd.error.hop_limit");
        string skipValid = _ParseSkipWatchingString(stack, validFrame, 1, "icmpv6.nd.error.hop_limit");
        bool parsedValidIndexed = Packet.TryParse(2, stack, validFrame, in validIndexedSkip, out _, out _);
        string bareSkip = _ParseSkipWatchingString(stack, _Frame(stack, bareNdp), 3, "icmpv6.nd.error.hop_limit", icmpv6Id);
        bool parsedBareIndexed = Packet.TryParse(4, stack, _Frame(stack, bareNdp), in bareIndexedSkip, out _, out _);

        await Assert.That(parsedValidIndexed).IsTrue();
        await Assert.That(parsedBareIndexed).IsTrue();
        await Assert.That(buildValid).IsEqualTo(string.Empty);
        await Assert.That(skipValid).IsEqualTo(string.Empty);
        await Assert.That(validSkipIndex.GroupCardinality(errorGroupId)).IsEqualTo(0L);
        await Assert.That(bareSkip).IsEqualTo(string.Empty);
        await Assert.That(bareIndex.GroupCardinality(errorGroupId)).IsEqualTo(0L);
    }

    /// <summary>Builds an Ethernet + IPv6 + ICMPv6 Neighbor Solicitation (type 135) frame with the specified IPv6 hop
    /// limit.</summary>
    /// <param name="hopLimit">Hop limit written to byte 7 of the IPv6 header.</param>
    /// <returns>Serialized Ethernet frame bytes.</returns>
    private static byte[] _NdpNeighborSolicitationFrame(byte hopLimit)
    {
        IPv6Address srcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01]);
        IPv6Address dstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0xFF, 0, 0x02]);
        byte[] ndpBody = new byte[20];
        ndpBody[4] = 0xFE;
        ndpBody[5] = 0x80;
        ndpBody[19] = 0x02;
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip = new(srcIp, dstIp, hopLimit: hopLimit);
        return FrameStack.Start(eth).Then(ip).Then(new IcmpV6Layer(135, 0)).CreateWithFixedValues().EmitFrame(ndpBody);
    }

    /// <summary>Builds a complete Ethernet + IPv6 + ICMPv6 Echo Request frame with the supplied body after the 4-byte
    /// ICMPv6 header.</summary>
    /// <param name="body">Bytes placed after type/code/checksum (at least 4 bytes for identifier and sequence).</param>
    /// <returns>Serialized Ethernet frame bytes with valid ICMPv6 pseudo-header checksum.</returns>
    private static byte[] _Icmpv6EchoFrameWithPayload(byte[] body)
    {
        IPv6Address srcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01]);
        IPv6Address dstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01]);
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv6Layer ip = new(srcIp, dstIp);
        return FrameStack.Start(eth).Then(ip).Then(new IcmpV6Layer(128, 0)).CreateWithFixedValues().EmitFrame(body);
    }

    /// <summary>
    /// Builds an Ethernet + IPv6 + 8-byte Destination Options header + 8-byte ICMPv6 Echo Request frame, adding
    /// <paramref name="extraDeclaredBytes"/> to the IPv6 payload length to test extension-header subtraction at the cut
    /// boundary.
    /// </summary>
    /// <param name="extraDeclaredBytes">Additional bytes added to the IPv6 payload-length field beyond what is
    /// present.</param>
    /// <returns>Serialized Ethernet frame bytes.</returns>
    private static byte[] _Ipv6DestinationOptionsIcmpv6Frame(int extraDeclaredBytes)
    {
        byte[] baseFrame = _Icmpv6EchoFrameWithPayload(new byte[4]);
        ReadOnlySpan<byte> ethAndIpv6 = baseFrame.AsSpan(0, 14 + 40);
        ReadOnlySpan<byte> icmpv6 = baseFrame.AsSpan(14 + 40, 8);
        byte[] destOpts = [58, 0, 1, 4, 0, 0, 0, 0];
        byte[] frame = [.. ethAndIpv6, .. destOpts, .. icmpv6];
        frame[14 + 6] = 60;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(14 + 4, 2), (ushort)(destOpts.Length + icmpv6.Length
            + extraDeclaredBytes));
        return frame;
    }

    /// <summary>
    /// Builds an Ethernet + IPv6 (payload length 0) + 8-byte Hop-by-Hop Jumbo Payload option + ICMPv6 Echo Request
    /// frame.
    /// </summary>
    /// <param name="declaredJumboPayload">32-bit jumbo payload length announced in the Hop-by-Hop option (&gt;
    /// 65,535).</param>
    /// <param name="capturedBodyLength">Captured ICMPv6 bytes after the Hop-by-Hop header.</param>
    /// <returns>Serialized Ethernet frame bytes whose fixed IPv6 payload length is 0.</returns>
    private static byte[] _Ipv6JumbogramIcmpv6Frame(uint declaredJumboPayload, int capturedBodyLength)
    {
        byte[] baseFrame = _Icmpv6EchoFrameWithPayload(new byte[capturedBodyLength + 12]);
        ReadOnlySpan<byte> ethAndIpv6 = baseFrame.AsSpan(0, 14 + 40);
        ReadOnlySpan<byte> icmpv6 = baseFrame.AsSpan(14 + 40, capturedBodyLength);
        byte[] hopByHop = new byte[8];
        hopByHop[0] = 58;
        hopByHop[1] = 0;
        hopByHop[2] = 0xC2;
        hopByHop[3] = 4;
        BinaryPrimitives.WriteUInt32BigEndian(hopByHop.AsSpan(4, 4), declaredJumboPayload);
        byte[] frame = [.. ethAndIpv6, .. hopByHop, .. icmpv6];
        frame[14 + 6] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(14 + 4, 2), 0);
        return frame;
    }

    #endregion

    #region Transport checksum verdicts decided at parse

    /// <summary>
    /// Verifies that a TCP segment cut by the capture length (the IPv4 header declares 16 bytes more than the frame
    /// holds)
    /// reports unverified (2) in <see cref="FieldTreeMode.Build"/> and in <see cref="FieldTreeMode.Skip"/>, not bad.
    /// </summary>
    [Test]
    public async Task CutTcpSegmentIsUnverifiedInSkipAsInBuild()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("tcp.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, _CutTcpFrame());
        FieldId statusId = stack.GetFieldId("tcp.checksum.status")!.Value; // Invariant: the standard stack registers it.

        Packet build = _ParseExpected(stack, frame, 0, FieldTreeMode.Build);
        ValueCache skip = new(stack, [new(statusId)]);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        await Assert.That(_U64Field(build, statusId)).IsEqualTo(2UL);
        await Assert.That(_U64Row(skip, statusId)).IsEqualTo(2UL);
    }

    /// <summary>
    /// Verifies that a UDP datagram cut by the capture length reports <c>[Unverified]</c> in Build and in Skip,
    /// although its
    /// UDP length field announces more bytes than were captured.
    /// </summary>
    [Test]
    public async Task CutUdpDatagramIsUnverifiedInSkipAsInBuild()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("udp.verify_checksum", SettingValue.Bool(true)));
        Frame frame = _Frame(stack, _CutUdpFrame());
        FieldId statusId = stack.GetFieldId("udp.checksum.status")!.Value; // Invariant: the standard stack registers it.

        string build = _BuildStringField(stack, frame, 0, "udp.checksum.status");
        ValueCache skip = new(stack, [new(statusId)]);
        _ = _ParseExpected(stack, frame, 1, FieldTreeMode.Skip, skip);

        await Assert.That(build).IsEqualTo("[Unverified]");
        await Assert.That(_StringRow(skip, statusId)).IsEqualTo("[Unverified]");
    }

    /// <summary>
    /// Verifies that the TCP checksum status of a packet is the verdict of that packet, also when its container is
    /// opened
    /// only after a later packet was parsed, on another thread: the populator reads no per-thread IP state.
    /// </summary>
    [Test]
    public async Task TcpVerdictBelongsToItsPacketWhenOpenedLaterOnAnotherThread()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("tcp.verify_checksum", SettingValue.Bool(true)));
        FieldId statusId = stack.GetFieldId("tcp.checksum.status")!.Value; // Invariant: the standard stack registers it.
        byte[] corrupted = _TcpFrame();
        corrupted[50] ^= 0xFF; // TCP checksum: 14 (Ethernet) + 20 (IPv4) + 16.

        Packet good = _ParseExpected(stack, _Frame(stack, _TcpFrame()), 0);
        Packet bad = _ParseExpected(stack, _Frame(stack, corrupted), 1);
        (ulong badStatus, ulong goodStatus) = await Task.Run(() => (_U64Field(bad, statusId), _U64Field(good,
            statusId)));

        await Assert.That(goodStatus).IsEqualTo(1UL);
        await Assert.That(badStatus).IsEqualTo(0UL);
    }

    /// <summary>
    /// Verifies that the ICMPv6 checksum status of a packet is the verdict of that packet, also when its container is
    /// opened only after a later packet was parsed, on another thread.
    /// </summary>
    [Test]
    public async Task Icmpv6VerdictBelongsToItsPacketWhenOpenedLaterOnAnotherThread()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("icmpv6.verify_checksum", SettingValue.Bool(true)));
        FieldId statusId = stack.GetFieldId("icmpv6.checksum.status")!.Value; // Invariant: the standard stack registers it.
        byte[] corrupted = _Icmpv6EchoFrame();
        corrupted[14 + 40 + 2] ^= 0xFF; // ICMPv6 checksum: Ethernet + IPv6 fixed header + 2.

        Packet good = _ParseExpected(stack, _Frame(stack, _Icmpv6EchoFrame()), 0);
        Packet bad = _ParseExpected(stack, _Frame(stack, corrupted), 1);
        (string badStatus, string goodStatus) = await Task.Run(() => (_StringField(bad, statusId), _StringField(good,
            statusId)));

        await Assert.That(goodStatus).IsEqualTo("[Good]");
        await Assert.That(badStatus).IsEqualTo("[Bad]");
    }

    /// <summary>
    /// Verifies that <see cref="EnclosingIpFacts"/> interns one instance per checksum verdict, keeps the two-argument
    /// form
    /// equal to "not checked", maps unknown headers per verdict, and refuses an undefined verdict.
    /// </summary>
    [Test]
    public async Task EnclosingIpFactsInternsEachChecksumVerdict()
    {
        EnclosingIpFacts good = EnclosingIpFacts.Get(cut: false, hopLimit: 64, TransportChecksum.Good);
        EnclosingIpFacts bad = EnclosingIpFacts.Get(cut: false, hopLimit: 64, TransportChecksum.Bad);
        EnclosingIpFacts unknownUnverified = EnclosingIpFacts.UnknownWith(TransportChecksum.Unverified);

        await Assert.That(EnclosingIpFacts.Get(cut: false, hopLimit: 64, TransportChecksum.Good)).IsSameReferenceAs(
            good);
        await Assert.That(bad).IsNotSameReferenceAs(good);
        await Assert.That(bad.Checksum).IsEqualTo(TransportChecksum.Bad);
        await Assert.That(EnclosingIpFacts.Get(cut: true, hopLimit: 1))
            .IsSameReferenceAs(EnclosingIpFacts.Get(cut: true, hopLimit: 1, TransportChecksum.NotChecked));
        await Assert.That(EnclosingIpFacts.UnknownWith(TransportChecksum.NotChecked)).IsSameReferenceAs(EnclosingIpFacts
            .Unknown);
        await Assert.That(unknownUnverified.Known).IsFalse();
        await Assert.That(unknownUnverified.Checksum).IsEqualTo(TransportChecksum.Unverified);
        await Assert.That(() => EnclosingIpFacts.Get(cut: false, hopLimit: 0, (TransportChecksum)4))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => EnclosingIpFacts.UnknownWith((TransportChecksum)4))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Verifies that <see cref="EnclosingIp.TryGetActive"/> finds nothing once the parse has returned: the per-thread
    /// state
    /// belongs to the running parse only, which is why no populator may read it.
    /// </summary>
    [Test]
    public async Task EnclosingIpIsNotFoundOutsideTheParse()
    {
        using Stack stack = _BuildStandardStack();
        Packet packet = _ParseExpected(stack, _Frame(stack, _TcpFrame()), 0);

        bool found = EnclosingIp.TryGetActive(packet, out _);

        await Assert.That(found).IsFalse();
    }

    /// <summary>Builds an Ethernet/IPv4/TCP frame with a 32-byte payload, cut by <see cref="_CutByCapture"/>.</summary>
    /// <returns>The cut frame.</returns>
    private static byte[] _CutTcpFrame()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002));
        TcpLayer tcp = new(49152, 80, seqNum: 1000, ackNum: 0, flags: TcpFlags.Psh);
        return _CutByCapture(FrameStack.Start(eth).Then(ip).Then(tcp).CreateWithFixedValues().EmitFrame(new byte[32]));
    }

    /// <summary>Builds an Ethernet/IPv4/UDP frame with a 32-byte payload, cut by <see cref="_CutByCapture"/>.</summary>
    /// <returns>The cut frame.</returns>
    private static byte[] _CutUdpFrame()
    {
        EthernetLayer eth = new(_DstMac, _SrcMac);
        IPv4Layer ip = new(new IPv4Address(0x0A000001), new IPv4Address(0x0A000002));
        UdpLayer udp = new(12345, 53);
        return _CutByCapture(FrameStack.Start(eth).Then(ip).Then(udp).CreateWithFixedValues().EmitFrame(new byte[32]));
    }

    /// <summary>
    /// Makes the IPv4 total length of an Ethernet/IPv4 <paramref name="frame"/> declare 16 bytes more and drops the
    /// last 16
    /// bytes: the capture cut the transport message.
    /// </summary>
    /// <param name="frame">A complete frame with at least 16 payload bytes.</param>
    /// <returns>The cut frame.</returns>
    private static byte[] _CutByCapture(byte[] frame)
    {
        ushort totalLength = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(14 + 2, 2));
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(14 + 2, 2), (ushort)(totalLength + 16));
        return frame[..^16];
    }

    /// <summary>Materializes and reads an unsigned field; <see cref="ulong.MaxValue"/> when absent.</summary>
    /// <param name="packet">A parsed Build packet.</param>
    /// <param name="fieldId">The field to read.</param>
    /// <returns>The value.</returns>
    private static ulong _U64Field(Packet packet, FieldId fieldId)
        => packet.TryGetFieldValue(fieldId, out FieldValue value, materialize: true) && value.Data.TryGetAsU64(
            out ulong number)
            ? number
            : ulong.MaxValue;

    /// <summary>Materializes and reads a string field; <see cref="string.Empty"/> when absent.</summary>
    /// <param name="packet">A parsed Build packet.</param>
    /// <param name="fieldId">The field to read.</param>
    /// <returns>The value.</returns>
    private static string _StringField(Packet packet, FieldId fieldId)
        => packet.TryGetFieldValue(fieldId, out FieldValue value, materialize: true) && value.Data.TryGetAsString(
            out string? text)
            ? text
            : string.Empty;

    #endregion

    /// <summary>
    /// Parses a frame the test expects to succeed. A false return means the fixture is broken.
    /// </summary>
    private static Packet _ParseExpected(
        Stack stack,
        Frame frame,
        int packetId,
        FieldTreeMode fieldTree = FieldTreeMode.Build,
        ValueCache? cache = null,
        ProtocolId? firstProtocol = null)
    {
        ParseOptions options = new(fieldTree, cache, firstProtocol: firstProtocol);
        PacketId id = packetId;
        if (!Packet.TryParse(id, stack, frame, in options, out Packet? packet, out ParseFailure failure)
            || packet is null)
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet;
    }

    private static byte[] _Icmpv6EchoFrame()
    {
        MacAddress dstMac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);
        MacAddress srcMac = MacAddress.FromBytes([0x33, 0x33, 0x00, 0x00, 0x00, 0x01]);
        IPv6Address srcIp = IPv6Address.FromBytes([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01]);
        IPv6Address dstIp = IPv6Address.FromBytes([0xFF, 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01]);
        byte[] body = new byte[4];
        EthernetLayer eth = new(dstMac, srcMac);
        IPv6Layer ip = new(srcIp, dstIp);
        return FrameStack.Start(eth).Then(ip).Then(new IcmpV6Layer(128, 0)).CreateWithFixedValues().EmitFrame(body);
    }

    /// <summary>First recorded value of an unsigned series, or <see cref="ulong.MaxValue"/> when nothing was
    /// recorded.</summary>
    private static ulong _U64Row(ValueCache cache, FieldId fieldId)
    {
        foreach (ValueCacheSeries series in cache.Series)
        {
            if (series.FieldId == fieldId && series is ValueCacheSeries<ulong> numbers && numbers.Count > 0)
            {
                return numbers[0].Value;
            }
        }

        return ulong.MaxValue;
    }

    private static string _StringRow(ValueCache cache, FieldId fieldId)
    {
        foreach (ValueCacheSeries series in cache.Series)
        {
            if (series.FieldId == fieldId && series is ValueCacheSeries<string> strings)
            {
                if (strings.Count > 0)
                {
                    return strings[0].Value;
                }
            }
        }

        return string.Empty;
    }
}
