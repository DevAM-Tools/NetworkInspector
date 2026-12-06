// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests.Infrastructure.TsharkUat;

/// <summary>
/// Emits the minimal Tshark CSV UAT triple (PDU-Transport identifiers + extended port config,
/// Signal Message identifiers + signal list + binding) so <c>tshark -C &lt;profile&gt;</c>
/// dissects the same frames that Network Inspector parses from JSON + UDP dispatch.
/// </summary>
/// <remarks>
/// Supports only non-multiplexed Signal Message layouts whose static signals are contiguous in
/// positional order (matching the Tshark sequential deserializer). Multiplexed layouts throw
/// explicitly so tests do not silently diverge.
/// </remarks>
internal static class TsharkPduTransportSignalMessageUatProfile
{
    /// <summary>Tshark sentinel for &quot;any&quot; UDP/TCP port in extended config
    /// (<c>packet-pdu-transport.c</c>).</summary>
    internal const int TsharkUdpPortAny65536 = 65536;

    /// <summary>
    /// Builds the per-run profile folder <c>profiles/&lt;runId&gt;/</c> below the configuration directory and returns
    /// that profile folder.
    /// </summary>
    internal static string CreateProfileDirectoryUnderEphemeralPersonalDir(string personalRoot, string runId)
    {
        string profilesDir = Path.Combine(personalRoot, "profiles");
        string dir = Path.Combine(profilesDir, runId);
        _ = Directory.CreateDirectory(dir);

        TsharkProfilePreferences.MergeIntoProfilePreferences(dir);
        return dir;
    }

    /// <summary>Writes PDU-Transport identifier + UDP extended-config UAT tables only.</summary>
    internal static void EmitPduTransportUdpDescriptors(
        string profileDirectory,
        ushort udpDestinationPort,
        PduTransportConfigFb pduTransport)
    {
        int idBits = pduTransport.IdFieldSize * 8;
        int lengthBits = pduTransport.LengthFieldSize * 8;
        _WritePduTransportIdentifiers(profileDirectory, pduTransport);
        _WritePduTransportExtendedConfig(profileDirectory, udpDestinationPort, idBits, lengthBits);
    }

    /// <summary>
    /// Writes PDU-Transport and Signal Message CSV tables consumed by Tshark preference UATs.
    /// </summary>
    /// <param name="profileDirectory">Path to one profile (<c>.../profiles/&lt;runId&gt;/</c>).</param>
    /// <param name="udpDestinationPort">UDP destination port used for <c>PDU_Transport_extended_config</c>.</param>
    /// <param name="pduTransport">FrameBuilder single source of truth for field sizes and ID→name rows.</param>
    /// <param name="pduTransportWireId">PDU identifier that appears in the on-the-wire header for the tested
    /// frame.</param>
    /// <param name="signalLayout">Structured layout mirrored into <c>Signal_PDU_*</c> tables.</param>
    internal static void EmitPduTransportOverUdpWithSignalMessage(
        string profileDirectory,
        ushort udpDestinationPort,
        PduTransportConfigFb pduTransport,
        uint pduTransportWireId,
        SignalMessageLayout signalLayout)
    {
        ArgumentNullException.ThrowIfNull(signalLayout);
        if (signalLayout.Mux is not null ||
            !(signalLayout.MuxGroups.IsDefault || signalLayout.MuxGroups.Length == 0))
        {
            throw new NotSupportedException(
                "Sequential Tshark Signal Message UAT parity does not multiplex; use raw Signal-Pdu UDP tests.");
        }

        EmitPduTransportUdpDescriptors(profileDirectory, udpDestinationPort, pduTransport);
        _WriteSignalMessageIdentifiers(profileDirectory, signalLayout);
        _WriteSignalMessageSignalList(profileDirectory, signalLayout);
        _WriteSignalMessageBindingPduTransport(profileDirectory, pduTransportWireId, signalLayout.PduId);
    }

