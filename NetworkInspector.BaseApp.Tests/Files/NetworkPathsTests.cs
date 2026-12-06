// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Files;

/// <summary>Unit and classifier tests for <see cref="NetworkPaths"/> and <see cref="SystemFileProbe"/>.</summary>
/// <remarks>Host effect: Contained (scripted <see cref="RecordingProbe"/>; no real share contacted).</remarks>
public sealed class NetworkPathsTests
{
    [Test, Property("Card", "TEST-SETTINGS-NETWORK-PATHS")]
    public async Task ClassifierDetectsUncDeviceNetworkDrivesAndLinkChainsWithoutContactingTargets()
    {
        RecordingProbe probe = new RecordingProbe()
            .WithDrive(@"C:\", DriveType.Fixed)
            .WithDrive(@"Z:\", DriveType.Network)
            .WithFact(@"C:\work", new PathFact(PathFactKind.Plain))
            .WithFact(@"C:\work\to-share", new PathFact(PathFactKind.Link, @"\\server\share\sub"))
            .WithFact(@"C:\work\to-netdrive", new PathFact(PathFactKind.Link, @"Z:\folder"))
            .WithFact(@"C:\work\to-local", new PathFact(PathFactKind.Link, @"\local\dir"))
            .WithFact(@"C:\work\to-rel", new PathFact(PathFactKind.Link, @"..\sibling"))
            .WithFact(@"C:\work\to-globalroot", new PathFact(PathFactKind.Link, @"\\?\GLOBALROOT\Device\LanmanRedirector\srv\sh"))
            .WithFact(@"C:\work\to-drive-rel", new PathFact(PathFactKind.Link, @"C:rel"))
            .WithFact(@"C:\work\to-empty", new PathFact(PathFactKind.Link, ""))
            .WithFact(@"C:\work\unreadable", new PathFact(PathFactKind.Unknown))
            .WithFact(@"C:\work\missing", new PathFact(PathFactKind.Missing))
            .WithFact(@"C:\work\loop-a", new PathFact(PathFactKind.Link, @"C:\work\loop-b"))
            .WithFact(@"C:\work\loop-b", new PathFact(PathFactKind.Link, @"C:\work\loop-a"));

        // Non-Windows always returns false with zero probe calls.
        await Assert.That(NetworkPaths.IsNetworkPath(@"\\server\share\a.json", probe, windows: false)).IsFalse();
        await Assert.That(probe.Calls).IsEmpty();

        // Direct UNC and fail-closed device forms: zero probe calls.
        foreach (string direct in new[]
        {
            @"\\server\share\a.json",
            @"//server/share/a.json",
            @"\\?\UNC\server\share\a.json",
            @"\\.\UNC\server\share\a.json",
            @"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\a.json",
            @"\\?\GLOBALROOT\Device\Mup\server\share",
        })
        {
            await Assert.That(NetworkPaths.IsNetworkPath(direct, probe, windows: true)).IsTrue();
        }

        await Assert.That(probe.Calls).IsEmpty();

        // Network drive detected from drive type without reading segments.
        await Assert.That(NetworkPaths.IsNetworkPath(@"Z:\dir\file.json", probe, windows: true)).IsTrue();
        await Assert.That(probe.Calls.Any(static c => c.StartsWith("Read:Z:", StringComparison.OrdinalIgnoreCase)))
            .IsFalse();

        // Extended drive path \\?\C:\... is walked as C:\... (local when plain).
        await Assert.That(NetworkPaths.IsNetworkPath(@"\\?\C:\work\missing\child.json", probe, windows: true)).IsFalse();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-local\file.json", probe, windows: true)).IsFalse();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-rel\file.json", probe, windows: true)).IsFalse();

        // Links to shares, network drives, GLOBALROOT, drive-relative, empty, unknown segment, and loops fail closed.
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-share\a.json", probe, windows: true)).IsTrue();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-netdrive\a.json", probe, windows: true)).IsTrue();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-globalroot\a.json", probe, windows: true)).IsTrue();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-drive-rel\a.json", probe, windows: true)).IsTrue();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\to-empty\a.json", probe, windows: true)).IsTrue();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\unreadable\a.json", probe, windows: true)).IsTrue();
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\work\loop-a\x", probe, windows: true)).IsTrue();

        // Never probed the remote share itself.
        await Assert.That(probe.Calls.Any(static c => c.Contains("server", StringComparison.OrdinalIgnoreCase))).IsFalse();
        await Assert.That(NetworkPaths.IsNetworkPath(string.Empty, probe, windows: true)).IsFalse();
        await Assert.That(() => NetworkPaths.IsNetworkPath(null!, probe, windows: true))
            .Throws<ArgumentNullException>();
        await Assert.That(() => NetworkPaths.IsNetworkPath(@"C:\work", null!, windows: true))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Exactly63HopsPassAndThe64thHopFailsClosed()
    {
        RecordingProbe probe = new RecordingProbe().WithDrive(@"C:\", DriveType.Fixed);
        for (int i = 0; i < 64; i++)
        {
            probe.WithFact(Invariant($@"C:\h{i}"), new PathFact(PathFactKind.Link, Invariant($@"C:\h{i + 1}")));
        }

        probe.WithFact(@"C:\h64", new PathFact(PathFactKind.Plain));

        // Starting at h1 traverses 63 hops (h1..h63 -> h64): local.
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\h1", probe, windows: true)).IsFalse();
        // Starting at h0 traverses 64 hops: fail closed (true).
        await Assert.That(NetworkPaths.IsNetworkPath(@"C:\h0", probe, windows: true)).IsTrue();
    }

    [Test]
    public async Task SystemFileProbeReadsLocalFilesFoldersAndMissingSegments()
    {
        DirectoryInfo folder = TestRunTemp.CreateFolder("sys-probe-");
        string file = Path.Combine(folder.FullName, "sample.txt");
        await File.WriteAllTextAsync(file, "hello");

        SystemFileProbe probe = SystemFileProbe.Instance;

        await Assert.That(probe.FolderExists(folder.FullName)).IsTrue();
        await Assert.That(probe.FileExists(file)).IsTrue();
        await Assert.That(probe.Read(folder.FullName).Kind).IsEqualTo(PathFactKind.Plain);
        await Assert.That(probe.Read(file).Kind).IsEqualTo(PathFactKind.Plain);
        await Assert.That(probe.Read(Path.Combine(folder.FullName, "missing")).Kind).IsEqualTo(PathFactKind.Missing);
        ProbeEntry[] listed = [.. probe.List(folder.FullName)];
        await Assert.That(listed.Length).IsEqualTo(1);
        await Assert.That(listed[0].Name).IsEqualTo("sample.txt");
        await Assert.That(listed[0].Size).IsEqualTo(5L);
        if (OperatingSystem.IsWindows())
        {
            await Assert.That(probe.DriveTypeOf(Path.GetPathRoot(folder.FullName)!))
                .IsNotEqualTo(DriveType.Network);
        }
    }
}
