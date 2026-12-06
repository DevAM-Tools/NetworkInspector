// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>CLI tests for path settings: relative resolution in <c>settings set</c>, path metadata in
/// <c>settings list --json</c>, and protocol description file declarations.</summary>
/// <remarks>Host effect: Contained (uses <see cref="CliSandbox"/>).</remarks>
[Category("Slow")]
public sealed class CliSettingPathTests
{
    [Test, Property("Card", "TEST-SETTINGS-PATH-VALUES-CLI")]
    public async Task SettingsSetResolvesRelativePathsAndRefusesControlCharactersAndDuplicates()
    {
        using CliSandbox sandbox = new();
        string expected = Path.GetFullPath("sub-plugins", sandbox.Root);

        CliResult setRelative = await sandbox.RunAsync("settings", "set", "plugins.paths", "sub-plugins",
            "--scope", "application");
        CliResult getAfter = await sandbox.RunAsync("settings", "get", "plugins.paths", "--scope", "application");
        CliResult setControl = await sandbox.RunAsync("settings", "set", "someip.config_file", "bad\tpath.json",
            "--scope", "profile");
        CliResult setRelativeAllowed = await sandbox.RunAsync("settings", "set", "someip.config_file",
            "configs/someip.json", "--scope", "profile");
        CliResult getSomeIp = await sandbox.RunAsync("settings", "get", "someip.config_file", "--scope", "profile");
        string dupJson = JsonSerializer.Serialize(new[] { expected, expected + Path.DirectorySeparatorChar });
        CliResult setDuplicate = await sandbox.RunAsync("settings", "set", "plugins.paths", dupJson,
            "--scope", "application");

        await Assert.That(setRelative.Exit).IsEqualTo(0);
        await Assert.That(getAfter.OutLines).IsEquivalentTo([JsonSerializer.Serialize(new[] { expected })],
            CollectionOrdering.Matching);
        await Assert.That(setControl.Exit).IsEqualTo(1);
        await Assert.That(setControl.Error).Contains("control character");
        await Assert.That(setRelativeAllowed.Exit).IsEqualTo(0);
        await Assert.That(getSomeIp.OutLines).IsEquivalentTo(["configs/someip.json"], CollectionOrdering.Matching);
        await Assert.That(setDuplicate.Exit).IsEqualTo(1);
        await Assert.That(setDuplicate.Error).Contains("same path");
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-READ")]
    public async Task SettingsListJsonIncludesPathMetadataForPathsAndOmitsItForOtherTypes()
    {
        using CliSandbox sandbox = new();
        CliResult list = await sandbox.RunAsync("settings", "list", "--json");

        await Assert.That(list.Exit).IsEqualTo(0);
        using JsonDocument doc = JsonDocument.Parse(list.Out);
        JsonElement someip = doc.RootElement.EnumerateArray()
            .First(static e => e.GetProperty("name").GetString() == "someip.config_file");
        JsonElement nonPath = doc.RootElement.EnumerateArray()
            .First(static e => e.GetProperty("name").GetString() == "tcp.relative_sequence_numbers");

        await Assert.That(someip.GetProperty("type").GetString()).IsEqualTo("Path");
        await Assert.That(someip.GetProperty("pathKind").GetString()).IsEqualTo("existingFile");
        await Assert.That(someip.GetProperty("pathFilters").EnumerateArray().Select(static x => x.GetString()!).ToArray())
            .IsEquivalentTo(["*.json"], CollectionOrdering.Matching);
        await Assert.That(someip.GetProperty("allowsRelativePath").GetBoolean()).IsTrue();

        await Assert.That(nonPath.TryGetProperty("pathKind", out _)).IsFalse();
        await Assert.That(nonPath.TryGetProperty("pathFilters", out _)).IsFalse();
        await Assert.That(nonPath.TryGetProperty("allowsRelativePath", out _)).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-DECLARED")]
    public async Task ProtocolDescriptionFilesAreDeclaredAsPathSettings()
    {
        using CliSandbox sandbox = new();
        CliResult list = await sandbox.RunAsync("settings", "list", "--json");

        await Assert.That(list.Exit).IsEqualTo(0);
        using JsonDocument doc = JsonDocument.Parse(list.Out);
        Dictionary<string, JsonElement> byName = doc.RootElement.EnumerateArray()
            .ToDictionary(static e => e.GetProperty("name").GetString()!, StringComparer.Ordinal);

        foreach (string key in new[]
        {
            "can.config_file",
            "pdu_transport.config_file",
            "someip.config_file",
            "signal_message.config_file",
        })
        {
            JsonElement row = byName[key];
            await Assert.That(row.GetProperty("type").GetString()).IsEqualTo("Path");
            await Assert.That(row.GetProperty("pathKind").GetString()).IsEqualTo("existingFile");
            await Assert.That(row.GetProperty("pathFilters").EnumerateArray().Select(static x => x.GetString()!).ToArray())
                .IsEquivalentTo(["*.json"], CollectionOrdering.Matching);
            await Assert.That(row.GetProperty("allowsRelativePath").GetBoolean()).IsTrue();
        }
    }
}
