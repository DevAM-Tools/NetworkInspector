// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Protocols.SomeIp;

/// <summary>
/// The identity of one segmented message: the key under which its segments are collected.
/// <para>
/// The six parts are what the specification says identifies a transfer plus two that keep unrelated transfers apart: the base type
/// (a segmented request and its segmented response share client and session id, and must not be mixed into one message) and the
/// interface version (two generations of a service share the rest). The message type is the <em>base</em> type, so the TP and ACK
/// flags do not split one transfer into several.
/// </para>
/// <para><b>Thread-safety:</b> immutable value type.</para>
/// </summary>
/// <param name="ServiceId">Service id of the message.</param>
/// <param name="MethodId">Method or event id of the message.</param>
/// <param name="ClientId">Client id of the request id.</param>
/// <param name="SessionId">Session id of the request id.</param>
/// <param name="BaseType">The message type with the TP and ACK flags cleared.</param>
/// <param name="InterfaceVersion">The interface version of the message.</param>
/// <param name="CaptureInterface">Capture interface on which the segments were observed.</param>
/// <param name="Flow">Directional IP and transport endpoints.</param>
internal readonly record struct SomeIpTpKey(
    ushort ServiceId,
    ushort MethodId,
    ushort ClientId,
    ushort SessionId,
    byte BaseType,
    byte InterfaceVersion,
    int CaptureInterface = 0,
    SomeIpFlow Flow = default);

internal enum SomeIpCarrier : byte
{
    Unknown,
    Tls,
    Dtls,
    Tcp = 6,
    Udp = 17
}

/// <summary>Directional transport endpoints active during synchronous SOME/IP dispatch, independent of the field tree.</summary>
internal readonly record struct SomeIpFlow(
    byte Family, SomeIpCarrier Transport, IPv6Address Source, ushort SourcePort, IPv6Address Destination, ushort DestinationPort, int Vlan = -1)
{
    internal bool HasEndpoints => Family != 0 && Transport != SomeIpCarrier.Unknown && (SourcePort != 0 || DestinationPort != 0);
    /// <summary>Returns the identity in request direction when pairing a response.</summary>
    internal SomeIpFlow Reverse() => new(Family, Transport, Destination, DestinationPort, Source, SourcePort, Vlan);

    /// <summary>Reads the innermost IP addresses and the ports published by the enclosing transport.</summary>
    internal static SomeIpFlow From(Packet packet)
    {
        byte family = 0;
        IPv6Address source = default;
        IPv6Address destination = default;
        if (ActiveIpLayer.IsIpv6 && IPv6Protocol.TryGetCachedAddresses(packet, out source, out destination))
        {
            family = 6;
        }
        else if (!ActiveIpLayer.IsIpv6 && IPv4Protocol.TryGetCachedAddresses(packet, out IPv4Address src, out IPv4Address dst))
        {
            family = 4;
            source = new IPv6Address(0, src.RawValue);
            destination = new IPv6Address(0, dst.RawValue);
        }

        TransportPorts ports = TransportPorts.Current;
        if (!ReferenceEquals(ports.Owner, packet))
        {
            ports = default;
        }
        SomeIpCarrier transport = (SomeIpCarrier)ports.Protocol;
        ushort sourcePort = ports.Source;
        ushort destinationPort = ports.Destination;
        if (PlaintextHandoff.TryGet(packet.Id, out PlaintextTransport kind, out _))
        {
            if (PlaintextHandoff.TryGetFlow(packet, out SomeIpFlow explicitFlow))
            {
                return explicitFlow;
            }
            if (transport == SomeIpCarrier.Unknown)
            {
                // A plaintext handoff without a carrying transport cannot identify the client.
                return default;
            }
            transport = kind == PlaintextTransport.Tls ? SomeIpCarrier.Tls : SomeIpCarrier.Dtls;
        }
        int vlan = VlanProtocol.TryGetLastVlan(packet, out ushort vlanId) ? vlanId : -1;
        return new SomeIpFlow(family, transport, source, sourcePort, destination, destinationPort, vlan);
    }
}
