// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests.PduTransport;

/// <summary>
/// Nested PDU-Transport → Signal Message symmetry against tshark with generated UAT profile.
/// </summary>
internal sealed class PduTransportSignalNestedTsharkTests
{
    #region Value encodings

    [Test]
    public async Task Tshark_Nested_PduTransportAndSignalMessageFieldsMatchNi()
    {
        if (TsharkAvailability.ShouldSkip())
        {
            return;
        }

        SignalMessageLayout layout = AutomotivePduBench.TwoSequentialUint16LeLayout;
        SignalMessageValueSet vals = SignalMessageValueSet.For(layout).Set("EngineRpm", 125.0).Set("Thr", 555);

        await _AssertNestedMatchesTshark(
            layout,
            vals,
            "nested",
            ("pdu_transport.id", "pdu_transport.id"),
            ("pdu_transport.length", "pdu_transport.length"),
            ("fixture_message.EngineRpm.raw", "signal_pdu.signals.enginerpm_raw")).ConfigureAwait(false);
    }

    [Test]
    public async Task Tshark_Nested_SignedAndFloatSignalsMatchNi()
    {
        if (TsharkAvailability.ShouldSkip())
        {
            return;
        }

        // Negative scaled signed value, a float32, and a big-endian float64: each decoded value must equal the
        // reference
        // dissector's. The raw children are not compared: the reference shows a signed raw value as its unsigned bit
        // pattern (65335 for -201 at 16 bits), while the signed .raw child keeps the sign by design.
        SignalMessageLayout layout = AutomotivePduBench.SignedAndFloatLayout;
        SignalMessageValueSet vals = SignalMessageValueSet.For(layout)
            .Set("Torque", -100.5)
            .Set("Pressure", 2.5)
            .Set("Angle", -12.345);

        await _AssertNestedMatchesTshark(
            layout,
            vals,
            "typed",
            ("typed_message.Torque", "signal_pdu.signals.torque"),
            ("typed_message.Pressure", "signal_pdu.signals.pressure"),
            ("typed_message.Angle", "signal_pdu.signals.angle")).ConfigureAwait(false);
    }

    #endregion

    #region Harness

    /// <summary>
    /// Encodes <paramref name="values"/> with <paramref name="layout"/> inside PDU Transport over UDP, decodes the
    /// frame with
    /// the stack (signal <c>.raw</c> children on) and with tshark (generated UAT profile of the same layout), and
    /// compares
    /// each pair of field paths.
    /// </summary>
    /// <param name="layout">The signal message; the single description both sides are configured from.</param>
    /// <param name="values">Physical values to encode.</param>
    /// <param name="profileName">Name of the generated tshark profile folder.</param>
    /// <param name="pairs">Network Inspector field path and tshark field name that must hold the same value.</param>
    private static async Task _AssertNestedMatchesTshark(
        SignalMessageLayout layout,
        SignalMessageValueSet values,
        string profileName,
        params (string Ni, string Tshark)[] pairs)
    {
        SignalMessageLayer inner = new(layout, values);

        byte[] frame = AutomotiveEthUdpFrames.EncapsulatePduTransportSignal(
            udpSrcPort: 18002,
            udpDstPort: AutomotivePduBench.UdpPduTransportDestinationPort,
            pduFb: AutomotivePduBench.PduTransportRegistry,
            pduWireId: AutomotivePduBench.PduTransportWireId,
            signalMessage: inner);

        string work = Path.Combine(TestRunTemp.Root, "ni_pt_nested_" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        _ = Directory.CreateDirectory(work);
        string pduJson = Path.Combine(work, "pdutr.json");
        string sigJson = Path.Combine(work, "signal_message.json");

        string personalRoot = Path.Combine(TestRunTemp.Root, "ni_ws_personal_nested_" + Guid.NewGuid().ToString("N", CultureInfo
            .InvariantCulture));
        _ = Directory.CreateDirectory(personalRoot);

        try
        {
            await File.WriteAllTextAsync(pduJson, PduTransportConfigBridge.SerializeJson(AutomotivePduBench
                .PduTransportRegistry))
                .ConfigureAwait(false);

            await File.WriteAllTextAsync(sigJson, SignalMessageConfigBridge.SerializeJson(layout)).ConfigureAwait(
                false);

            (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(
                frame,
                sm =>
                {
                    sm.PreloadValue("pdu_transport.config_file", pduJson);
                    sm.PreloadValue(
                        PduTransportRegistration.UdpDispatchPortsSetting,
                        SettingValue.U64Array([(ulong)AutomotivePduBench.UdpPduTransportDestinationPort]));
                    sm.PreloadValue("signal_message.config_file", sigJson);
                    sm.PreloadValue("signal_message.show_raw", true);
                });

            using (stack)
            {
                string decodeAs = Invariant(
                    $"udp.port=={AutomotivePduBench.UdpPduTransportDestinationPort.ToString(CultureInfo.InvariantCulture)},pdu_transport");

                string profileDir = TsharkPduTransportSignalMessageUatProfile
                    .CreateProfileDirectoryUnderEphemeralPersonalDir(
                    personalRoot,
                    profileName);
                TsharkPduTransportSignalMessageUatProfile.EmitPduTransportOverUdpWithSignalMessage(
                    profileDir,
                    AutomotivePduBench.UdpPduTransportDestinationPort,
                    AutomotivePduBench.PduTransportRegistry,
                    AutomotivePduBench.PduTransportWireId,
                    layout);

                await TsharkAssert.AssertEquivalentMany(
                    stack,
                    packet,
                    frame,
                    1,
                    profileDir,
                    decodeAs,
                    pairs).ConfigureAwait(false);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (Exception ex)
            {
                if (TestContext.Current?.OutputWriter is TextWriter tw)
                {
                    await tw.WriteLineAsync(Invariant($"Warning: failed to delete temp directory '{work}': {ex.Message}")).ConfigureAwait(false);
                }
            }

            try
            {
                Directory.Delete(personalRoot, recursive: true);
            }
            catch (Exception ex)
            {
                if (TestContext.Current?.OutputWriter is TextWriter tw)
                {
                    await tw.WriteLineAsync(Invariant($"Warning: failed to delete temp directory '{personalRoot}': {ex.Message}")).ConfigureAwait(false);
                }
            }
        }
    }

    #endregion
}
