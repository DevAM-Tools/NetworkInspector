// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The license and plugin commands: explicit acceptance by agents, texts, marks, and the plugin
/// list.</summary>
[Category(
    "Slow")] // Slow by design: every test composes the whole core with a settings folder, a log file, and a plugin scan.
internal sealed class LicenseCommandTests
{
    [Test, Property("Card", "TEST-LICENSE-AGENT-NO-IMPLICIT")]
    public async Task AgentNeedsAnExplicitValidHash()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            TestComposition.WithTestKindOnly);
        string hash = core.Licenses.Hash;

        JsonCommandAnswer missing = await core.Commands.Run("license.accept");
        JsonCommandAnswer shortHash = await core.Commands.Run("license.accept", Invariant($"{{\"hash\":\"{hash[..63]}\"}}"));
        JsonCommandAnswer upper = await core.Commands.Run("license.accept", Invariant($"{{\"hash\":\"{hash.ToUpperInvariant()}\"}}"));
        JsonCommandAnswer list = await core.Commands.Run("messages.list", options: new CommandCallOptions(Confirm: true));

        await Assert.That(Expect.Error(missing).Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(Expect.Error(missing).Parameter).IsEqualTo("hash");
        await Assert.That(Expect.Error(shortHash).Parameter).IsEqualTo("hash");
        await Assert.That(Expect.Error(upper).Parameter).IsEqualTo("hash");
        await Assert.That(Expect.Error(list).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That(core.Licenses.State).IsEqualTo(LicenseGateState.Closed);
        await Assert.That(Directory.GetFiles(Path.Combine(folder.Path, "licenses"), "accepted-*").Length).IsEqualTo(0);
    }

    [Test]
    public async Task BeforeAcceptanceOnlyTheReachableCommandsAnswer()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            TestComposition.WithTestKindOnly);

        JsonCommandAnswer messages = await core.Commands.Run("messages.list");
        CommandResult<LicenseReadResult> read = await core.Commands.Run(LicenseCommands.Read);
        CommandResult<ReadPage<PluginItem>> plugins = await core.Commands.Run(PluginCommands.List);
        CommandResult<LicenseAcceptResult> accepted = await core.Commands.Run(LicenseCommands.Accept,
            new LicenseAcceptParameters(read.Value!.Hash));
        JsonCommandAnswer afterwards = await core.Commands.Run("messages.list");

        await Assert.That(Expect.Error(messages).Code).IsEqualTo(CommandErrorCode.LicenseNotAccepted);
        await Assert.That(read.Value.HashShort).IsEqualTo(LicenseHash.Short(core.Licenses.Hash));
        await Assert.That(read.Value.Entries.Count).IsEqualTo(2);
        await Assert.That(plugins.IsOk).IsTrue();
        await Assert.That(accepted.Value!.State).IsEqualTo(LicenseGateState.Accepted);
        await Assert.That(afterwards.Ok).IsTrue();
    }

    [Test]
    public async Task TextUnknownIsNotFound()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            TestComposition.WithTestKindOnly);

        CommandResult<LicenseTextResult> known = await core.Commands.Run(LicenseCommands.Text,
            new LicenseTextParameters("Test.Component", "2.1.0"));
        CommandResult<LicenseTextResult> unknown = await core.Commands.Run(LicenseCommands.Text,
            new LicenseTextParameters("Test.Component", "9.9.9"));

        await Assert.That(known.Value!.Text).IsEqualTo("Apache License text of the component.");
        await Assert.That(unknown.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "No license entry Test.Component 9.9.9.", "name"));
    }

    [Test]
    public async Task LicenseItemPluginItemAndTextResultMarkTheirTexts()
    {
        string[] license = PipelineRuns.UntrustedMembers(typeof(LicenseItem));
        string[] plugin = PipelineRuns.UntrustedMembers(typeof(PluginItem));
        string[] text = PipelineRuns.UntrustedMembers(typeof(LicenseTextResult));

        await Assert.That(license).IsEquivalentTo(["Holder", "License", "Link", "Name", "RequiredBy", "Version"], CollectionOrdering.Matching);
        await Assert.That(plugin).IsEquivalentTo(["License", "Name", "Path", "Reason", "RequiresHost", "UiName", "Version"], CollectionOrdering.Matching);
        await Assert.That(text).IsEquivalentTo(["Text"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task PluginListCarriesRequiresHostAndFaults()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, static builder =>
            TestComposition.WithTestKind(builder, static kinds =>
        {
            kinds.AddBuiltIn<NeedsNewerHostPlugin>();
            kinds.AddBuiltIn<PathsPlugin>();
        }));

        CommandResult<ReadPage<PluginItem>> list = await core.Commands.Run(PluginCommands.List);

        PluginItem needs = list.Value!.Entries.Single(static item => item.Name == "Test.NeedsNewerHost");
        await Assert.That(needs.State).IsEqualTo(PluginState.Skipped);
        await Assert.That(needs.Reason).IsEqualTo("needs Test Application 2.0.0 or newer, this is 1.0.0");
        await Assert.That(needs.RequiresHost).IsEqualTo("2.0.0 ≤ host");
        await Assert.That(needs.Version).IsEqualTo("1.0.0");
        await Assert.That(list.Value.Entries.Single(static item => item.Name == "Test.Paths").Faults).IsEqualTo(0);
    }
}
