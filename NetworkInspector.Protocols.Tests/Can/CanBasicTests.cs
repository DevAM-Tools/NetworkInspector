// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests;

/// <summary>
/// CAN classic and CAN FD happy-path tests via the SocketCAN link-type.
/// Frames are built with the production <see cref="FrameStack"/> API so the
/// tests exercise the same code path used by user-facing builders.
/// </summary>
internal sealed class CanBasicTests
{
    private static byte[] _BuildClassic(uint canId, ReadOnlySpan<byte> data, bool extended = false, bool rtr = false)
    {
        SocketCanLayer can = new(canId, data, extended: extended, remoteTransmissionRequest: rtr);
        return FrameStack.Start(can).CreateWithFixedValues().EmitFrame(ReadOnlySpan<byte>.Empty);
    }

    private static byte[] _BuildFd(uint canId, ReadOnlySpan<byte> data, bool brs = false, bool esi = false)
    {
        SocketCanFdLayer canFd = new(canId, data, brs: brs, errorStateIndicator: esi);
        return FrameStack.Start(canFd).CreateWithFixedValues().EmitFrame(ReadOnlySpan<byte>.Empty);
    }

    [Test]
    public async Task RegisterFields_NullMessageEntry_IsSkippedWithWarning()
    {
        string directory = Path.Combine(TestRunTemp.Root, Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        try
        {
            string configPath = Path.Combine(directory, "can.json");
            await File.WriteAllTextAsync(configPath, """{"messages":[null, {"id": 291, "name": "Engine"}]}""").ConfigureAwait(false);
            using SettingsManager settings = new(directory, CoreSettingsLayout.Instance);
            settings.PreloadValue("can.config_file", "can.json");
            StackBuilder builder = new(settings, new FrameInterfaceRegistry());
            FrameProtocol frame = new();
            frame.RegisterFields(builder, builder.RegisterProtocol(frame));
            CanProtocol can = new();

            can.RegisterFields(builder, builder.RegisterProtocol(can));

            await Assert.That(can.ConfigLoadWarning).IsNotNull();
            await Assert.That(can.ConfigLoadWarning!.Value.Kind).IsEqualTo(SettingsLoadWarningKind
                .DeserializationError);
            await Assert.That(can.ConfigLoadWarning!.Value.SettingName).IsEqualTo("can.config_file");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task Parse_ClassicStandardId()
    {
        byte[] frame = _BuildClassic(0x123u, [0xDE, 0xAD, 0xBE, 0xEF]);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "can.id", 0x123).ConfigureAwait(false);
            await ProtocolTestHelper.AssertU64Field(stack, packet, "can.len", 4).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.xtd", false).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.rtr", false).ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_ClassicExtendedId()
    {
        byte[] frame = _BuildClassic(0x1ABCDEFu, [], extended: true);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "can.id", 0x1ABCDEF).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.xtd", true).ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_RemoteTransmissionRequest()
    {
        byte[] frame = _BuildClassic(0x100u, [], rtr: true);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.rtr", true).ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_FdFrame_BrsAndEsi()
    {
        byte[] frame = _BuildFd(0x456u, new byte[16], brs: true, esi: true);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, packet, "can.id", 0x456).ConfigureAwait(false);
            await ProtocolTestHelper.AssertU64Field(stack, packet, "can.len", 16).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.fd", true).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.brs", true).ConfigureAwait(false);
            await ProtocolTestHelper.AssertBoolField(stack, packet, "can.flags.esi", true).ConfigureAwait(false);
        }
    }

    #region Flags container display text

    [Test]
    public async Task Parse_ClassicFlags_DisplayText_NoFlags()
    {
        byte[] frame = _BuildClassic(0x123u, [0xDE, 0xAD]);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertDisplayText(stack, packet, "can.flags", "[None]").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_ClassicFlags_DisplayText_Extended()
    {
        byte[] frame = _BuildClassic(0x1ABCDEFu, [], extended: true);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertDisplayText(stack, packet, "can.flags", "[XTD]").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_FdFrame_DisplayText_BrsAndEsi()
    {
        byte[] frame = _BuildFd(0x456u, new byte[8], brs: true, esi: true);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            // FD frames always have "FD" as the first token.
            await ProtocolTestHelper.AssertDisplayText(stack, packet, "can.flags", "[FD, BRS, ESI]").ConfigureAwait(false);
        }
    }

    [Test]
    public async Task Parse_FdFrame_DisplayText_NoAdditionalFlags()
    {
        byte[] frame = _BuildFd(0x100u, new byte[8]);
        (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(frame, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertDisplayText(stack, packet, "can.flags", "[FD]").ConfigureAwait(false);
        }
    }

    #endregion
    [Test]
    public async Task ClassicSocketCanKeepsTheBusDlcAndOmitsDataOnRemoteRequests()
    {
        byte[] classic = Convert.FromHexString("000002220800000F0102030405060708");
        (Stack stack, Packet data) = ProtocolTestHelper.BuildAndParse(classic, LinkType.CanSocketcan);
        using (stack)
        {
            await ProtocolTestHelper.AssertU64Field(stack, data, "can.len", 8);
            await ProtocolTestHelper.AssertU64Field(stack, data, "can.dlc", 15);
            await ProtocolTestHelper.AssertBytesField(stack, data, "can.data", classic[8..]);
        }
        byte[] remote = Convert.FromHexString("40000100080000000000000000000000");
        (Stack remoteStack, Packet request) = ProtocolTestHelper.BuildAndParse(remote, LinkType.CanSocketcan);
        using (remoteStack)
        {
            await ProtocolTestHelper.AssertU64Field(remoteStack, request, "can.len", 8);
            await ProtocolTestHelper.AssertFieldNotPresent(remoteStack, request, "can.data");
        }
    }
}