    private static void _WritePduTransportIdentifiers(string profileDirectory, PduTransportConfigFb cfg)
    {
        StringBuilder sb = new();
        foreach (PduEntry entry in cfg.Pdus)
        {
            _ = sb.Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Hex32Upper(entry.PduId)))
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(entry.Name))
                .AppendLine();
        }

        string path = Path.Combine(profileDirectory, TsharkPduTransportFilenames.Identifiers + TsharkCsvUat.Filesuffix);
        File.WriteAllText(path, sb.ToString(), _TsharkUtf8NoBom());
    }

    private static void _WritePduTransportExtendedConfig(
        string profileDirectory,
        ushort udpDestinationPort,
        int idFieldBits,
        int lengthFieldBits)
    {
        string path = Path.Combine(profileDirectory, TsharkPduTransportFilenames.ExtendedConfig + TsharkCsvUat
            .Filesuffix);

        /*
         Row order per Tshark <c>pdu_transport_ext_cfg_uat_fields</c>:
         tcp, source_port, destination_port, size_of_id_field (bits), size_of_length_field (bits), default_id (hex).
        */
        string line = string.Join(
            ',',
            TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(false)),
            TsharkCsvUat.UatQuoted(TsharkUdpPortAny65536),
            TsharkCsvUat.UatQuoted(udpDestinationPort),
            TsharkCsvUat.UatQuoted(idFieldBits),
            TsharkCsvUat.UatQuoted(lengthFieldBits),
            TsharkCsvUat.UatQuoted(TsharkCsvUat.Hex32Upper(0)));

        File.WriteAllText(path, line + Environment.NewLine, _TsharkUtf8NoBom());
    }

    private static void _WriteSignalMessageIdentifiers(string profileDirectory, SignalMessageLayout layout)
    {
        string path = Path.Combine(profileDirectory, TsharkSignalMessageFilenames.Identifiers + TsharkCsvUat
            .Filesuffix);
        string line =
            Invariant(
                $"{TsharkCsvUat.UatQuoted(TsharkCsvUat.Hex32Upper(layout.PduId))},"
                + $"{TsharkCsvUat.UatQuoted(layout.Name)}");
        File.WriteAllText(path, line + Environment.NewLine, _TsharkUtf8NoBom());
    }

    private static void _WriteSignalMessageSignalList(string profileDirectory, SignalMessageLayout layout)
    {
        ImmutableArray<SignalSpec> sigs = layout.Signals;
        int n = sigs.Length;
        StringBuilder sb = new();

        for (int pos = 0; pos < n; pos++)
        {
            SignalSpec s = sigs[pos];
            string filter = ProtoFilterSanitizer.FilterToken(s.Name);
            // The dissector names the three value encodings uint, int, and float (IEEE 754 for 32 and 64 bits).
            string dataType = s.ValueEncoding switch
            {
                SignalValueEncoding.Signed => "int",
                SignalValueEncoding.Float => "float",
                _ => "uint",
            };

            int bitLen = s.BitLength;
            // 17-column UAT row layout (must match packet-signal-pdu.c spdu_signal_list_uat_fields):
            //  1: id (Signal Message ID hex)
            //  2: num_of_params (number of signals dec)
            //  3: pos (0-based position dec)
            //  4: name (signal name string)
            //  5: filter_string (lower-case filter token)
            //  6: data_type (uint | int | float, from SignalSpec.ValueEncoding)
            //  7: big_endian (true | false)
            //  8: bitlength_base_type (original type width dec)
            //  9: bitlength_encoded_type (wire width dec)
            // 10: scaler (double)
            // 11: offset (double)
            // 12: multiplexer (true | false)
            // 13: multiplex_value_only (signed dec, -1 = all)
            // 14: hidden (true | false)
            // 15: aggregate_sum (true | false)
            // 16: aggregate_avg (true | false)
            // 17: aggregate_int (true | false)
            sb.Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Hex32Upper(layout.PduId)))     //  1: id
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(n))                                           //  2: num_of_params
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(pos))                                         //  3: pos
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(s.Name))                                      //  4: name
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(filter))                                      //  5: filter_string
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(dataType))                                    //  6: data_type
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(s.Endian == SignalEndian.Big))) //  7: big_endian
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(bitLen))                                      //  8: bitlength_base_type
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(
                    bitLen))                                      //  9: bitlength_encoded_type
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.CsvDouble(s.Factor)))         // 10: scaler
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.CsvDouble(s.Offset)))         // 11: offset
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(false)))                 // 12: multiplexer
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(-1))                                          // 13: multiplex_value_only
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(false)))                 // 14: hidden
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(false)))                 // 15: aggregate_sum
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(false)))                 // 16: aggregate_avg
                .Append(',')
                .Append(TsharkCsvUat.UatQuoted(TsharkCsvUat.Bool(false)))                 // 17: aggregate_int
                .AppendLine();
        }

        string path = Path.Combine(profileDirectory, TsharkSignalMessageFilenames.SignalList + TsharkCsvUat.Filesuffix);
        File.WriteAllText(path, sb.ToString(), _TsharkUtf8NoBom());
    }

    private static void _WriteSignalMessageBindingPduTransport(
        string profileDirectory,
        uint pduTransportWireId,
        uint signalPduMessageId)
    {
        string path = Path.Combine(profileDirectory, TsharkSignalMessageFilenames.BindingPduTransport + TsharkCsvUat
            .Filesuffix);
        string line = string.Join(
            ',',
            TsharkCsvUat.UatQuoted(TsharkCsvUat.Hex32Upper(pduTransportWireId)),
            TsharkCsvUat.UatQuoted(TsharkCsvUat.Hex32Upper(signalPduMessageId)));
        File.WriteAllText(path, line + Environment.NewLine, _TsharkUtf8NoBom());
    }

    private static UTF8Encoding _TsharkUtf8NoBom() =>
        new(encoderShouldEmitUTF8Identifier: false);

    private static class ProtoFilterSanitizer
    {
        internal static string FilterToken(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "sig";
            }

            StringBuilder sb = new(name.Length);
            bool first = true;
            foreach (char c in name)
            {
                if (char.IsLetter(c))
                {
                    _ = sb.Append(char.ToLowerInvariant(c));
                    first = false;
                }
                else if (char.IsDigit(c))
                {
                    if (first)
                    {
                        _ = sb.Append('s');
                    }

                    _ = sb.Append(c);
                    first = false;
                }
                else if (c is '_' && !first)
                {
                    _ = sb.Append('_');
                }
                else
                {
                    _ = sb.Append('_');
                    first = false;
                }
            }

            if (sb.Length == 0)
            {
                return "sig";
            }

            return sb.ToString();
        }
    }
}
