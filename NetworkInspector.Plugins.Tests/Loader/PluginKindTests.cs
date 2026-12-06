// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>A plugin kind checks its name and interface when it is declared and forwards builder creation and
/// configuration.</summary>
internal sealed class PluginKindTests
{
    #region Helpers

    /// <summary>A builder that records whether it was configured.</summary>
    public sealed class StageBuilder : IPluginBuilderStage
    {
        /// <summary>The value the module wrote.</summary>
        public string? Configured { get; set; }

        /// <inheritdoc/>
        public void Commit()
        {
        }

        /// <inheritdoc/>
        public void Discard()
        {
        }
    }

    /// <summary>A plugin contract over the stage builder.</summary>
    public interface IStagePlugin : IPluginModule<StageBuilder>;

    /// <summary>A plugin of the contract.</summary>
    public sealed class StagePlugin : IStagePlugin
    {
        /// <inheritdoc/>
        public void Configure(StageBuilder builder) => builder.Configured = "configured";
    }

    /// <summary>A class used where an interface belongs.</summary>
    public sealed class ClassModule : IPluginModule<StageBuilder>
    {
        /// <inheritdoc/>
        public void Configure(StageBuilder builder)
        {
        }
    }

    /// <summary>An identity for the factory.</summary>
    private static PluginIdentity _Identity() =>
        new("Test.Kind", "Test kind", string.Empty, "1.0.0", string.Empty, ["stage"], "/plugins/test.dll", "Test.Kind.Plugin", BuiltIn: false);

    #endregion

    [Test]
    public async Task ANameWithUpperCaseIsRefused() =>
        await Assert.That(() => new PluginKind<IStagePlugin, StageBuilder>("Stage", static (_, _) => new StageBuilder()))
            .Throws<ArgumentException>();

    [Test]
    public async Task ANameOf64CharactersIsAcceptedAnd65Refused()
    {
        string name64 = "a" + new string('b', 63);

        await Assert.That(new PluginKind<IStagePlugin, StageBuilder>(name64, static (_, _) => new StageBuilder()).Name)
            .IsEqualTo(name64);
        await Assert.That(() => new PluginKind<IStagePlugin, StageBuilder>(name64 + "c", static (_, _) =>
            new StageBuilder())).Throws<ArgumentException>();
        await Assert.That(() => new PluginKind<IStagePlugin, StageBuilder>("1stage", static (_, _) => new StageBuilder()))
            .Throws<ArgumentException>();
        await Assert.That(() => new PluginKind<IStagePlugin, StageBuilder>(string.Empty, static (_, _) =>
            new StageBuilder())).Throws<ArgumentException>();
    }

    [Test]
    public async Task ANonInterfaceIsRefused() =>
        await Assert.That(() => new PluginKind<ClassModule, StageBuilder>("stage", static (_, _) => new StageBuilder()))
            .Throws<ArgumentException>();

    [Test]
    public async Task CreateBuilderPassesIdentityAndRecorder()
    {
        PluginIdentity? seenIdentity = null;
        ContributionRecorder? seenRecorder = null;
        StageBuilder created = new();
        PluginKind kind = new PluginKind<IStagePlugin, StageBuilder>("stage", (identity, recorder) =>
        {
            seenIdentity = identity;
            seenRecorder = recorder;
            return created;
        });
        PluginIdentity identity = _Identity();
        ContributionRecorder recorder = new("Test.Kind");

        IPluginBuilderStage builder = kind.CreateBuilder(identity, recorder);

        await Assert.That(builder).IsSameReferenceAs(created);
        await Assert.That(seenIdentity).IsSameReferenceAs(identity);
        await Assert.That(seenRecorder).IsSameReferenceAs(recorder);
        await Assert.That(kind.PluginInterface).IsEqualTo(typeof(IStagePlugin));
    }

    [Test]
    public async Task AFactoryReturningNullFailsWithTheKindName()
    {
        PluginKind kind = new PluginKind<IStagePlugin, StageBuilder>("stage", static (_, _) => null!); // deliberate null

        await Assert.That(() => kind.CreateBuilder(_Identity(), new ContributionRecorder("Test.Kind")))
            .Throws<InvalidOperationException>().WithMessage("The builder factory of kind 'stage' returned null.");
    }

    [Test]
    public async Task ConfigureCallsTheKindsConfigure()
    {
        PluginKind kind = new PluginKind<IStagePlugin, StageBuilder>("stage", static (_, _) => new StageBuilder());
        StageBuilder builder = new();

        kind.Configure(new StagePlugin(), builder);

        await Assert.That(builder.Configured).IsEqualTo("configured");
    }
}
