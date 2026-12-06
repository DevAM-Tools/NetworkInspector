// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols;

/// <summary>
/// Extension methods for registering all standard protocols with a <see cref="IStackBuilder"/>.
/// </summary>
public static class ProtocolRegistration
{
    /// <summary>
    /// Registers the lean protocol set for profiling: Frame, Ethernet, IPv4, IPv6, UDP, and TCP, in this order. No TCP
    /// heuristics, no stream reassembly configurations, no application protocols.
    /// </summary>
    /// <param name="builder">The stack builder to register protocols with.</param>
    /// <returns>An empty warning list: none of these protocols reads an external configuration.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is
    /// <see langword="null"/>.</exception>
    public static IReadOnlyList<SettingsLoadWarning> RegisterFairProfilingProtocols(this IStackBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Eagerly initialize display tables so the timed phase never pays first-use cost.
        DisplayTables.EnsureInitialized();

        // Each protocol is registered and then has its fields registered right away. The dispatch tables are wired by
        // the [RegisterAtTable] / [UsesTable] attributes (see RegisterStandardProtocols). Protocols that are not
        // registered here (VLAN, ICMP, ARP, ...) are not part of this lean set and are therefore not dissected.
        FrameProtocol frame = new();
        ProtocolId frameId = builder.RegisterProtocol(frame);
        frame.RegisterFields(builder, frameId);

        EthernetProtocol ethernet = new();
        ProtocolId ethId = builder.RegisterProtocol(ethernet);
        ethernet.RegisterFields(builder, ethId);

        IPv4Protocol ipv4 = new();
        ProtocolId ipv4Id = builder.RegisterProtocol(ipv4);
        ipv4.RegisterFields(builder, ipv4Id);

        IPv6Protocol ipv6 = new();
        ProtocolId ipv6Id = builder.RegisterProtocol(ipv6);
        ipv6.RegisterFields(builder, ipv6Id);

        UdpProtocol udp = new();
        ProtocolId udpId = builder.RegisterProtocol(udp);
        udp.RegisterFields(builder, udpId);

        TcpProtocol tcp = new();
        ProtocolId tcpId = builder.RegisterProtocol(tcp);
        tcp.RegisterFields(builder, tcpId);

        return [];
    }

