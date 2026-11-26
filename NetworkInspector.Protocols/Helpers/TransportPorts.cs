// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Protocols.Helpers;

/// <summary>The innermost transport during synchronous dispatch. Each producer restores the enclosing publication on exit.</summary>
internal readonly record struct TransportPorts(Packet? Owner, PacketId Id, byte Protocol, ushort Source, ushort Destination)
{
    [ThreadStatic]
    internal static TransportPorts Current;

    internal static bool TryGet(PacketId id, byte protocol, out ushort source, out ushort destination)
    {
        source = Current.Source;
        destination = Current.Destination;
        return Current.Id == id && Current.Protocol == protocol;
    }
}
