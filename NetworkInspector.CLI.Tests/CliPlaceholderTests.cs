// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.CLI.Tests;

/// <summary>CLI tests for setting placeholders in <c>settings list --json</c> and <c>settings describe</c>.</summary>
/// <remarks>Host effect: Contained (uses <see cref="CliSandbox"/>).</remarks>
[Category("Slow")]
public sealed class CliPlaceholderTests
{
    [Test, Property("Card", "TEST-SETTINGS-PLACEHOLDER-CLI")]
    public async Task SettingsListAndDescribeEmitPlaceholderWhenDeclaredAndOmitWhenAbsent()
    {
        using CliSandbox sandbox = new();

        CliResult list = await sandbox.RunAsync("settings", "list", "--json");
        await Assert.That(list.Exit).IsEqualTo(0);
        using (JsonDocument doc = JsonDocument.Parse(list.Out))
        {
            JsonElement pluginPaths = doc.RootElement.EnumerateArray()
                .First(static e => e.GetProperty("name").GetString() == "plugins.paths");
            JsonElement noPlaceholder = doc.RootElement.EnumerateArray()
                .First(static e => e.GetProperty("name").GetString() == "tcp.relative_sequence_numbers");

            string? expectedPlaceholder = pluginPaths.GetProperty("placeholder").GetString();
            await Assert.That(expectedPlaceholder).IsNotNull();
            await Assert.That(expectedPlaceholder!).Contains("e.g.");
            await Assert.That(noPlaceholder.TryGetProperty("placeholder", out _)).IsFalse();
        }

        CliResult describeText = await sandbox.RunAsync("settings", "describe", "plugins.paths");
        await Assert.That(describeText.Exit).IsEqualTo(0);
        await Assert.That(describeText.Out).Contains("Placeholder:");
        await Assert.That(describeText.Out).Contains("e.g.");

        CliResult describeJson = await sandbox.RunAsync("settings", "describe", "plugins.paths", "--format", "json");
        await Assert.That(describeJson.Exit).IsEqualTo(0);
        using (JsonDocument doc = JsonDocument.Parse(describeJson.Out))
        {
            await Assert.That(doc.RootElement.GetProperty("placeholder").GetString()).Contains("e.g.");
        }

        CliResult describeNoPlaceholder = await sandbox.RunAsync("settings", "describe",
            "tcp.relative_sequence_numbers", "--format", "json");
        await Assert.That(describeNoPlaceholder.Exit).IsEqualTo(0);
        using (JsonDocument doc = JsonDocument.Parse(describeNoPlaceholder.Out))
        {
            await Assert.That(doc.RootElement.TryGetProperty("placeholder", out _)).IsFalse();
        }
    }
}
