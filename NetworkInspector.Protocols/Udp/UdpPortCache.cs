// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Protocols.Udp;

/// <summary>
/// The source and destination port of the UDP datagram being parsed on this thread.
/// <para>
/// A parser reached through the port table receives its port as the dispatch key. A parser reached through the heuristic
/// table (<c>udp.heuristic</c>) has no key, yet some of them need the ports (a parser that accepts a payload because it arrived
/// on a port it learned earlier). <see cref="UdpProtocol"/> publishes the ports here before it dispatches; the heuristic parser
/// reads them on the same thread during the same call.
/// </para>
/// <para>
/// <b>Thread-safety:</b> the values are <see cref="ThreadStaticAttribute"/>, so every thread sees only its own. The packet id
/// guards against a stale entry: an entry left by an earlier packet on the same thread (for example another session, or a later
/// expansion of an earlier packet) is never taken for the current packet, because the reader passes the id it is parsing. A lock
/// or a shared table was rejected: the data is needed only on the thread that publishes it, and a shared structure would cost
/// every datagram a synchronization for nothing. Residual risk: a nested transport of the same packet shares the id, so a cache of
/// another transport can hold a value for the same packet; readers consult every cache they care about.
/// </para>
/// </summary>
internal static class UdpPortCache
{
    internal static void Publish(PacketId id, ushort source, ushort destination) =>
        TransportPorts.Current = new(null, id, 17, source, destination);

    internal static void Clear() => TransportPorts.Current = default;

    internal static bool TryGet(PacketId id, out ushort source, out ushort destination) =>
        TransportPorts.TryGet(id, 17, out source, out destination);
}
