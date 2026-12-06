// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Network Inspector's plugin kind and its contribution kinds.</summary>
internal sealed class NetworkInspectorPluginsTests
{
    [Test]
    public async Task TheKindNeedsARegistry() =>
        await Assert.That(() => NetworkInspectorPlugins.Kind(null!)).Throws<ArgumentNullException>(); // deliberate null

    [Test]
    public async Task TheKindIsNamedNetworkInspectorAndCreatesTheRegistrysStagingBuilder()
    {
        using PluginRegistry registry = new();

        PluginKind kind = NetworkInspectorPlugins.Kind(registry);
        PluginIdentity identity = new("Test.Kind", "Kind", string.Empty, "1.0.0", string.Empty, ["networkinspector"], string.Empty, "P.Entry", false);
        IPluginBuilderStage builder = kind.CreateBuilder(identity, new ContributionRecorder("Test.Kind"));

        await Assert.That(kind.Name).IsEqualTo(NetworkInspectorPlugins.KindName);
        await Assert.That(NetworkInspectorPlugins.KindName).IsEqualTo("networkinspector");
        await Assert.That(kind.PluginInterface).IsEqualTo(typeof(IPlugin));
        await Assert.That(builder.GetType().Name).IsEqualTo("StagingBuilder");
        await Assert.That(builder).IsAssignableTo<IPluginBuilder>();
    }

    [Test]
    public async Task TheContributionKindsKeepTheWordsAndOrderOfThePluginList() =>
        await Assert.That(NetworkInspectorContributionKinds.All.Select(static kind => kind.Name))
            .IsEquivalentTo(["Protocol", "Heuristic", "PostParser", "Reassembly", "Setting", "Source", "Exporter"], CollectionOrdering.Matching);
}
