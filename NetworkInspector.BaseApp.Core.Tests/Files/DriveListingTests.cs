// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Files;

/// <summary>Trust-boundary tests for <c>files.drives</c>: sorting, lowercase wire kinds, untrusted labels, network
/// path filtering, agent folder restrictions, and Linux/macOS empty results.</summary>
/// <remarks>Host effect: Contained (in-process composition with scripted <see cref="IFileProbe"/>; zero real OS share
/// probing).</remarks>
[Category("Slow")]
public sealed class DriveListingTests
{
    [Test, Property("Card", "TEST-POPUP-FILE-DRIVES-NETWORK")]
    public async Task DrivesCommandEnforcesNetworkSwitchAgentRestrictionUntrustedMarksAndPlatformRules()
    {
        ScriptedDriveProbe windowsProbe = new(isWindows: true,
        [
            new ProbeDrive(@"Z:\", DriveType.Network, null),
            new ProbeDrive(@"Q:\", DriveType.NoRootDirectory, null),
            new ProbeDrive(@"E:\", DriveType.Removable, null),
            new ProbeDrive(@"C:\", DriveType.Fixed, "System"),
        ]);

        // 1. Default (access.networkPaths off): Z:\ is omitted with zero probes; wire order is sorted by path;
        // kinds are exact lowercase strings; label is marked untrusted in JSON.
        using TempFolder offSettings = new();
        await using (CoreComposition offCore = await TestComposition.BuildAsync(offSettings.Path,
            configure: builder => builder.FileProbe = windowsProbe))
        {
            await TestComposition.AcceptAndLoadAsync(offCore);
            JsonCommandAnswer answer = await offCore.Commands.Run("files.drives", "{}");
            await Assert.That(answer.Ok).IsTrue();
            string raw = Expect.NotNull(answer.ResultJson);
            using JsonDocument doc = JsonDocument.Parse(raw);
            JsonElement root = doc.RootElement;
            string[] topUntrusted = [.. root.GetProperty("untrusted").EnumerateArray().Select(static e => e.GetString()!)];
            await Assert.That(topUntrusted).Contains("drives");

            JsonElement[] drives = [.. root.GetProperty("drives").EnumerateArray()];
            await Assert.That(drives.Length).IsEqualTo(3);
            await Assert.That(drives.Select(static d => d.GetProperty("path").GetString()!))
                .IsEquivalentTo([@"C:\", @"E:\", @"Q:\"], CollectionOrdering.Matching);
            await Assert.That(drives.Select(static d => d.GetProperty("kind").GetString()!))
                .IsEquivalentTo(["fixed", "removable", "unknown"], CollectionOrdering.Matching);
            await Assert.That(drives[0].GetProperty("label").GetString()).IsEqualTo("System");
            await Assert.That(drives[1].GetProperty("label").ValueKind).IsEqualTo(JsonValueKind.Null);
            await Assert.That(drives[2].GetProperty("label").ValueKind).IsEqualTo(JsonValueKind.Null);
            foreach (JsonElement drive in drives)
            {
                string[] entryUntrusted =
                [
                    .. drive.GetProperty("untrusted").EnumerateArray().Select(static e => e.GetString()!),
                ];
                await Assert.That(entryUntrusted).Contains("label");
            }

            await Assert.That(windowsProbe.NonDriveListCalls).IsEmpty();
        }

        // 2. access.networkPaths on: Z:\ appears with kind "network", label null, and zero probes on Z:\.
        using TempFolder onSettings = new();
        await using (CoreComposition onCore = await TestComposition.BuildAsync(onSettings.Path,
            configure: builder => builder.FileProbe = windowsProbe,
            overrides: [new RunOverride(BaseSettings.AccessNetworkPaths, "true")]))
        {
            await TestComposition.AcceptAndLoadAsync(onCore);
            windowsProbe.ClearCalls();
            JsonCommandAnswer answer = await onCore.Commands.Run("files.drives", "{}");
            await Assert.That(answer.Ok).IsTrue();
            FilesDrivesResult result = Expect.NotNull(JsonSerializer.Deserialize<FilesDrivesResult>(
                Expect.NotNull(answer.ResultJson), BaseJson.Options));
            await Assert.That(result.Drives.Select(static d => d.Path))
                .IsEquivalentTo([@"C:\", @"E:\", @"Q:\", @"Z:\"], CollectionOrdering.Matching);
            DriveEntry network = result.Drives.Single(static d => d.Path == @"Z:\");
            await Assert.That(network.Kind).IsEqualTo("network");
            await Assert.That(network.Label).IsNull();
            await Assert.That(windowsProbe.NonDriveListCalls).IsEmpty();
        }

        // 3. access.restrictAgentFiles on with read folders [C:\allowed]: agent gets only C:\; UI still sees all.
        using TempFolder restrictedSettings = new();
        await using (CoreComposition restrictedCore = await TestComposition.BuildAsync(restrictedSettings.Path,
            configure: builder => builder.FileProbe = windowsProbe,
            overrides:
            [
                new RunOverride(BaseSettings.AccessNetworkPaths, "true"),
                new RunOverride(BaseSettings.AccessRestrictAgentFiles, "true"),
                new RunOverride(ValueRules.AgentReadFolders, JsonSerializer.Serialize(_AllowedReadFolders)),
            ]))
        {
            await TestComposition.AcceptAndLoadAsync(restrictedCore);
            JsonCommandAnswer agentAnswer = await restrictedCore.Commands.RunJsonAsync(
                "files.drives", Encoding.UTF8.GetBytes("{}"), CommandOrigin.Rest, new(), CancellationToken.None);
            await Assert.That(agentAnswer.Ok).IsTrue();
            FilesDrivesResult agentResult = Expect.NotNull(JsonSerializer.Deserialize<FilesDrivesResult>(
                Expect.NotNull(agentAnswer.ResultJson), BaseJson.Options));
            await Assert.That(agentResult.Drives.Select(static d => d.Path))
                .IsEquivalentTo([@"C:\"], CollectionOrdering.Matching);

            JsonCommandAnswer uiAnswer = await restrictedCore.Commands.RunJsonAsync(
                "files.drives", Encoding.UTF8.GetBytes("{}"), CommandOrigin.Ui, new(), CancellationToken.None);
            await Assert.That(uiAnswer.Ok).IsTrue();
            FilesDrivesResult uiResult = Expect.NotNull(JsonSerializer.Deserialize<FilesDrivesResult>(
                Expect.NotNull(uiAnswer.ResultJson), BaseJson.Options));
            await Assert.That(uiResult.Drives.Count).IsEqualTo(4);
        }

        // 3b. access.networkPaths ON + access.restrictAgentFiles ON + network paths in agentReadFolders:
        // checking local drives must never call Resolve/Read on network read folders.
        using TempFolder netReadSettings = new();
        await using (CoreComposition netReadCore = await TestComposition.BuildAsync(netReadSettings.Path,
            configure: builder => builder.FileProbe = windowsProbe,
            overrides:
            [
                new RunOverride(BaseSettings.AccessNetworkPaths, "true"),
                new RunOverride(BaseSettings.AccessRestrictAgentFiles, "true"),
                new RunOverride(ValueRules.AgentReadFolders, JsonSerializer.Serialize(_NetworkReadFolders)),
            ]))
        {
            await TestComposition.AcceptAndLoadAsync(netReadCore);
            windowsProbe.ClearCalls();
            JsonCommandAnswer netAgentAnswer = await netReadCore.Commands.RunJsonAsync(
                "files.drives", Encoding.UTF8.GetBytes("{}"), CommandOrigin.Rest, new(), CancellationToken.None);
            await Assert.That(netAgentAnswer.Ok).IsTrue();
            FilesDrivesResult netAgentResult = Expect.NotNull(JsonSerializer.Deserialize<FilesDrivesResult>(
                Expect.NotNull(netAgentAnswer.ResultJson), BaseJson.Options));
            await Assert.That(netAgentResult.Drives.Select(static d => d.Path))
                .IsEquivalentTo([@"Z:\"], CollectionOrdering.Matching);
            await Assert.That(windowsProbe.NonDriveListCalls.Any(
                static call => call.StartsWith("Read:", StringComparison.Ordinal))).IsFalse();
        }

        // 4. access.restrictAgentFiles on with read folders []: agent receives zero drives.
        using TempFolder emptyRestrictedSettings = new();
        await using (CoreComposition emptyCore = await TestComposition.BuildAsync(emptyRestrictedSettings.Path,
            configure: builder => builder.FileProbe = windowsProbe,
            overrides:
            [
                new RunOverride(BaseSettings.AccessRestrictAgentFiles, "true"),
                new RunOverride(ValueRules.AgentReadFolders, "[]"),
            ]))
        {
            await TestComposition.AcceptAndLoadAsync(emptyCore);
            JsonCommandAnswer emptyAnswer = await emptyCore.Commands.RunJsonAsync(
                "files.drives", Encoding.UTF8.GetBytes("{}"), CommandOrigin.Mcp, new(), CancellationToken.None);
            await Assert.That(emptyAnswer.Ok).IsTrue();
            FilesDrivesResult emptyResult = Expect.NotNull(JsonSerializer.Deserialize<FilesDrivesResult>(
                Expect.NotNull(emptyAnswer.ResultJson), BaseJson.Options));
            await Assert.That(emptyResult.Drives).IsEmpty();
        }

        // 5. Linux/macOS mode: files.drives returns an empty list.
        ScriptedDriveProbe unixProbe = new(isWindows: false, [new ProbeDrive(@"C:\", DriveType.Fixed, "Ignored")]);
        using TempFolder unixSettings = new();
        await using (CoreComposition unixCore = await TestComposition.BuildAsync(unixSettings.Path,
            configure: builder => builder.FileProbe = unixProbe))
        {
            await TestComposition.AcceptAndLoadAsync(unixCore);
            JsonCommandAnswer unixAnswer = await unixCore.Commands.Run("files.drives", "{}");
            await Assert.That(unixAnswer.Ok).IsTrue();
            FilesDrivesResult unixResult = Expect.NotNull(JsonSerializer.Deserialize<FilesDrivesResult>(
                Expect.NotNull(unixAnswer.ResultJson), BaseJson.Options));
            await Assert.That(unixResult.Drives).IsEmpty();
        }
    }

    /// <summary>Allowed read folders for the restricted agent check.</summary>
    private static readonly string[] _AllowedReadFolders = [@"C:\allowed"];

    /// <summary>Network read folders proving IsDriveReadable never calls Resolve/Read on shares.</summary>
    private static readonly string[] _NetworkReadFolders = [@"Z:\data", @"\\server\share"];

    /// <summary>Scripted probe returning fixed drives and recording any non-ListDrives probe call.</summary>
    private sealed class ScriptedDriveProbe(bool isWindows, IReadOnlyList<ProbeDrive> drives) : IFileProbe
    {
        private readonly Lock _Lock = new();
        private readonly List<string> _Calls = [];

        public bool IsWindows => isWindows;

        internal IReadOnlyList<string> NonDriveListCalls
        {
            get
            {
                lock (_Lock)
                {
                    return [.. _Calls];
                }
            }
        }

        internal void ClearCalls()
        {
            lock (_Lock)
            {
                _Calls.Clear();
            }
        }

        public IReadOnlyList<ProbeDrive> ListDrives()
        {
            if (!isWindows)
            {
                return [];
            }

            return drives;
        }

        public DriveType DriveTypeOf(string driveRoot)
        {
            _Record("DriveTypeOf:" + driveRoot);
            ProbeDrive? match = drives.FirstOrDefault(
                d => string.Equals(d.Path, driveRoot, StringComparison.OrdinalIgnoreCase));
            if (match is { } found)
            {
                return found.Kind;
            }

            return DriveType.Fixed;
        }

        public PathFact Read(string path)
        {
            _Record("Read:" + path);
            return new PathFact(PathFactKind.Plain);
        }

        public bool FileExists(string path)
        {
            _Record("FileExists:" + path);
            return false;
        }

        public bool FolderExists(string path)
        {
            _Record("FolderExists:" + path);
            return false;
        }

        public IEnumerable<ProbeEntry> List(string folder)
        {
            _Record("List:" + folder);
            return [];
        }

        public DateTime FolderWrittenUtc(string folder)
        {
            _Record("FolderWrittenUtc:" + folder);
            return new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        private void _Record(string entry)
        {
            lock (_Lock)
            {
                _Calls.Add(entry);
            }
        }
    }
}
