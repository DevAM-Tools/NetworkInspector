// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Actions;

/// <summary>The base actions: <c>base.jobs.clearEnded</c> as the start publishes it, its state before and after a job
/// ended, and an
/// application that takes its id.</summary>
internal sealed class BaseActionsTests
{
    /// <summary>A wait long enough for a slow machine.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    [Test]
    public async Task ClearEndedIsDisabledUntilAJobEnded()
    {
        await using CoreHarness harness = new();
        BaseTexts english = new();
        BaseTextsGerman german = new();
        harness.Texts.Add(english, "Base");
        harness.Texts.AddTranslation<BaseTexts>("de", german, "Base");

        ActionState before = BaseActions.ClearEndedState(harness.Jobs);
        _ = harness.Jobs.TryStart(new JobRequest("Quick", "Ends at once.", "test", "Test Owner"), static _ => ValueTask.CompletedTask,
            out JobHandle? job, out _);
        await job!.Completion.WaitAsync(_Wait); // Non-null: the manager has room for one job.
        ActionState after = BaseActions.ClearEndedState(harness.Jobs);

        await Assert.That(before.Enabled).IsFalse();
        await Assert.That(before.Reason?.Resolve(harness.Texts, "en")).IsEqualTo("No ended jobs");
        await Assert.That(before.Reason?.Resolve(harness.Texts, "de")).IsEqualTo("Keine beendeten Aufträge");
        await Assert.That(after).IsEqualTo(new());
    }

    [Test]
    public async Task TheStartPublishesClearEndedWithoutKindOwnerBase()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);

        ActionEntry entry = core.Actions.Read(null).Single(static action => action.Definition.Id == "base.jobs.clearEnded");

        await Assert.That(entry.Owner).IsEqualTo("Base");
        await Assert.That(entry.PluginName).IsNull();
        await Assert.That(entry.Definition.SubjectKind).IsNull();
        await Assert.That(entry.Definition.CommandName).IsEqualTo("jobs.clearEnded");
        await Assert.That(entry.Definition.Parameters(new Subject("job", "1"))).IsEqualTo("{}");
        await Assert.That(entry.Definition.Label.Resolve(core.Texts, "en")).IsEqualTo("Clear ended jobs");
        await Assert.That(entry.Definition.Tooltip.Resolve(core.Texts, "de")).IsEqualTo("Entfernt die Aufträge, die beendet sind");
    }

    [Test]
    public async Task AnApplicationActionWithTheBaseIdRefusesTheStartNamingBothOwners()
    {
        using TempFolder folder = new();

        CoreStartResult start = await TestComposition.StartAsync(folder.Path, static builder => builder.Actions
            .AddAction(new ActionDefinition(
            "base.jobs.clearEnded", LocalText.Fixed("Mine"), null, LocalText.Fixed("Mine"), null, "jobs.clearEnded", static _ => "{}")));

        await Assert.That(start.Composition).IsNull();
        await Assert.That(start.ExitCode).IsEqualTo(1);
        await Assert.That(start.Problem).StartsWith("The action base.jobs.clearEnded of Base is defined already by Test Application.");
    }

    [Test]
    public async Task RegisterRefusesNulls()
    {
        await using CoreHarness harness = new();

        await Assert.That(() => BaseActions.Register(null!, harness.Jobs)).Throws<ArgumentNullException>();
        await Assert.That(() => BaseActions.Register(harness.Actions, null!)).Throws<ArgumentNullException>();
    }
}
