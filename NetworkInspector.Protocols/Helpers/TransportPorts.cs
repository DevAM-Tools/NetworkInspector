// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>
/// The ports of the innermost transport layer (TCP or UDP) during its synchronous payload dispatch. Each producer saves
/// the
/// enclosing publication, writes its own and restores the enclosing one in a <c>finally</c>, so a nested transport sees
/// its
/// own ports and nothing survives the dispatch. Parse only: a lazy populator or a deferred text must never read it.
/// </summary>
/// <param name="Owner">The packet being parsed; a reader must pass the same object.</param>
/// <param name="Id">The id of <paramref name="Owner"/> at publication; guards a recycled packet object.</param>
/// <param name="Protocol">The IP protocol number of the transport (6 TCP, 17 UDP).</param>
/// <param name="Source">Source port.</param>
/// <param name="Destination">Destination port.</param>
/// <remarks>
/// Thread safety: <see cref="Current"/> is <see langword="[ThreadStatic]"/>; each parsing thread has its own slot, so
/// no
/// synchronization is needed. Two stacks may parse packets with the same numerical id on one thread one after the
/// other;
/// the owner check keeps them apart.
/// </remarks>
internal readonly record struct TransportPorts(Packet? Owner, PacketId Id, byte Protocol, ushort Source,
    ushort Destination)
{
    /// <summary>The publication of the innermost transport dispatching on this thread; default when none.</summary>
    [ThreadStatic]
    internal static TransportPorts Current;

    /// <summary>Reads the ports the transport <paramref name="protocol"/> published for
    /// <paramref name="packet"/>.</summary>
    /// <param name="packet">The packet the caller is parsing.</param>
    /// <param name="protocol">The IP protocol number of the transport the caller expects (6 TCP, 17 UDP).</param>
    /// <param name="source">The source port when found; otherwise the value of the current slot.</param>
    /// <param name="destination">The destination port when found; otherwise the value of the current slot.</param>
    /// <returns>
    /// <see langword="true"/> when the innermost transport dispatching on this thread is <paramref name="protocol"/>
    /// for
    /// this very packet object and parse.
    /// </returns>
    internal static bool TryGet(Packet packet, byte protocol, out ushort source, out ushort destination)
    {
        TransportPorts current = Current;
        source = current.Source;
        destination = current.Destination;
        return ReferenceEquals(current.Owner, packet) && current.Id == packet.Id && current.Protocol == protocol;
    }
}