    /// <summary>
    /// Registers all standard protocols and wires up dispatch tables.
    /// </summary>
    /// <param name="builder">The stack builder to register protocols with.</param>
    /// <remarks>
    /// <para>Registered protocols (in registration order):</para>
    /// <list type="bullet">
    ///   <item><b>Meta / link:</b> Frame, Ethernet, VLAN (802.1Q), LLC/SNAP, Linux SLL, Linux SLL2.</item>
    ///   <item>
    ///     <b>Network:</b> IPv4 (options + fragmentation), IPv6 (extension headers + fragmentation), ARP, ICMPv4,
    ///     ICMPv6.
    ///   </item>
    ///   <item>
    ///     <b>Transport:</b> TCP (options, stateful analysis, heuristic detection, stream reassembly for DNS-over-TCP
    ///     and HTTP/1), UDP.
    ///   </item>
    ///   <item>
    ///     <b>Application:</b> DNS, DHCPv4, DHCPv6, TLS, DTLS, HTTP/1.x, HTTP/2 (HPACK), WebSocket, SOME/IP, JSON,
    ///     Text.
    ///   </item>
    ///   <item><b>Automotive:</b> CAN (classic / FD / XL), FlexRay, LIN, PDU Transport,
    ///   Signal messages (<see cref="SignalMessage.SignalMessageRegistration"/>).</item>
    ///   <item><b>Fallback:</b> Data (raw bytes when no specific dissector applies).</item>
    /// </list>
    /// <para>Two ordering constraints are explicit in the code: HTTP/1.x before WebSocket (HTTP owns the
    /// <c>http.upgrade</c> table WebSocket attaches to), and the TCP heuristic and reassembly setup at the end, which
    /// needs the protocol ids of its targets.</para>
    /// <para>The frame protocol is auto-discovered by name "frame" during
    /// <see cref="StackBuilder.Build"/> and stored on the stack's <c>FrameProtocolId</c> property.</para>
    /// <para>Dispatch graph (high level):
    /// PacketProtocol → Frame (<c>frame.link_type</c>) → {Ethernet | SLL | SLL2 | CAN | FlexRay | LIN}
    /// → Ethernet (<c>eth.type</c>) → {IPv4 | IPv6 | ARP | VLAN | LLC}
    /// → IPv4/IPv6 (<c>ip.proto</c>) → {TCP | UDP | ICMP | ICMPv6 | …}
    /// → UDP (<c>udp.port</c>) → {DNS | DHCPv4 | DHCPv6 | DTLS | SOME/IP | …}
    /// → TCP (<c>tcp.port</c> + heuristics) → {TLS | HTTP/1.x | HTTP/2 | WebSocket | DNS-over-TCP | …}.</para>
    /// <para>Dispatch table wiring is handled automatically via <c>[RegisterAtTable]</c> and
    /// <c>[UsesTable]</c> attributes — no manual registration needed.</para>
    /// <para>
    /// PDU Transport and Signal Message JSON issues are returned as
    /// <see cref="SettingsLoadWarning"/> entries. Inspect the list; this method does not
    /// discard them. Settings/profile files may be empty. Additional JSON can be loaded
    /// afterwards via stream/object overloads on
    /// <see cref="PduTransport.PduTransportRegistration"/> and
    /// <see cref="SignalMessage.SignalMessageRegistration"/> (merged, not replacing).
    /// </para>
    /// </remarks>
    /// <returns>
    /// Warnings from PDU Transport (config load, field-size clamps), Signal Message
    /// (config load, compile skips, registration skips) and SOME/IP (settings, config load, compile
    /// skips, port bindings). Empty when all succeed with no external config.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is
    /// <see langword="null"/>.</exception>
    public static IReadOnlyList<SettingsLoadWarning> RegisterStandardProtocols(this IStackBuilder builder)
    {
        // A null builder would fail deep inside the first RegisterProtocol call with an unrelated stack trace;
        // fail at the entry with the parameter name instead (same as RegisterFairProfilingProtocols).
        ArgumentNullException.ThrowIfNull(builder);

        // Eagerly initialize all display text lookup tables so the cost is paid
        // during setup, not during the first packet parse in the timed phase.
        DisplayTables.EnsureInitialized();

        // Collects the warnings of the registrations that read external JSON (PDU Transport, Signal Message); they
        // are returned, never discarded, so the host decides how to surface a bad configuration file.
        List<SettingsLoadWarning> warnings = [];

        // Frame — entry point, owns the frame.link_type dispatch table
        // Auto-discovered by name FrameProtocol.ProtocolName during Build()
        FrameProtocol frame = new();
        ProtocolId frameId = builder.RegisterProtocol(frame);
        frame.RegisterFields(builder, frameId);

        // Ethernet — auto-registered at frame.link_type = 1, owns the eth.type dispatch table
        EthernetProtocol ethernet = new();
        ProtocolId ethId = builder.RegisterProtocol(ethernet);
        ethernet.RegisterFields(builder, ethId);

        // VLAN (802.1Q) — auto-registered at eth.type = 0x8100, 0x88A8
        VlanProtocol vlan = new();
        ProtocolId vlanId = builder.RegisterProtocol(vlan);
        vlan.RegisterFields(builder, vlanId);

        // IPv4 — auto-registered at eth.type = 0x0800, owns ip.proto dispatch table
        IPv4Protocol ipv4 = new();
        ProtocolId ipv4Id = builder.RegisterProtocol(ipv4);
        ipv4.RegisterFields(builder, ipv4Id);

        // IPv6 — auto-registered at eth.type = 0x86DD, auto-resolves ip.proto table
        IPv6Protocol ipv6 = new();
        ProtocolId ipv6Id = builder.RegisterProtocol(ipv6);
        ipv6.RegisterFields(builder, ipv6Id);

        // UDP — auto-registered at ip.proto = 17
        UdpProtocol udp = new();
        ProtocolId udpId = builder.RegisterProtocol(udp);
        udp.RegisterFields(builder, udpId);

        // ARP — auto-registered at eth.type = 0x0806
        ArpProtocol arp = new();
        ProtocolId arpId = builder.RegisterProtocol(arp);
        arp.RegisterFields(builder, arpId);

        // ICMP — auto-registered at ip.proto = 1
        IcmpProtocol icmp = new();
        ProtocolId icmpId = builder.RegisterProtocol(icmp);
        icmp.RegisterFields(builder, icmpId);

        // ICMPv6 — auto-registered at ip.proto = 58
        Icmpv6Protocol icmpv6 = new();
        ProtocolId icmpv6Id = builder.RegisterProtocol(icmpv6);
        icmpv6.RegisterFields(builder, icmpv6Id);

        // TCP — auto-registered at ip.proto = 6
        TcpProtocol tcp = new();
        ProtocolId tcpId = builder.RegisterProtocol(tcp);
        tcp.RegisterFields(builder, tcpId);

        // SLL v1 — auto-registered at frame.link_type = 113
        SllProtocol sll = new();
        ProtocolId sllId = builder.RegisterProtocol(sll);
        sll.RegisterFields(builder, sllId);

        // SLL v2 — auto-registered at frame.link_type = 276
        Sll2Protocol sll2 = new();
        ProtocolId sll2Id = builder.RegisterProtocol(sll2);
        sll2.RegisterFields(builder, sll2Id);

        // LLC — auto-registered at eth.ieee8023 = 1 (catch-all for IEEE 802.3 frames)
        LlcProtocol llc = new();
        ProtocolId llcId = builder.RegisterProtocol(llc);
        llc.RegisterFields(builder, llcId);

        // DNS — auto-registered at udp.port = 53 and tcp.port = 53
        DnsProtocol dns = new();
        ProtocolId dnsId = builder.RegisterProtocol(dns);
        dns.RegisterFields(builder, dnsId);

        // DHCPv4 — auto-registered at udp.port = 67 (server) and udp.port = 68 (client)
        DhcpProtocol dhcp = new();
        ProtocolId dhcpId = builder.RegisterProtocol(dhcp);
        dhcp.RegisterFields(builder, dhcpId);

        // DHCPv6 — auto-registered at udp.port = 546 (client) and udp.port = 547 (server)
        Dhcpv6Protocol dhcpv6 = new();
        ProtocolId dhcpv6Id = builder.RegisterProtocol(dhcpv6);
        dhcpv6.RegisterFields(builder, dhcpv6Id);

        // TLS — auto-registered at tcp.port = 443
        TlsProtocol tls = new();
        ProtocolId tlsId = builder.RegisterProtocol(tls);
        tls.RegisterFields(builder, tlsId);

        // DTLS — auto-registered at udp.port = 443
        DtlsProtocol dtls = new();
        ProtocolId dtlsId = builder.RegisterProtocol(dtls);
        dtls.RegisterFields(builder, dtlsId);

        // CAN (classic, FD, and XL) — registered once at frame.link_type = 227 (SocketCAN).
        // CAN XL frames are identified at parse time by the XLF flag (0x80) at byte offset 4
        // and handled by the same CanProtocol instance, so no separate registration is needed.
        CanProtocol can = new();
        ProtocolId canId = builder.RegisterProtocol(can);
        can.RegisterFields(builder, canId);

        // FlexRay — auto-registered at frame.link_type = 210 (DLT_FLEXRAY)
        FlexRayProtocol flexray = new();
        ProtocolId flexrayId = builder.RegisterProtocol(flexray);
        flexray.RegisterFields(builder, flexrayId);

        // LIN — auto-registered at frame.link_type = 212 (DLT_LIN)
        LinProtocol lin = new();
        ProtocolId linId = builder.RegisterProtocol(lin);
        lin.RegisterFields(builder, linId);

        // HTTP/1.x — auto-registered at tcp.port = 80, 8080
        // Owns http.upgrade dispatch table for Upgrade-based protocol switching (WebSocket)
        // Must be registered before WebSocket so the http.upgrade table exists.
        HttpProtocol http = new();
        ProtocolId httpId = builder.RegisterProtocol(http);
        http.RegisterFields(builder, httpId);

        // HTTP/2 — auto-registered at tcp.port = 8443
        Http2Protocol http2 = new();
        ProtocolId http2Id = builder.RegisterProtocol(http2);
        http2.RegisterFields(builder, http2Id);

        // WebSocket — auto-registered at http.upgrade = "websocket"
        WebSocketProtocol ws = new();
        ProtocolId wsId = builder.RegisterProtocol(ws);
        ws.RegisterFields(builder, wsId);

        // Data — trivial fallback dissector for raw binary payloads (no table registration)
        DataProtocol data = new();
        ProtocolId dataId = builder.RegisterProtocol(data);
        data.RegisterFields(builder, dataId);

        // Text — line-based text display protocol (no table registration)
        TextProtocol text = new();
        ProtocolId textId = builder.RegisterProtocol(text);
        text.RegisterFields(builder, textId);

        // JSON — recursive JSON tree parser (no table registration)
        JsonProtocol json = new();
        ProtocolId jsonId = builder.RegisterProtocol(json);
        json.RegisterFields(builder, jsonId);

        // PDU Transport — concatenated PDU framing with config-based names
        PduTransportRegistration.Register(builder, warnings);

        // Signal messages — JSON-driven per-message protocols (no meta loader protocol)
        warnings.AddRange(SignalMessageRegistration.Register(builder));

        #region UDP Heuristic Protocol Detection
        // The table UDP tries after no port parser consumed the payload. It is registered empty: parsers that detect
        // their
        // protocol from the content add themselves (the SOME/IP parser does so when it is registered). UDP finds the
        // table by
        // its name when the stack starts, so the registration order relative to the parsers does not matter.
        _ = builder.RegisterHeuristicProtocolTable(
            udpId, UdpProtocol.HeuristicTableName, "UDP Heuristic",
            "Content-based application protocol detection for UDP payload");

        #endregion

        #region TCP Heuristic Protocol Detection
        // Register the heuristic table on TCP and wire up content-based parsers.
        // This must come after all target protocols (HTTP, TLS, HTTP/2) are registered
        // so their ProtocolIds are available for the heuristic parsers. TCP finds the table by
        // its name when the stack starts.
        HeuristicProtocolTableId tcpHeuristicTableId = builder.RegisterHeuristicProtocolTable(
            tcpId, TcpProtocol.HeuristicTableName, "TCP Heuristic",
            "Content-based application protocol detection for TCP payload");

        builder.RegisterHeuristicParser(tcpHeuristicTableId, new HttpHeuristicParser(httpId));
        builder.RegisterHeuristicParser(tcpHeuristicTableId, new TlsHeuristicParser(tlsId));
        builder.RegisterHeuristicParser(tcpHeuristicTableId, new Http2HeuristicParser(http2Id));

        // SOME/IP registers its ports, its TCP framing and its content-based detection here, after both heuristic
        // tables exist, so
        // that its parser comes last in both of them (the detection of a plausible header is the weakest evidence of
        // the
        // parsers and must not shadow HTTP, TLS or HTTP/2). The registration returns every warning of the
        // configuration.
        warnings.AddRange(SomeIpRegistration.Register(builder));

        #endregion

        #region TCP Stream Reassembly Configurations
        // Protocol-local deployment settings complement Core's optional cross-protocol ceilings.
        foreach (LimitDefinition limit in StreamProtocolLimits.All)
        {
            SettingRegistrationResult registered = builder.SettingsRegistrar.RegisterLimit(limit, SettingActivation
                .SessionReset);
            if (registered.Warning is { } warning)
            {
                warnings.Add(warning);
            }
        }

        // DNS carries a 16-bit payload length excluding the two prefix bytes. A full wire unit can use
        // 65,537 bytes; the generic buffer fallback is 1 MiB. Configured global ceilings can tighten either.
        builder.RegisterStreamReassemblyConfig(dnsId, new StreamReassemblyConfig
        {
            WirePduMaximum = ushort.MaxValue + 2,
            BoundaryDetector = new LengthPrefixDetector(
                lengthOffset: 0,
                lengthSize: 2,
                bigEndian: true,
                lengthIncludesHeader: false,
                headerSize: 2),
        });

        // HTTP/1 bodies may span multiple TCP segments. Retain the historical 16 MiB protocol defaults.
        builder.RegisterStreamReassemblyConfig(httpId, new StreamReassemblyConfig
        {
            BoundaryDetector = new Http1MessageDetector(),
            ProtocolPduLimit = builder.Settings.GetLiveLimit(StreamProtocolLimits.HttpMessage.Key),
            ProtocolBufferLimit = builder.Settings.GetLiveLimit(StreamProtocolLimits.HttpBuffer.Key),
        });

        // A TLS framing unit can span records. The per-protocol message and buffer budgets are independent.
        builder.RegisterStreamReassemblyConfig(tlsId, new StreamReassemblyConfig
        {
            BoundaryDetector = new TlsRecordDetector(),
            ProtocolPduLimit = builder.Settings.GetLiveLimit(StreamProtocolLimits.TlsMessage.Key),
            ProtocolBufferLimit = builder.Settings.GetLiveLimit(StreamProtocolLimits.TlsBuffer.Key),
        });

        // HTTP/2 encodes its payload length in 24 bits. Local and global memory policy can further constrain a
        // direction.
        builder.RegisterStreamReassemblyConfig(http2Id, new StreamReassemblyConfig
        {
            BoundaryDetector = new Http2FrameDetector(),
            WirePduMaximum = Http2FrameHeader.Size + Http2FrameDetector.AbsoluteMaxFrameSize,
            ProtocolBufferLimit = builder.Settings.GetLiveLimit(StreamProtocolLimits.Http2Buffer.Key),
        });
        #endregion

        return warnings;
    }
}
