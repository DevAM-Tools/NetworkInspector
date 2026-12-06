// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>REST tests for path setting metadata, shipped path declarations, and agent value validation.</summary>
/// <remarks>Host effect: Contained (in-process sample, no browser).</remarks>
[Category("Slow")]
public sealed class SettingPathReadTests
{
    private static async Task<JsonElement> _ReadRowAsync(InProcessSample sample, string key)
    {
        string body = JsonSerializer.Serialize(new { scope = "application", key });
        (int status, JsonDocument doc) = await sample.PostCommandAsync("settings.read", body);
        using (doc)
        {
            await Assert.That(status).IsEqualTo(200);
            return doc.RootElement.GetProperty("result").GetProperty("rows")[0].Clone();
        }
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-READ")]
    public async Task RestSettingsReadReportsPathFactsAndOmitsThemOnOtherTypes()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        JsonElement plugins = await _ReadRowAsync(sample, "plugins.paths");
        JsonElement importFile = await _ReadRowAsync(sample, "sample.importFile");
        JsonElement greeting = await _ReadRowAsync(sample, "sample.greeting");

        await Assert.That(plugins.GetProperty("type").GetString()).IsEqualTo("PathArray");
        await Assert.That(plugins.GetProperty("pathKind").GetString()).IsEqualTo("fileOrFolder");
        await Assert.That(plugins.GetProperty("pathFilters").EnumerateArray().Select(static x => x.GetString()!).ToArray())
            .IsEquivalentTo(["*.dll"], CollectionOrdering.Matching);
        await Assert.That(plugins.GetProperty("allowsRelativePath").GetBoolean()).IsFalse();

        await Assert.That(importFile.GetProperty("type").GetString()).IsEqualTo("Path");
        await Assert.That(importFile.GetProperty("pathKind").GetString()).IsEqualTo("existingFile");
        await Assert.That(importFile.GetProperty("pathFilters").EnumerateArray().Select(static x => x.GetString()!).ToArray())
            .IsEquivalentTo(["*.json"], CollectionOrdering.Matching);
        await Assert.That(importFile.GetProperty("allowsRelativePath").GetBoolean()).IsTrue();

        await Assert.That(greeting.TryGetProperty("pathKind", out _)).IsFalse();
        await Assert.That(greeting.TryGetProperty("pathFilters", out _)).IsFalse();
        await Assert.That(greeting.TryGetProperty("allowsRelativePath", out _)).IsFalse();
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-DECLARED")]
    public async Task ShippedBaseAndSamplePathsAreDeclaredWithTheirKindAndFilters()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        JsonElement readFolders = await _ReadRowAsync(sample, "access.agentReadFolders");
        JsonElement writeFolders = await _ReadRowAsync(sample, "access.agentWriteFolders");
        JsonElement exportFolders = await _ReadRowAsync(sample, "sample.exportFolders");

        foreach (JsonElement row in new[] { readFolders, writeFolders, exportFolders })
        {
            await Assert.That(row.GetProperty("type").GetString()).IsEqualTo("PathArray");
            await Assert.That(row.GetProperty("pathKind").GetString()).IsEqualTo("folder");
            await Assert.That(row.GetProperty("pathFilters").GetArrayLength()).IsEqualTo(0);
            await Assert.That(row.GetProperty("allowsRelativePath").GetBoolean()).IsFalse();
        }
    }

    [Test, Property("Card", "TEST-SETTINGS-PATH-VALUES")]
    public async Task RestSettingsSetValidatesControlCharactersAndRelativeAndDuplicatePaths()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        string folder = TestRunTemp.CreateFolder("path-rest-").FullName;

        // Relative accepted on sample.importFile (AllowsRelativePath = true).
        (int okStatus, JsonDocument okDoc) = await sample.PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new { scope = "application", key = "sample.importFile", value = "sub/file.json" }));
        using (okDoc)
        {
            await Assert.That(okStatus).IsEqualTo(200);
        }

        // Control character refused on sample.importFile.
        (int ctrlStatus, JsonDocument ctrlDoc) = await sample.PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new { scope = "application", key = "sample.importFile", value = "sub/\nfile.json" }));
        using (ctrlDoc)
        {
            string ctrlText = ctrlDoc.RootElement.GetRawText();
            await Assert.That(ctrlStatus).IsNotEqualTo(200);
            await Assert.That(ctrlText).Contains("sample.importFile");
            await Assert.That(ctrlText).Contains("control character");
        }

        // Lexical duplicate refused on sample.exportFolders.
        string dup = JsonSerializer.Serialize(new[] { folder, folder + Path.DirectorySeparatorChar });
        (int dupStatus, JsonDocument dupDoc) = await sample.PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new { scope = "application", key = "sample.exportFolders", value = dup }));
        using (dupDoc)
        {
            string dupText = dupDoc.RootElement.GetRawText();
            await Assert.That(dupStatus).IsNotEqualTo(200);
            await Assert.That(dupText).Contains("sample.exportFolders");
            await Assert.That(dupText).Contains("same path");
        }
    }
}
