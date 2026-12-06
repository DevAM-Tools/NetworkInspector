// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>
/// Tests <c>ni interfaces list</c> and <c>ni interfaces list --json</c> strictly in-memory via
/// <see cref="CliIo.InterfaceProbe"/> so zero host network adapters or drivers are ever opened.
/// </summary>
internal sealed class InterfacesCommandTests
{
    #region Interface listing tests

    [Test, Property("Card", "TEST-LIVE-INTERFACES-CLI")]
    public async Task InterfacesListHandlesZeroAndMultipleAdaptersSanitizesControlCharsOutputsJsonAndMapsExitCodes()
    {
        using CliSandbox sandbox = new();

        // 1. 0 interfaces: exit 0 in both text and JSON modes.
        static bool EmptyProbe(
            LiveSourceOptions _,
            [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? list,
            [NotNullWhen(false)] out LiveCaptureError? err)
        {
            list = [];
            err = null;
            return true;
        }

        CliResult emptyText = await sandbox.RunAsync(["interfaces", "list"], io => io with { InterfaceProbe = EmptyProbe });
        await Assert.That(emptyText.Exit).IsEqualTo(0);
        await Assert.That(emptyText.OutLines).IsEquivalentTo(["Interfaces: 0"], CollectionOrdering.Matching);

        CliResult emptyJson = await sandbox.RunAsync(["interfaces", "list", "--json"], io => io with { InterfaceProbe = EmptyProbe });
        await Assert.That(emptyJson.Exit).IsEqualTo(0);
        using (JsonDocument doc = JsonDocument.Parse(emptyJson.Out))
        {
            await Assert.That(doc.RootElement.GetProperty("available").GetBoolean()).IsTrue();
            await Assert.That(doc.RootElement.GetProperty("unavailableReason").ValueKind).IsEqualTo(JsonValueKind.Null);
            await Assert.That(doc.RootElement.GetProperty("interfaces").GetArrayLength()).IsEqualTo(0);
        }

        // 2. 2 interfaces including Windows NPF GUID and control-char description (\r\n\u001b[31m).
        MacAddress mac = MacAddress.FromBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]);
        IReadOnlyList<LiveInterfaceInfo> sampleAdapters =
        [
            new LiveInterfaceInfo(
                @"\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}",
                "4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F",
                "Wi-Fi",
                "Intel\r\n\u001b[31mAdapter",
                mac,
                ["192.0.2.10", "fe80::1"],
                false,
                true,
                1_000_000_000UL),
            new LiveInterfaceInfo(
                "lo",
                "lo",
                "lo",
                "Loopback",
                null,
                ["127.0.0.1"],
                true,
                true,
                null),
        ];

        bool MultiProbe(LiveSourceOptions _, [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? list,
            [NotNullWhen(false)] out LiveCaptureError? err)
        {
            list = sampleAdapters;
            err = null;
            return true;
        }

        CliResult multiText = await sandbox.RunAsync(["interfaces", "list"], io => io with { InterfaceProbe = MultiProbe });
        await Assert.That(multiText.Exit).IsEqualTo(0);
        await Assert.That(multiText.OutLines.Length).IsEqualTo(3);
        await Assert.That(multiText.OutLines[0]).IsEqualTo("Interfaces: 2");
        await Assert.That(multiText.OutLines[1]).StartsWith("4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F  Wi-Fi  Up  -  ");
        await Assert.That(multiText.OutLines[1].Contains('\u001b')).IsFalse();
        await Assert.That(multiText.OutLines[1].Contains('{') || multiText.OutLines[1].Contains('}')).IsFalse();
        await Assert.That(multiText.OutLines[2]).StartsWith("lo  lo  Up  Loopback  -  127.0.0.1  Loopback");

        CliResult multiJson = await sandbox.RunAsync(["interfaces", "list", "--json"], io => io with { InterfaceProbe = MultiProbe });
        await Assert.That(multiJson.Exit).IsEqualTo(0);
        using (JsonDocument doc = JsonDocument.Parse(multiJson.Out))
        {
            JsonElement root = doc.RootElement;
            await Assert.That(root.GetProperty("available").GetBoolean()).IsTrue();
            JsonElement items = root.GetProperty("interfaces");
            await Assert.That(items.GetArrayLength()).IsEqualTo(2);

            JsonElement first = items[0];
            await Assert.That(first.GetProperty("selector").GetString()).IsEqualTo("4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F");
            await Assert.That(first.GetProperty("deviceName").GetString()).IsEqualTo(@"\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}");
            await Assert.That(first.GetProperty("uiName").GetString()).IsEqualTo("Wi-Fi");
            await Assert.That(first.GetProperty("macAddress").GetString()).IsEqualTo("00:11:22:33:44:55");
            await Assert.That(first.GetProperty("addresses").GetArrayLength()).IsEqualTo(2);
            await Assert.That(first.GetProperty("isLoopback").GetBoolean()).IsFalse();
            await Assert.That(first.GetProperty("isUp").GetBoolean()).IsTrue();
            await Assert.That(first.GetProperty("speedBitsPerSecond").GetUInt64()).IsEqualTo(1_000_000_000UL);
        }

        // 3. Unavailable driver -> stderr error + exit 2 (and structured JSON when --json is passed).
        static bool MissingDriverProbe(
            LiveSourceOptions _,
            [NotNullWhen(true)] out IReadOnlyList<LiveInterfaceInfo>? list,
            [NotNullWhen(false)] out LiveCaptureError? err)
        {
            list = null;
            err = new LiveCaptureError(LiveCaptureErrorCode.DriverNotInstalled, "Npcap is not installed.");
            return false;
        }

        CliResult unavailText = await sandbox.RunAsync(["interfaces", "list"], io => io with { InterfaceProbe = MissingDriverProbe });
        await Assert.That(unavailText.Exit).IsEqualTo(2);
        await Assert.That(unavailText.Error).Contains("Npcap is not installed.");

        CliResult unavailJson = await sandbox.RunAsync(["interfaces", "list", "--json"], io => io with { InterfaceProbe =
            MissingDriverProbe });
        await Assert.That(unavailJson.Exit).IsEqualTo(2);
        await Assert.That(unavailJson.Error).Contains("Npcap is not installed.");
        using (JsonDocument doc = JsonDocument.Parse(unavailJson.Out))
        {
            await Assert.That(doc.RootElement.GetProperty("available").GetBoolean()).IsFalse();
            await Assert.That(doc.RootElement.GetProperty("unavailableReason").GetString()).IsEqualTo("Npcap is not installed.");
            await Assert.That(doc.RootElement.GetProperty("interfaces").GetArrayLength()).IsEqualTo(0);
        }

        // 4. Unknown flag --bogus -> exit 1.
        CliResult bogus = await sandbox.RunAsync(["interfaces", "list", "--bogus"], io => io with { InterfaceProbe = EmptyProbe });
        await Assert.That(bogus.Exit).IsEqualTo(1);
        await Assert.That(bogus.Error).Contains("--bogus");
    }

    #endregion
}
