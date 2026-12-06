// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder;

/// <summary>
/// Capability: the layer has a protocol-type value in its primary namespace
/// (<see cref="ProtocolType"/>): the EtherType for a layer that lives over a link layer,
/// the IP protocol number for a layer that lives inside IP.
/// </summary>
/// <remarks>
/// The write walk does not read this value: it patches the outer
/// <see cref="IConsumesNextProtocolValue"/> with <see cref="ILinkChild.EtherType"/> or
/// <see cref="INetworkChild.IpProtocol"/>, whichever matches the outer layer's
/// <see cref="IConsumesNextProtocolValue.ConsumedNamespace"/>.  An IPv4 layer therefore reports
/// 0x0800 here but gets protocol 4 inside an IP tunnel.
/// </remarks>
public interface IProvidesProtocolType : IProtocolLayer
{
    /// <summary>
    /// Protocol-type value in the layer's primary namespace (e.g. 0x0800 for IPv4, 6 for TCP).
    /// </summary>
    ushort ProtocolType
    {
        get;
    }
}
