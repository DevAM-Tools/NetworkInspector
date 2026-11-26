// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Protocols.Tcp;

/// <summary>
/// The source and destination port of the TCP segment being parsed on this thread.
/// <para>
/// TCP hands a payload to its application protocol in several ways: through the port table, through a cache of ports with one owner,
/// as a framed message of a reassembled stream, or through the heuristic table. Most of them reach the protocol without a dispatch
/// key, so the protocol cannot tell from its parse context whether it was reached through a port it is bound to or through content
/// detection. <see cref="TcpProtocol"/> publishes the ports here before it dispatches (and again when it replays a recorded
/// dispatch); an application protocol that decides by port reads them on the same thread during the same call. It is the TCP
/// counterpart of <see cref="UdpPortCache"/>.
/// </para>
/// <para>
/// <b>Thread-safety:</b> the values are <see cref="ThreadStaticAttribute"/>, so every thread sees only its own. The packet id guards
/// against a stale entry left by an earlier packet on the same thread: the reader passes the id it is parsing and never receives
/// the ports of another packet. A lock or a shared table was rejected: the data is needed only on the thread that publishes it, and
/// a shared structure would cost every segment a synchronization for nothing. Residual risk: a segment nested inside another
/// segment of the same packet (a tunnel) withdraws the outer publication when its own dispatch ends, so a later payload dispatch of
/// the outer segment would find no ports and decide as a unit without a known port.
/// </para>
/// </summary>
internal static class TcpPortCache
{
    internal static bool TryGet(PacketId id, out ushort source, out ushort destination) =>
        TransportPorts.TryGet(id, 6, out source, out destination);
}
