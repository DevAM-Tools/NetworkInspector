// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Udp;

/// <summary>
/// The source and destination port of the UDP datagram being parsed on this thread.
/// <para>
/// A parser reached through the port table receives its port as the dispatch key. A parser reached through the
/// heuristic
/// table (<c>udp.heuristic</c>) has no key, yet some of them need the ports (a parser that accepts a payload because it
/// arrived
/// on a port it learned earlier). <see cref="UdpProtocol"/> publishes the ports in <see cref="TransportPorts.Current"/>
/// before
/// it dispatches and restores the enclosing publication afterwards; the heuristic parser reads them on the same thread
/// during the
/// same call.
/// </para>
/// <para>
/// <b>Thread-safety:</b> the slot is <see cref="ThreadStaticAttribute"/>, so every thread sees only its own. The packet
/// object
/// and id guard against a stale entry: an entry of another packet on the same thread (for example another session) is
/// never
/// taken for the current packet, because the reader passes the packet it is parsing. A lock or a shared table was
/// rejected: the
/// data is needed only on the thread that publishes it, and a shared structure would cost every datagram a
/// synchronization for
/// nothing. Parse only: a lazy populator must not read it.
/// </para>
/// </summary>
internal static class UdpPortCache
{
    /// <summary>Reads the ports UDP published for <paramref name="packet"/>.</summary>
    /// <param name="packet">The packet the caller is parsing.</param>
    /// <param name="source">The source port when found.</param>
    /// <param name="destination">The destination port when found.</param>
    /// <returns><see langword="true"/> when UDP is the innermost transport dispatching this packet on this
    /// thread.</returns>
    internal static bool TryGet(Packet packet, out ushort source, out ushort destination) =>
        TransportPorts.TryGet(packet, 17, out source, out destination);
}
