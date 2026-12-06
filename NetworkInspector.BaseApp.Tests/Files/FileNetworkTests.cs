// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Files;

/// <summary>Tests for network-path enforcement in <c>files.list</c>, <see cref="FileBrowserRules.Check"/>,
/// <see cref="FileBrowser.StartFolders"/>, and <c>ui.popup.open</c> from agents.</summary>
/// <remarks>Host effect: Contained (in-process sample with recording probe; no real share contacted).</remarks>
[Category("Slow")]
public sealed class FileNetworkTests
{
    [Test, Property("Card", "TEST-POPUP-FILE-NETWORK")]
    public async Task FileListAndBrowserRulesEnforceSwitchDenyAndAgentOpenNormalization()
    {
        RecordingProbe probe = new() { FallbackToSystem = true };
        string shareFolder = @"\\server\share\dir";
        string shareFile = @"\\server\share\dir\data.json";
        probe.WithFolder(shareFolder, new ProbeEntry("data.json", false, 4, DateTimeOffset.UtcNow));
        probe.WithFile(shareFile);

        await using InProcessSample sample = await InProcessSample.StartAsync(
            builder => builder.Core.FileProbe = probe);
        await sample.AcceptLicensesAsync();

        // StartFolders deduplicates and skips blanks.
        IReadOnlyList<string> chain = FileBrowser.StartFolders(@"\\server\share", @"C:\Docs", @"C:\Docs", @"C:\");
        await Assert.That(chain).IsEquivalentTo([@"\\server\share", @"C:\Docs", @"C:\"], CollectionOrdering.Matching);

        if (OperatingSystem.IsWindows())
        {
            // Switch off: UI files.list refuses share without touching probe.
            probe.ClearCalls();
            JsonCommandAnswer uiList = await sample.Composition.Commands.RunJsonAsync("files.list",
                Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { path = shareFolder })), CommandOrigin.Ui,
                new(), CancellationToken.None);
            await Assert.That(uiList.Ok).IsFalse();
            await Assert.That(uiList.Error!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(uiList.Error.Value.Message).Contains(BaseSettings.AccessNetworkPaths);
            await Assert.That(probe.Calls.Any(static c => c.Contains("server", StringComparison.OrdinalIgnoreCase)))
                .IsFalse();

            // FileBrowserRules.Check refuses share answer before FileExists.
            FileBrowserParameters openParams = new(FileBrowserMode.Open);
            CommandError? answerErr = FileBrowserRules.Check(openParams, new FileBrowserResult([shareFile]),
                CommandOrigin.Ui, sample.Composition.Files);
            await Assert.That(answerErr).IsNotNull();
            await Assert.That(answerErr!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(answerErr.Value.Message).Contains(BaseSettings.AccessNetworkPaths);
            await Assert.That(probe.Calls.Any(static c => c.Contains("server", StringComparison.OrdinalIgnoreCase)))
                .IsFalse();

            // Turn switch on: files.list succeeds through probe; caller Deny still refuses with NetworkDenied (even
            // when an agent answers!).
            await sample.SetSettingAsPersonAsync(BaseSettings.AccessNetworkPaths, "true", "application");
            JsonCommandAnswer okList = await sample.Composition.Commands.RunJsonAsync("files.list",
                Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { path = shareFolder })), CommandOrigin.Ui,
                new(), CancellationToken.None);
            await Assert.That(okList.Ok).IsTrue();

            FileBrowserParameters denyParams = new(FileBrowserMode.Open) { Network = NetworkPermission.Deny };
            CommandError? uiDeny = FileBrowserRules.Check(denyParams, new FileBrowserResult([shareFile]),
                CommandOrigin.Ui, sample.Composition.Files);
            CommandError? agentDeny = FileBrowserRules.Check(denyParams, new FileBrowserResult([shareFile]),
                CommandOrigin.Rest, sample.Composition.Files);
            await Assert.That(uiDeny!.Value.Code).IsEqualTo(CommandErrorCode.NotAllowed);
            await Assert.That(uiDeny.Value.Message).IsEqualTo(AgentFileAccess.NetworkDenied(shareFile));
            await Assert.That(agentDeny!.Value.Message).IsEqualTo(AgentFileAccess.NetworkDenied(shareFile));

            // Agent ui.popup.open with network:"deny" is normalized to followSwitch.
            string openJson = JsonSerializer.Serialize(new
            {
                type = BasePopups.FileBrowser.Id,
                parameters = new { mode = "open", network = "deny" },
            });
            (int openStatus, JsonDocument openDoc) = await sample.PostCommandAsync("ui.popup.open", openJson);
            using (openDoc)
            {
                await Assert.That(openStatus).IsEqualTo(200);
            }

            OpenPopup top = sample.Composition.Popups.Stack.Value.Stack[^1];
            FileBrowserParameters? stored = JsonSerializer.Deserialize<FileBrowserParameters>(
                top.ParametersJson, BaseJson.Options);
            await Assert.That(stored!.Network).IsEqualTo(NetworkPermission.FollowSwitch);
        }
    }
}
