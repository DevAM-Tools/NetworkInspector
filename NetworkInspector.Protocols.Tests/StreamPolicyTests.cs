// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests;

/// <summary>Exercises the effective configuration registered by the standard protocol stack, including operator
/// overrides.</summary>
internal sealed class StreamPolicyTests
{
    [Test]
    [Arguments("dns", 65537, 1048576, true)]
    [Arguments("http", 16777216, 16777216, false)]
    [Arguments("tls", 2097152, 4194304, false)]
    [Arguments("http2", 16777224, 16777224, true)]
    [Arguments("someip", 16777216, 17825792, false)]
    public async Task AnUnconfiguredGlobalPolicyRetainsEachProtocolDefault(string protocol, int pdu, int buffer,
        bool wireMaximum)
    {
        using Stack stack = ProtocolTestHelper.BuildStack();
        StreamReassemblyConfig effective = _Effective(stack, protocol);
        await Assert.That(effective.MaxPduSize).IsEqualTo(pdu);
        await Assert.That(effective.MaxBufferSize).IsEqualTo(buffer);
        await Assert.That(effective.PduLimitedByWireFormat).IsEqualTo(wireMaximum);
    }

    [Test]
    [Arguments("dns")]
    [Arguments("http")]
    [Arguments("tls")]
    [Arguments("http2")]
    [Arguments("someip")]
    public async Task AnExplicitGlobalDefaultLimitsEveryProtocol(string protocol)
    {
        const string pdu = "reassembly.maxStreamPduSize";
        const string buffer = "reassembly.maxStreamBufferSize";
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(
            (pdu, SettingValue.Limit(LimitValue.Of(65536))), (buffer, SettingValue.Limit(LimitValue.Of(1 << 20))));
        StreamReassemblyConfig effective = _Effective(stack, protocol);
        await Assert.That(effective.MaxPduSize).IsEqualTo(65536);
        await Assert.That(effective.PduLimitDefinition.Key).IsEqualTo(pdu);
        await Assert.That(effective.MaxBufferSize).IsEqualTo(1 << 20);
        await Assert.That(effective.BufferLimitDefinition.Key).IsEqualTo(buffer);
        await Assert.That(effective.PduLimitedByWireFormat).IsFalse();
    }

    [Test]
    public async Task ProtocolPolicyAndBufferCanBeMoreRestrictiveThanAnExplicitGlobalBudget()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(
            ("http.maxStreamPduSize", SettingValue.Limit(LimitValue.Of(4000))),
            ("tls.maxStreamBufferSize", SettingValue.Limit(LimitValue.Of(8000))),
            ("reassembly.maxStreamPduSize", SettingValue.Limit(LimitValue.Of(65536))),
            ("reassembly.maxStreamBufferSize", SettingValue.Limit(LimitValue.Off)));
        StreamReassemblyConfig http = _Effective(stack, "http");
        StreamReassemblyConfig tls = _Effective(stack, "tls");
        await Assert.That(http.MaxPduSize).IsEqualTo(4000);
        await Assert.That(http.PduLimitDefinition.Key).IsEqualTo("http.maxStreamPduSize");
        await Assert.That(tls.MaxPduSize).IsEqualTo(8000);
        await Assert.That(tls.MaxBufferSize).IsEqualTo(8000);
        await Assert.That(tls.PduLimitDefinition.Key).IsEqualTo("tls.maxStreamBufferSize");
    }

    [Test]
    public async Task OffLeavesWireFormatAndLegacySomeIpPreloadIntact()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(
            ("http2.maxStreamBufferSize", SettingValue.Limit(LimitValue.Off)),
            ("reassembly.maxStreamPduSize", SettingValue.Limit(LimitValue.Off)),
            ("someip.tcp_max_message_size", SettingValue.U64(4096)));
        StreamReassemblyConfig http2 = _Effective(stack, "http2");
        StreamReassemblyConfig someIp = _Effective(stack, "someip");
        await Assert.That(http2.MaxPduSize).IsEqualTo(16777224);
        await Assert.That(http2.PduLimitedByWireFormat).IsTrue();
        await Assert.That(someIp.MaxPduSize).IsEqualTo(4096);
        await Assert.That(someIp.MaxBufferSize).IsEqualTo((1 << 20) + 4096);
        await Assert.That(someIp.PduLimitDefinition.Key).IsEqualTo("someip.tcp_max_message_size");
    }

    [Test]
    [Arguments("reassembly.maxStreamPduSize")]
    [Arguments("http.maxStreamPduSize")]
    public async Task ActualHttpStreamNamesThePolicyThatRefusedItsCompleteRequest(string policy)
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings((policy, SettingValue.Limit(LimitValue.Of(
            1024))));
        TcpTestConversation conversation = new(80);
        conversation.Handshake();
        byte[] message = Encoding.ASCII.GetBytes("POST / HTTP/1.1\r\nContent-Length: 1200\r\n\r\n" + new string('x', 1200));
        conversation.ClientSend(message);
        Packet[] packets = conversation.ParseAll(stack);
        await ProtocolTestHelper.AssertStringFieldContains(stack, packets[^1], "tcp.error.reassembly_limit", policy).ConfigureAwait(false);
    }

    [Test]
    public async Task SomeIpOffStillFramesMessagesAndRespectsTheRepresentablePduSize()
    {
        using Stack stack = ProtocolTestHelper.BuildStackWithSettings(("someip.tcp_max_message_size", SettingValue.Limit(LimitValue.Off)));
        StreamReassemblyConfig effective = _Effective(stack, "someip");
        await Assert.That(effective.MaxPduSize).IsEqualTo(Array.MaxLength);
        TcpTestConversation conversation = new(30490);
        conversation.Handshake();
        conversation.ClientSend(SomeIpBytes.Message(1, 2, [3]));
        Packet[] packets = conversation.ParseAll(stack);
        await ProtocolTestHelper.AssertU64Field(stack, packets[^1], "someip.methodid", 2);
    }

    [Test]
    public async Task AppliedSomeIpPolicyRecomputesBufferHeadroomAndResynchronizationForNewDirections()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        using Stack stack = builder.Build();
        StreamReassemblyConfig before = _Effective(stack, "someip");
        Setting policy = settings.GetSetting("someip.tcp_max_message_size")!;
        policy.SetPendingValue(SettingValue.Limit(LimitValue.Of(2048)));
        settings.ApplyChanges();
        StreamReassemblyConfig after = _Effective(stack, "someip");

        await Assert.That(before.MaxPduSize).IsEqualTo(16 << 20);
        await Assert.That(after.MaxPduSize).IsEqualTo(2048);
        await Assert.That(after.MaxBufferSize).IsEqualTo((1 << 20) + 2048);
        byte[] candidate = [0, .. SomeIpBytes.Message(1, 1, [], lengthOverride: 3000)];
        await Assert.That(before.ResyncHeuristic!.Resync(candidate).IsSuccess).IsTrue();
        await Assert.That(after.ResyncHeuristic!.Resync(candidate).IsSuccess).IsFalse();
    }

    private static StreamReassemblyConfig _Effective(Stack stack, string protocol) =>
        stack.GetStreamReassemblyConfig(stack.GetProtocolId(protocol)!.Value)!.WithLimits(stack.Limits);
}
