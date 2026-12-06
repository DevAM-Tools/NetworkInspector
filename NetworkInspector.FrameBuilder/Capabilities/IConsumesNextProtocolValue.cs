// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer owns a “next protocol” field (Ethernet EtherType,
/// IPv4 Protocol, IPv6 NextHeader, VLAN inner EtherType, …) into which the
/// value of the inner layer can be patched once that value is known.
/// </summary>
/// <remarks>
/// <para>
/// The value flow is inner → outer: the write walk passes the inner layer's
/// <see cref="ILinkChild.EtherType"/> or <see cref="INetworkChild.IpProtocol"/>, chosen by
/// this layer's <see cref="ConsumedNamespace"/>, to <see cref="PatchNextProtocol"/>.
/// Implementations must respect any user-pinned explicit value: if the field was set
/// explicitly at construction time, <see cref="PatchNextProtocol"/> is a
/// no-op (the explicit value wins).
/// </para>
/// <para>
/// Layers implement it through <see cref="IAcceptsLinkChild"/> or
/// <see cref="IAcceptsNetworkChild"/>; those markers drive the compile-time pairing of the
/// <c>Then(...)</c> overloads.
/// </para>
/// </remarks>
/// <seealso cref="ProtocolNamespace"/>
public interface IConsumesNextProtocolValue : IProtocolLayer
{
    /// <summary>
    /// Value namespace of this layer's next-protocol field; constant per type.  The write walk
    /// patches only an inner value of this namespace.
    /// </summary>
    ProtocolNamespace ConsumedNamespace
    {
        get;
    }

    /// <summary>
    /// Patches the outer’s next-protocol field with the value supplied by
    /// the inner layer. No-op when the field was pinned to an explicit value.
    /// </summary>
    /// <param name="frame">Complete frame buffer.</param>
    /// <param name="myOffset">Offset where this layer’s header starts.</param>
    /// <param name="nextProtocol">
    /// Value of the inner layer in <see cref="ConsumedNamespace"/>; an 8-bit field uses the low byte.
    /// </param>
    void PatchNextProtocol(scoped Span<byte> frame, int myOffset, ushort nextProtocol);
}
