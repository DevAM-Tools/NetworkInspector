// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

// CA2007 (ConfigureAwait): disabled file-wide. These are in-process TUnit test
// methods awaiting helper Tasks. TUnit runs tests on its own runner with no
// captured UI/ASP.NET synchronization context, so ConfigureAwait(false) cannot
// change scheduling here — it would only add noise and obscure the assertions.
#pragma warning disable CA2007

namespace NetworkInspector.FrameBuilder.Tests.Negative;

/// <summary>
/// Negative-compile tests: each snippet under <c>Negative/Snippets/</c>
/// describes a stack composition that MUST be rejected by the C# compiler
/// because the capability constraints of the <c>Then(...)</c> overloads do
/// not match.  Each test asserts that compilation produces at least one
/// error diagnostic and that every error is a composition diagnostic; a
/// positive control proves that the harness compiles a valid stack cleanly.
/// </summary>
internal sealed class NegativeCompileTests
{
    #region Positive control

    /// <summary>
    /// Positive control: a valid Eth -&gt; IPv4 -&gt; UDP -&gt; SOME/IP stack compiles with zero error diagnostics in
    /// the same wrapper and with the same references as the negative snippets, so a broken reference, namespace,
    /// or wrapper fails this test instead of letting every negative test pass.
    /// </summary>
    [Test]
    public async Task ValidEthernetIpv4UdpStackCompilesCleanly()
    {
        IReadOnlyList<Diagnostic> diagnostics = NegativeCompileHarness.Compile("Eth_IPv4_Udp_SomeIp_must_compile.cs.txt");
        List<Diagnostic> errors = [.. diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)];
        string described = string.Join("; ", errors.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d}")));

        await Assert.That(errors.Count)
            .IsEqualTo(0)
            .Because(Invariant($"the positive control must compile cleanly: {described}"));
    }

    #endregion

    #region Rejected compositions

    /// <summary>Eth -&gt; UDP: outer EthernetLayer does not provide a pseudo-header for the UDP transport.</summary>
    [Test]
    public async Task EthThenUdpDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Eth_then_Udp_must_not_compile.cs.txt");

    /// <summary>Eth -&gt; TCP: outer EthernetLayer does not provide a pseudo-header for the TCP transport.</summary>
    [Test]
    public async Task EthThenTcpDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Eth_then_Tcp_must_not_compile.cs.txt");

    /// <summary>FrameStack.Start with TCP: TCP is not IRootLayer.</summary>
    [Test]
    public async Task StartWithTcpDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Start_with_Tcp_must_not_compile.cs.txt");

    /// <summary>FrameStack.Start with UDP: UDP is not IRootLayer.</summary>
    [Test]
    public async Task StartWithUdpDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Start_with_Udp_must_not_compile.cs.txt");

    /// <summary>UDP -&gt; UDP: inner UDP requires a pseudo-header that the outer UDP does not provide.</summary>
    [Test]
    public async Task UdpThenUdpDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Udp_then_Udp_must_not_compile.cs.txt");

    /// <summary>SomeIp -&gt; anything: SomeIpLayer is a terminal payload layer (not IInteriorLayer); nothing may sit
    /// beneath it.</summary>
    [Test]
    public async Task StackOntoPayloadLayerDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Stack_onto_payload_layer_must_not_compile.cs.txt");

    /// <summary>TCP -&gt; WebSocket: WebSocketLayer is a stream producer, not a stack layer.</summary>
    [Test]
    public async Task TcpThenWebSocketDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Tcp_then_WebSocket_must_not_compile.cs.txt");

    /// <summary>Eth -&gt; ICMPv4 Echo: ICMP has no EtherType (link field, network child).</summary>
    [Test]
    public async Task EthThenIcmpV4EchoDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Eth_then_IcmpV4Echo_must_not_compile.cs.txt");

    /// <summary>IPv4 -&gt; ARP: ARP has no IP protocol number (IP protocol field, link child).</summary>
    [Test]
    public async Task IPv4ThenArpDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("IPv4_then_Arp_must_not_compile.cs.txt");

    /// <summary>IPv4 -&gt; VLAN: an 802.1Q tag lives under an EtherType (IP protocol field, link child).</summary>
    [Test]
    public async Task IPv4ThenVlanDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("IPv4_then_Vlan_must_not_compile.cs.txt");

    /// <summary>IPv4 -&gt; ICMPv6 Echo: ICMPv6 needs an IPv6 pseudo-header that IPv4 does not publish.</summary>
    [Test]
    public async Task IPv4ThenIcmpV6EchoDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("IPv4_then_IcmpV6Echo_must_not_compile.cs.txt");

    /// <summary>Eth -&gt; IPv6 Hop-by-Hop: an extension header lives under an IP protocol field.</summary>
    [Test]
    public async Task EthThenIPv6HopByHopDoesNotCompile()
        => await _AssertSnippetFailsOnComposition("Eth_then_IPv6HopByHop_must_not_compile.cs.txt");

    /// <summary>
    /// Asserts that the snippet fails only because no <c>Then(...)</c> overload accepts the layer pair:
    /// every error is a generic-constraint or no-applicable-extension diagnostic, so a typo in the
    /// snippet (an unknown type or a wrong constructor argument) cannot make the test pass.
    /// </summary>
    /// <param name="snippetName">Embedded snippet file name.</param>
    private static async Task _AssertSnippetFailsOnComposition(string snippetName)
    {
        IReadOnlyList<Diagnostic> diagnostics = NegativeCompileHarness.Compile(snippetName);
        List<Diagnostic> errors = [.. diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)];
        string described = string.Join("; ", errors.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d}")));

        await Assert.That(errors.Count)
            .IsGreaterThan(0)
            .Because(Invariant($"snippet '{snippetName}' must NOT compile"));
        await Assert.That(errors.All(d => _CompositionErrorIds.Contains(d.Id)))
            .IsTrue()
            .Because(Invariant($"snippet '{snippetName}' must fail only on the layer pairing: {described}"));
    }

    /// <summary>
    /// Diagnostics the compiler reports when no <c>Then(...)</c> candidate satisfies its constraints:
    /// CS0311/CS0315 (constraint not met for the best candidate) and CS1929 (no applicable extension).
    /// </summary>
    private static readonly string[] _CompositionErrorIds = ["CS0311", "CS0315", "CS1929"];

    #endregion
}
