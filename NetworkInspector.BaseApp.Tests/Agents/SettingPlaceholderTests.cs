// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>REST and option-form tests for setting placeholders and untrusted classification.</summary>
/// <remarks>Host effect: Contained (in-process sample, no browser).</remarks>
[Category("Slow")]
public sealed class SettingPlaceholderTests
{
    [Test, Property("Card", "TEST-SETTINGS-PLACEHOLDER-CLI")]
    public async Task RestSettingsReadMarksPlaceholderUntrustedAndOptionFormCarriesDeclaredPlaceholders()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        // sample.greeting carries placeholder marked untrusted.
        (int greetingStatus, JsonDocument greetingDoc) = await sample.PostCommandAsync("settings.read",
            JsonSerializer.Serialize(new { scope = "application", key = "sample.greeting" }));
        using (greetingDoc)
        {
            await Assert.That(greetingStatus).IsEqualTo(200);
            JsonElement row = greetingDoc.RootElement.GetProperty("result").GetProperty("rows")[0];
            await Assert.That(row.GetProperty("placeholder").GetString()).IsEqualTo("e.g. Hello, world");

            string[] untrusted = row.GetProperty("untrusted")
                .EnumerateArray().Select(static x => x.GetString()!).ToArray();
            await Assert.That(untrusted).Contains("placeholder");
        }

        // Bool setting omits placeholder.
        (int boolStatus, JsonDocument boolDoc) = await sample.PostCommandAsync("settings.read",
            JsonSerializer.Serialize(new { scope = "application", key = "log.fileEnabled" }));
        using (boolDoc)
        {
            await Assert.That(boolStatus).IsEqualTo(200);
            JsonElement row = boolDoc.RootElement.GetProperty("result").GetProperty("rows")[0];
            await Assert.That(row.TryGetProperty("placeholder", out _)).IsFalse();
        }

        // OptionFormSession.Rows carries declared placeholders too.
        OptionFormType<SampleCounterFormResult> form = new("test.placeholder.form",
            LocalText.Fixed("Test"), "test", static registrar =>
            {
                registrar.RegisterGroup("test", "Test", "Test fields.");
                _ = registrar.RegisterStringSetting("test.name", "Name", "test", string.Empty,
                    "Name field.", placeholder: "e.g. Front door");
                _ = registrar.RegisterSetting(Setting.I64("test.start", "Start", "test", 0, 0, 100,
                    "Start field.", placeholder: "e.g. 0"));
            });
        using OptionFormSession session = OptionFormSession.Open(form, new());
        IReadOnlyList<SettingRow> rows = session.Rows();

        await Assert.That(rows.Single(static r => r.Key == "test.name").Placeholder).IsEqualTo("e.g. Front door");
        await Assert.That(rows.Single(static r => r.Key == "test.start").Placeholder).IsEqualTo("e.g. 0");
    }

    private sealed record SampleCounterFormResult(string Name, long Start);
}
