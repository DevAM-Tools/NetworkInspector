// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// The scan cache: what survives a round trip, which files and entries it refuses (another format version, a damaged
/// entry, a
/// null license field), what it never writes, and that concurrent writers leave a readable file.
/// </summary>
internal sealed class ScanCacheTests
{
    #region Helpers

    /// <summary>A cacheable file with one entry, a host requirement, and one license.</summary>
    private static ScannedFile _File(string path, bool cacheable = true)
    {
        ScannedEntry entry = new("P.One", null, true, null, "P.One", "One", "Does one thing.", "2.0.0", "3.0.0", null, 40, 30,
            [new InterfaceRef("Sample.Application.Contract", "ISamplePlugin", "Sample.Application.Contract")],
            [new InterfaceRef("Sample.Application.Contract", "SamplePluginBuilder", "Sample.Application.Contract")]);
        LicenseInventory licenses = new([new LicenseEntry(LicenseEntryKind.Plugin, "One", "1.0.0", "MIT", "Copyright (c) One", "Text.", null, null)]);
        return new ScannedFile(path, 1234, 5678, true, "1.0.0", 12, 300, null, licenses, [entry], cacheable);
    }

    /// <summary>Changes the written cache document and saves it back.</summary>
    private static void _Edit(string cacheFile, Action<System.Text.Json.Nodes.JsonNode> edit)
    {
        System.Text.Json.Nodes.JsonNode document = Expect.NotNull(System.Text.Json.Nodes.JsonNode.Parse(File
            .ReadAllText(cacheFile)));
        edit(document);
        File.WriteAllText(cacheFile, document.ToJsonString());
    }

    #endregion

    #region Round trip

    [Test]
    public async Task AFileSurvivesARoundTrip()
    {
        using TempFolder folder = new("scan-cache-round-trip");
        ScanCache cache = new(folder.FilePath("cache.json"));
        ScannedFile written = _File(folder.FilePath("one.dll"));

        cache.Write([written]);
        ScannedFile read = cache.Read()[written.Path];

        await Assert.That(read.Length).IsEqualTo(1234L);
        await Assert.That(read.LastWriteUtcTicks).IsEqualTo(5678L);
        await Assert.That(read.IsAssembly).IsTrue();
        await Assert.That(read.Version).IsEqualTo("1.0.0");
        await Assert.That(read.VersionSize).IsEqualTo(12L);
        await Assert.That(read.LicenseSize).IsEqualTo(300L);
        await Assert.That(read.Licenses!.Entries).IsEquivalentTo(written.Licenses!.Entries);
        await Assert.That(read.Cacheable).IsTrue();
        ScannedEntry entry = read.Entries.Single();
        ScannedEntry expected = written.Entries.Single();
        await Assert.That(entry.Name).IsEqualTo("P.One");
        await Assert.That(entry.UiName).IsEqualTo("One");
        await Assert.That(entry.Description).IsEqualTo("Does one thing.");
        await Assert.That(entry.EntryBlobSize).IsEqualTo(40L);
        await Assert.That(entry.Interfaces).IsEquivalentTo(expected.Interfaces);
        await Assert.That(entry.KindBuilders).IsEquivalentTo(expected.KindBuilders);
    }

    [Test]
    public async Task TheThreeHostFieldsSurviveARoundTrip()
    {
        using TempFolder folder = new("scan-cache-host");
        ScanCache cache = new(folder.FilePath("cache.json"));
        ScannedFile written = _File(folder.FilePath("one.dll"));

        cache.Write([written]);
        ScannedEntry entry = cache.Read()[written.Path].Entries.Single();

        await Assert.That(entry.HostMinimum).IsEqualTo("2.0.0");
        await Assert.That(entry.HostMaximumExclusive).IsEqualTo("3.0.0");
        await Assert.That(entry.HostBlobSize).IsEqualTo(30L);
        await Assert.That(entry.HostProblem).IsNull();
    }

    [Test]
    public async Task ANonCacheableResultIsNotWritten()
    {
        using TempFolder folder = new("scan-cache-not-cacheable");
        ScanCache cache = new(folder.FilePath("cache.json"));

        cache.Write([_File(folder.FilePath("one.dll"), cacheable: false), _File(folder.FilePath("two.dll"))]);

        await Assert.That(cache.Read().Keys).IsEquivalentTo([folder.FilePath("two.dll")]);
    }

    #endregion

    #region Refused files

    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task AnotherFormatVersionIsReadAsEmpty(int version)
    {
        using TempFolder folder = new("scan-cache-version");
        string file = folder.FilePath("cache.json");
        ScanCache cache = new(file);
        cache.Write([_File(folder.FilePath("one.dll"))]);

        _Edit(file, document => document["version"] = version);

        await Assert.That(cache.Read()).IsEmpty();
    }

    [Test]
    public async Task ADamagedEntryEmptiesTheWholeCache()
    {
        using TempFolder folder = new("scan-cache-damaged");
        string file = folder.FilePath("cache.json");
        ScanCache cache = new(file);
        cache.Write([_File(folder.FilePath("one.dll")), _File(folder.FilePath("two.dll"))]);

        _Edit(file, document => document["files"]![1]!["path"] = null);

        await Assert.That(cache.Read()).IsEmpty();
    }

    [Test]
    public async Task ANullLicenseFieldIsRejected()
    {
        using TempFolder folder = new("scan-cache-license-null");
        string file = folder.FilePath("cache.json");
        ScanCache cache = new(file);
        cache.Write([_File(folder.FilePath("one.dll"))]);

        _Edit(file, document => document["files"]![0]!["licenses"]![0]!["holder"] = null);

        await Assert.That(cache.Read()).IsEmpty();
    }

    [Test]
    [Arguments("interfaces", "name")]
    [Arguments("kindBuilders", "scope")]
    public async Task AnInterfaceReferenceWithoutANameIsRejected(string list, string field)
    {
        using TempFolder folder = new("scan-cache-interface-null");
        string file = folder.FilePath("cache.json");
        ScanCache cache = new(file);
        cache.Write([_File(folder.FilePath("one.dll"))]);

        _Edit(file, document => document["files"]![0]!["types"]![0]![list]![0]![field] = null);

        await Assert.That(cache.Read()).IsEmpty();
    }

    [Test]
    public async Task ATornFileIsReadAsEmpty()
    {
        using TempFolder folder = new("scan-cache-torn");
        string file = folder.FilePath("cache.json");
        ScanCache cache = new(file);
        cache.Write([_File(folder.FilePath("one.dll"))]);
        string text = File.ReadAllText(file);

        File.WriteAllText(file, text[..(text.Length / 2)]);

        await Assert.That(cache.Read()).IsEmpty();
    }

    #endregion

    #region Concurrency

    [Test]
    public async Task ConcurrentWritersLeaveAReadableFile()
    {
        using TempFolder folder = new("scan-cache-concurrent");
        string file = folder.FilePath("cache.json");
        ScannedFile[][] sets = [.. Enumerable.Range(1, 8).Select(count =>
            Enumerable.Range(0, count).Select(index => _File(folder.FilePath(Invariant($"p{index}.dll")))).ToArray())];

        await Task.WhenAll(sets.Select(set => Task.Run(() =>
        {
            ScanCache writer = new(file);
            for (int round = 0; round < 5; round++)
            {
                writer.Write(set);
            }
        })));
        int count = new ScanCache(file).Read().Count;

        await Assert.That(count).IsBetween(1, 8);
        await Assert.That(Directory.GetFiles(folder.Path, "*.tmp")).IsEmpty();
    }

    #endregion
}
