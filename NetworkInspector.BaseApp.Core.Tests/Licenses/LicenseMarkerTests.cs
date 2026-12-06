// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Licenses;

/// <summary>The acceptance marker file: damaged content, I/O errors, replacement, and the temp file.</summary>
internal sealed class LicenseMarkerTests
{
    /// <summary>A hash.</summary>
    private static readonly string _Hash = new('c', 64);

    /// <summary>The marker path in a folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The path.</returns>
    private static string _Marker(string folder) => Path.Combine(folder, "licenses", Invariant($"accepted-{_Hash}.txt"));

    [Test]
    public async Task LongFileIsDamaged()
    {
        using TempFolder folder = new();
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "licenses"));
        await File.WriteAllTextAsync(_Marker(folder.Path), Invariant($"sha256 {_Hash}\n") + new string('x', 200));

        bool valid = LicenseMarker.IsValid(folder.Path, _Hash, out bool damaged);

        await Assert.That(valid).IsFalse();
        await Assert.That(damaged).IsTrue();
    }

    [Test]
    public async Task IoErrorCountsAsNoMarker()
    {
        using TempFolder folder = new();

        // A folder where the marker file should be: opening it fails.
        _ = Directory.CreateDirectory(_Marker(folder.Path));

        bool valid = LicenseMarker.IsValid(folder.Path, _Hash, out bool damaged);

        await Assert.That(valid).IsFalse();
        await Assert.That(damaged).IsFalse();
    }

    [Test]
    public async Task DamagedMarkerIsReplaced()
    {
        using TempFolder folder = new();
        _ = Directory.CreateDirectory(Path.Combine(folder.Path, "licenses"));
        await File.WriteAllTextAsync(_Marker(folder.Path), "damaged");

        bool written = LicenseMarker.TryWrite(folder.Path, _Hash, out string? problem);

        await Assert.That(written).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(await File.ReadAllTextAsync(_Marker(folder.Path))).IsEqualTo(Invariant($"sha256 {_Hash}\n"));
    }

    [Test]
    public async Task TempFileIsRemovedOnFailure()
    {
        using TempFolder folder = new();

        // A folder where the marker file should be: the move fails after the temp file was written.
        _ = Directory.CreateDirectory(_Marker(folder.Path));

        bool written = LicenseMarker.TryWrite(folder.Path, _Hash, out string? problem);

        await Assert.That(written).IsFalse();
        await Assert.That(problem).StartsWith("The acceptance cannot be saved in ");
        await Assert.That(Directory.GetFiles(Path.Combine(folder.Path, "licenses"), "*.tmp").Length).IsEqualTo(0);
    }

    [Test]
    public async Task InvalidHashIsRefusedBeforeAnyPath()
    {
        bool hash = LicenseMarker.IsHash("../" + new string('a', 61));

        await Assert.That(hash).IsFalse();
        await Assert.That(() => LicenseMarker.PathOf("x", "../evil")).Throws<ArgumentException>();
    }
}
