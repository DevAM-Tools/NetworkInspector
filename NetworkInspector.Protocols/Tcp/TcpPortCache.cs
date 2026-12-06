// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tcp;

/// <summary>
/// The source and destination port of the TCP segment being parsed on this thread.
/// <para>
/// TCP hands a payload to its application protocol in several ways: through the port table, through a cache of ports
/// with one owner,
/// as a framed message of a reassembled stream, or through the heuristic table. Most of them reach the protocol without
/// a dispatch
/// key, so the protocol cannot tell from its parse context whether it was reached through a port it is bound to or
/// through content
/// detection. <see cref="TcpProtocol"/> publishes the ports in <see cref="TransportPorts.Current"/> before it
/// dispatches (and again
/// when it replays a recorded dispatch) and restores the enclosing publication afterwards; an application protocol that
/// decides by
/// port reads them on the same thread during the same call. It is the TCP counterpart of <see cref="UdpPortCache"/>.
/// </para>
/// <para>
/// <b>Thread-safety:</b> the slot is <see cref="ThreadStaticAttribute"/>, so every thread sees only its own. The packet
/// object and
/// id guard against a stale entry: the reader passes the packet it is parsing and never receives the ports of another
/// packet. A
/// lock or a shared table was rejected: the data is needed only on the thread that publishes it, and a shared structure
/// would cost
/// every segment a synchronization for nothing. Parse only: a lazy populator must not read it.
/// </para>
/// </summary>
internal static class TcpPortCache
{
    /// <summary>Reads the ports TCP published for <paramref name="packet"/>.</summary>
    /// <param name="packet">The packet the caller is parsing.</param>
    /// <param name="source">The source port when found.</param>
    /// <param name="destination">The destination port when found.</param>
    /// <returns><see langword="true"/> when TCP is the innermost transport dispatching this packet on this
    /// thread.</returns>
    internal static bool TryGet(Packet packet, out ushort source, out ushort destination) =>
        TransportPorts.TryGet(packet, 6, out source, out destination);
}
