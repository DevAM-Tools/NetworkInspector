// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>What a loaded plugin's record says: identity, path, time, instance, and contributions by kind.</summary>
internal sealed class PluginLoaderContributionTests
{
    #region Constants

    private static readonly string[] _ProtocolNames = ["sample", "sample.post"];

    #endregion

    #region Record

    [Test]
    public async Task TheSampleRecordNamesItsContributionsByKind()
    {
        using LoaderHarness harness = new("contributions");
        string folder = harness.Folder.FilePath("plugins");
        string path = TestPluginFiles.CopyInto(TestPluginFiles.Sample, folder);

        // The standard protocols come first, as they do in every application; the sample then joins their tables.
        ScriptedPlugin standard = new("Test.Standard", static builder => builder.AddStackContribution(static stack => stack
            .RegisterStandardProtocols()));
        PluginLoadReport report = await harness.LoadAsync([folder], [standard]);

        PluginRecord sample = report.Plugins.Single(static record => record.Identity.Name == "Sample.Protocol");
        await Assert.That(sample.State).IsEqualTo(PluginState.Loaded);
        await Assert.That(sample.Identity.Version).IsEqualTo("0.1.0");
        await Assert.That(sample.Identity.Kinds).IsEquivalentTo(["networkinspector"]);
        await Assert.That(sample.Identity.BuiltIn).IsFalse();
        await Assert.That(sample.LoadTime).IsGreaterThan(TimeSpan.Zero);
        await Assert.That(sample.Identity.Path).IsEqualTo(Path.GetFullPath(path));
        await Assert.That(sample.Instance).IsNotNull();

        await Assert.That(_Names(sample, NetworkInspectorContributionKinds.Protocol)).IsEquivalentTo(_ProtocolNames);
        await Assert.That(_Names(sample, NetworkInspectorContributionKinds.Heuristic)).IsEquivalentTo(["sample.heuristic"]);
        await Assert.That(_Names(sample, NetworkInspectorContributionKinds.PostParser)).IsEquivalentTo(["sample.post"]);
        await Assert.That(_Names(sample, NetworkInspectorContributionKinds.Source)).IsEquivalentTo(["SampleGen"]);
        await Assert.That(_Names(sample, NetworkInspectorContributionKinds.Exporter)).IsEquivalentTo(["SampleText"]);
        await Assert.That(_Names(sample, NetworkInspectorContributionKinds.Setting)).IsEquivalentTo(["sample.greeting"]);
        await Assert.That(sample.Contributions.Select(static entry => entry.Kind).Distinct().Count()).IsEqualTo(6);
        await Assert.That(sample.Contributions.All(static entry => entry.Description.Length > 0)).IsTrue();
    }

    [Test]
    public async Task AFailedPluginHasNoInstanceAndNoContributions()
    {
        using LoaderHarness harness = new("contributions-failed");
        string folder = harness.Folder.FilePath("plugins");
        TestPluginFiles.CopyInto(TestPluginFiles.TestPlugins, folder);

        PluginLoadReport report = await harness.LoadAsync([folder]);

        PluginRecord failed = report.Plugins.Single(static record => record.Identity.Name == "Test.ConfigureThrows");
        await Assert.That(failed.Instance).IsNull();
        await Assert.That(failed.Contributions).IsEmpty();
        await Assert.That(failed.Reason).IsNotNull();
    }

    #endregion

    #region Helpers

    private static string[] _Names(PluginRecord record, ContributionKind kind) =>
        [.. record.Contributions.Where(entry => entry.Kind == kind).Select(static entry => entry.Name)];

    #endregion
}
