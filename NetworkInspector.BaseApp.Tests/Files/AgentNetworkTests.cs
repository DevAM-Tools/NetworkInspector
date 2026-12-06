// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Files;

/// <summary>Tests that every agent origin refuses network paths while <c>access.networkPaths</c> is off regardless of
/// <c>access.restrictAgentFiles</c> and folder lists.</summary>
/// <remarks>Host effect: Contained (in-process sample with recording probe; no real share contacted).</remarks>
[Category("Slow")]
public sealed class AgentNetworkTests
{
    private static readonly string[] _ShareFolders = [@"\\server\share"];

    [Test, Property("Card", "TEST-POPUP-AGENT-NETWORK")]
    public async Task AgentCommandsRefuseNetworkPathsRegardlessOfFolderRestriction()
    {
        RecordingProbe probe = new() { FallbackToSystem = true };
        probe.WithDrive(@"Z:\", DriveType.Network);
        await using InProcessSample sample = await InProcessSample.StartAsync(
            builder => builder.Core.FileProbe = probe);
        await sample.AcceptLicensesAsync();

        string shareFile = @"\\server\share\in.json";
        string netDriveFile = @"Z:\in.json";

        if (OperatingSystem.IsWindows())
        {
            // All four agent origins are refused on Read and Write even with access.restrictAgentFiles off.
            foreach (CommandOrigin origin in new[]
            {
                CommandOrigin.Rest,
                CommandOrigin.Mcp,
                CommandOrigin.Cli,
                CommandOrigin.Replay,
            })
            {
                await Assert.That(sample.Composition.Files.TryCheckRead(shareFile, origin, "path",
                    out CommandError? readErr)).IsFalse();
                await Assert.That(readErr!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
                await Assert.That(readErr.Value.Message).Contains(BaseSettings.AccessNetworkPaths);

                await Assert.That(sample.Composition.Files.TryCheckWrite(netDriveFile, origin, "path",
                    out CommandError? writeErr)).IsFalse();
                await Assert.That(writeErr!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
                await Assert.That(writeErr.Value.Message).Contains(BaseSettings.AccessNetworkPaths);
            }

            // REST files.list and sample.import refuse share before touching probe.
            probe.ClearCalls();
            (int listStatus, JsonDocument listDoc) = await sample.PostCommandAsync("files.list",
                JsonSerializer.Serialize(new { path = @"\\server\share" }));
            using (listDoc)
            {
                await Assert.That(listStatus).IsEqualTo(403);
                await Assert.That(listDoc.RootElement.GetRawText()).Contains(BaseSettings.AccessNetworkPaths);
            }

            (int impStatus, JsonDocument impDoc) = await sample.PostCommandAsync("sample.import",
                JsonSerializer.Serialize(new { paths = new[] { shareFile } }));
            using (impDoc)
            {
                await Assert.That(impStatus).IsEqualTo(403);
                await Assert.That(impDoc.RootElement.GetRawText()).Contains(BaseSettings.AccessNetworkPaths);
            }

            // Even if a stored folder list names the share and restrictAgentFiles is on, network paths stay refused.
            await sample.SetSettingAsPersonAsync(BaseSettings.AccessRestrictAgentFiles, "true", "application");
            await sample.SetSettingAsPersonAsync(ValueRules.AgentReadFolders,
                JsonSerializer.Serialize(_ShareFolders), "application");
            await Assert.That(sample.Composition.Files.TryCheckRead(shareFile, CommandOrigin.Rest, "path",
                out CommandError? stillRefused)).IsFalse();
            await Assert.That(stillRefused!.Value.Message).Contains(BaseSettings.AccessNetworkPaths);
            await Assert.That(probe.Calls.Any(static c => c.Contains("server", StringComparison.OrdinalIgnoreCase)))
                .IsFalse();
        }
        else
        {
            await Assert.That(sample.Composition.Files.TryCheckRead("/tmp/local.json", CommandOrigin.Rest, "path",
                out _)).IsTrue();
        }
    }
}
