// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

// CA2007: helpers below await TUnit assertion tasks via small Task-returning
// methods; ConfigureAwait is irrelevant inside an in-process test runner and
// would clutter every line.  Disabled file-wide.
#pragma warning disable CA2007

namespace NetworkInspector.FrameBuilder.Tests.Capabilities;

/// <summary>
/// Reflection-based sanity checks of the capability markers: every layer struct implements the capability
/// interfaces that drive its compile-time composition, and none implements an interface named like a positional
/// slot (<c>ILinkLayer</c>, <c>INetworkLayer</c>, <c>ITransportLayer</c>, <c>IApplicationLayer</c>).
/// </summary>
/// <remarks>
/// Slot-interface presence is detected by name, because the library declares no such types and
/// <c>typeof(ILinkLayer)</c> does not compile.  An interface of such a name on a layer fails the corresponding test.
/// </remarks>
internal sealed class CapabilitySanityTests
{
    #region Shared assertions

    /// <summary>Names of the positional slot interfaces that no layer may implement.</summary>
    private static readonly string[] _RemovedSlotInterfaces =
        ["ILinkLayer", "INetworkLayer", "ITransportLayer", "IApplicationLayer"];

    /// <summary>Asserts that <paramref name="layer"/> implements no interface named in
    /// <see cref="_RemovedSlotInterfaces"/>.</summary>
    /// <param name="layer">Layer type to inspect.</param>
    /// <returns>A task that completes when every name has been checked; the assertion fails on the first
    /// match.</returns>
    private static async Task _AssertNoSlotInterfaces(
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.Interfaces)] Type layer)
    {
        Type[] all = layer.GetInterfaces();
        foreach (string slot in _RemovedSlotInterfaces)
        {
            string slotLocal = slot;
            bool present = System.Linq.Enumerable.Any(all, i => i.Name == slotLocal);
            await Assert.That(present)
                .IsFalse()
                .Because(Invariant($"{layer.Name} must not implement removed slot interface {slot}"));
        }
    }

    /// <summary>Asserts that <paramref name="layer"/> implements <typeparamref name="TIface"/>.</summary>
    /// <typeparam name="TIface">Capability interface the layer must implement.</typeparam>
    /// <param name="layer">Layer type to inspect.</param>
    /// <returns>A task that completes when the assertion has run.</returns>
    private static async Task _AssertImplements<TIface>(Type layer)
    {
        await Assert.That(typeof(TIface).IsAssignableFrom(layer))
            .IsTrue()
            .Because(Invariant($"{layer.Name} must implement {typeof(TIface).Name}"));
    }

    #endregion

    #region Link and network layers

    /// <summary><see cref="EthernetLayer"/> is a stateless root that accepts link children and provides an
    /// MTU.</summary>
    [Test]
    public async Task EthernetLayerHasRootAndEtherTypeProvider()
    {
        Type t = typeof(EthernetLayer);
        await _AssertImplements<IRootLayer>(t);
        await _AssertImplements<IAcceptsLinkChild>(t);
        await _AssertImplements<IProvidesMtu>(t);
        await _AssertImplements<IStatelessLayer>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="VlanLayer"/> is a link child that itself accepts link children (EtherType in and
    /// out).</summary>
    [Test]
    public async Task VlanLayerBridgesEtherTypeNamespace()
    {
        Type t = typeof(VlanLayer);
        await _AssertImplements<ILinkChild>(t);
        await _AssertImplements<IAcceptsLinkChild>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary>
    /// <see cref="IPv4Layer"/> is a root and a link and network child, accepts network children, publishes a
    /// pseudo-header
    /// and is fragmentable.
    /// </summary>
    [Test]
    public async Task IPv4LayerIsRootAndCrossesIntoIpNextProtocol()
    {
        Type t = typeof(IPv4Layer);
        await _AssertImplements<IRootLayer>(t);
        await _AssertImplements<ILinkChild>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertImplements<IProvidesPseudoHeader>(t);
        await _AssertImplements<IFragmentable>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary>
    /// <see cref="IPv6Layer"/> is a root and a link and network child, accepts network children and publishes an IPv6
    /// pseudo-header.
    /// </summary>
    [Test]
    public async Task IPv6LayerIsRootAndCrossesIntoIpNextProtocol()
    {
        Type t = typeof(IPv6Layer);
        await _AssertImplements<IRootLayer>(t);
        await _AssertImplements<ILinkChild>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertImplements<IProvidesIPv6PseudoHeader>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="ArpLayer"/> is a link child and publishes no pseudo-header.</summary>
    [Test]
    public async Task ArpLayerTerminatesEtherTypeChainWithoutPseudoHeader()
    {
        Type t = typeof(ArpLayer);
        await _AssertImplements<ILinkChild>(t);
        await Assert.That(typeof(IProvidesPseudoHeader).IsAssignableFrom(t)).IsFalse();
        await _AssertNoSlotInterfaces(t);
    }

    #endregion

    #region Transport layers

    /// <summary><see cref="TcpLayer"/> is a network child that requires a pseudo-header.</summary>
    [Test]
    public async Task TcpLayerRequiresIpNextProtocolAndPseudoHeader()
    {
        Type t = typeof(TcpLayer);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IRequiresPseudoHeader>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="UdpLayer"/> is a network child that requires a pseudo-header.</summary>
    [Test]
    public async Task UdpLayerRequiresIpNextProtocolAndPseudoHeader()
    {
        Type t = typeof(UdpLayer);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IRequiresPseudoHeader>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="IcmpV4EchoLayer"/> is a network child that requires no pseudo-header.</summary>
    [Test]
    public async Task IcmpV4EchoLayerRequiresIpNextProtocolButNoPseudoHeader()
    {
        Type t = typeof(IcmpV4EchoLayer);
        await _AssertImplements<INetworkChild>(t);
        await Assert.That(typeof(IRequiresPseudoHeader).IsAssignableFrom(t)).IsFalse();
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary>
    /// <see cref="IcmpV6EchoLayer"/> is a network child that requires an IPv6 carrier instead of the generic
    /// pseudo-header capability.
    /// </summary>
    [Test]
    public async Task IcmpV6EchoLayerRequiresIpNextProtocolAndIPv6Carrier()
    {
        Type t = typeof(IcmpV6EchoLayer);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IRequiresIPv6Carrier>(t);
        await Assert.That(typeof(IRequiresPseudoHeader).IsAssignableFrom(t)).IsFalse();
        await _AssertNoSlotInterfaces(t);
    }

    #endregion

    #region IPv6 extension layers

    /// <summary>
    /// <see cref="IPv6HopByHopLayer"/> is an IPv6 extension that chains network children and passes the IPv6
    /// pseudo-header on.
    /// </summary>
    [Test]
    public async Task IPv6HopByHopLayerIsExtensionLayerInIpNextProtocolNamespace()
    {
        Type t = typeof(IPv6HopByHopLayer);
        await _AssertImplements<IIPv6ExtensionLayer>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertImplements<IProvidesPseudoHeader>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="IPv6RoutingLayer"/> is an IPv6 extension that is a network child and accepts network
    /// children.</summary>
    [Test]
    public async Task IPv6RoutingLayerIsExtensionLayerInIpNextProtocolNamespace()
    {
        Type t = typeof(IPv6RoutingLayer);
        await _AssertImplements<IIPv6ExtensionLayer>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary>
    /// <see cref="IPv6DestinationOptionsLayer"/> is an IPv6 extension that is a network child and accepts network
    /// children.
    /// </summary>
    [Test]
    public async Task IPv6DestinationOptionsLayerIsExtensionLayerInIpNextProtocolNamespace()
    {
        Type t = typeof(IPv6DestinationOptionsLayer);
        await _AssertImplements<IIPv6ExtensionLayer>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="IPv6FragmentExtensionLayer"/> is a fragmentable IPv6 extension that chains network
    /// children.</summary>
    [Test]
    public async Task IPv6FragmentExtensionLayerIsFragmentableExtension()
    {
        Type t = typeof(IPv6FragmentExtensionLayer);
        await _AssertImplements<IIPv6ExtensionLayer>(t);
        await _AssertImplements<IFragmentable>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertNoSlotInterfaces(t);
    }

    #endregion

    #region Application and bus layers

    /// <summary><see cref="SomeIpLayer"/> is a payload layer and provides no next-protocol value.</summary>
    [Test]
    public async Task SomeIpLayerIsPayloadLayer()
    {
        Type t = typeof(SomeIpLayer);
        await _AssertImplements<IPayloadLayer>(t);
        await Assert.That(typeof(IProvidesNextProtocolValue).IsAssignableFrom(t)).IsFalse();
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="SomeIpTpLayer"/> is a fragmentable payload layer.</summary>
    [Test]
    public async Task SomeIpTpLayerIsFragmentablePayloadLayer()
    {
        Type t = typeof(SomeIpTpLayer);
        await _AssertImplements<IPayloadLayer>(t);
        await _AssertImplements<IFragmentable>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="SocketCanLayer"/> is a root layer.</summary>
    [Test]
    public async Task SocketCanLayerIsRoot()
    {
        Type t = typeof(SocketCanLayer);
        await _AssertImplements<IRootLayer>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="SocketCanFdLayer"/> is a root layer.</summary>
    [Test]
    public async Task SocketCanFdLayerIsRoot()
    {
        Type t = typeof(SocketCanFdLayer);
        await _AssertImplements<IRootLayer>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="SocketCanXlLayer"/> is a root layer.</summary>
    [Test]
    public async Task SocketCanXlLayerIsRoot()
    {
        Type t = typeof(SocketCanXlLayer);
        await _AssertImplements<IRootLayer>(t);
        await _AssertNoSlotInterfaces(t);
    }

    #endregion

    #region Stateful layers

    /// <summary>
    /// <see cref="IPv4LayerWithAutoIpId"/> carries the capabilities of <see cref="IPv4Layer"/> as a stateful root
    /// layer.
    /// </summary>
    [Test]
    public async Task IPv4LayerWithAutoIpIdIsStatefulRootInIpNextProtocolNamespace()
    {
        Type t = typeof(IPv4LayerWithAutoIpId);
        await _AssertImplements<IRootLayer>(t);
        await _AssertImplements<IStatefulLayer>(t);
        await _AssertImplements<ILinkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertImplements<IProvidesPseudoHeader>(t);
        await _AssertImplements<IFragmentable>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary><see cref="TcpLayerWithAutoSequence"/> is a stateful network child that requires a
    /// pseudo-header.</summary>
    [Test]
    public async Task TcpLayerWithAutoSequenceIsStatefulIpNextProtocolConsumer()
    {
        Type t = typeof(TcpLayerWithAutoSequence);
        await _AssertImplements<IStatefulLayer>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IRequiresPseudoHeader>(t);
        await _AssertNoSlotInterfaces(t);
    }

    /// <summary>
    /// <see cref="IPv6FragmentExtensionLayerWithAutoId"/> is a stateful, fragmentable IPv6 extension that chains
    /// network
    /// children.
    /// </summary>
    [Test]
    public async Task IPv6FragmentExtensionLayerWithAutoIdIsStatefulFragmentableExtension()
    {
        Type t = typeof(IPv6FragmentExtensionLayerWithAutoId);
        await _AssertImplements<IIPv6ExtensionLayer>(t);
        await _AssertImplements<IStatefulLayer>(t);
        await _AssertImplements<IFragmentable>(t);
        await _AssertImplements<INetworkChild>(t);
        await _AssertImplements<IAcceptsNetworkChild>(t);
        await _AssertNoSlotInterfaces(t);
    }

    #endregion
}
