// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>The catalog of the jobs library: the agreed values and the hit sentence the library writes.</summary>
internal sealed class JobsLimitsTests
{
    #region Catalog

    [Test]
    public async Task TheCatalogHasNoDuplicateKeys()
    {
        IReadOnlyList<LimitCatalogProblem> problems = LimitCatalog.Check(JobsLimits.All);

        await Assert.That(problems).IsEmpty();
        await Assert.That(JobsLimits.All.Select(definition => definition.Key))
            .IsEquivalentTo(["jobs.maxActive", "jobs.maxQueued", "jobs.endedKept", "jobs.stopWait", "jobs.textLength"]);
    }

    [Test]
    public async Task TheDefaultsAndRangesAreTheAgreedValues()
    {
        LimitDefinition maxActive = JobsLimits.MaxActive;
        LimitDefinition maxQueued = JobsLimits.MaxQueued;
        LimitDefinition endedKept = JobsLimits.EndedKept;
        LimitDefinition stopWait = JobsLimits.StopWait;
        LimitDefinition textLength = JobsLimits.TextLength;

        await Assert.That(maxActive.Default).IsEqualTo(128L);
        await Assert.That(maxActive.Minimum).IsEqualTo(1L);
        await Assert.That(maxActive.Maximum).IsEqualTo(10_000L);
        await Assert.That(maxActive.AllowOff).IsTrue();
        await Assert.That(maxQueued.Default).IsEqualTo(1_000L);
        await Assert.That(maxQueued.Minimum).IsEqualTo(0L);
        await Assert.That(maxQueued.Maximum).IsEqualTo(1_000_000L);
        await Assert.That(maxQueued.AllowOff).IsTrue();
        await Assert.That(endedKept.Default).IsEqualTo(1_000L);
        await Assert.That(endedKept.Minimum).IsEqualTo(1L);
        await Assert.That(endedKept.Maximum).IsEqualTo(1_000_000L);
        await Assert.That(endedKept.AllowOff).IsTrue();
        await Assert.That(stopWait.Default).IsEqualTo(30_000L);
        await Assert.That(stopWait.Minimum).IsEqualTo(1_000L);
        await Assert.That(stopWait.Maximum).IsEqualTo(3_600_000L);
        await Assert.That(stopWait.AllowOff).IsTrue();
        await Assert.That(textLength.Default).IsEqualTo(2_000L);
        await Assert.That(textLength.Minimum).IsEqualTo(100L);
        await Assert.That(textLength.Maximum).IsEqualTo(1_000_000L);
        await Assert.That(textLength.AllowOff).IsTrue();
    }

    #endregion

    #region Hit sentence

    [Test]
    public async Task TheChangeHintEndsWithAPeriodAndNamesTheKey()
    {
        // The hint is internal; the sentence of a trim shows it as callers see it.
        LimitWriter writer = new(JobsLimits.EndedKept);
        _ = writer.TrySet(LimitValue.Of(1), out _);
        await using JobManager jobs = new(TimeProvider.System, writer.Limit);
        List<string> sentences = [];
        TaskCompletionSource hit = new(TaskCreationOptions.RunContinuationsAsynchronously);
        jobs.LimitHit += (_, sentence) =>
        {
            sentences.Add(sentence);
            _ = hit.TrySetResult();
        };

        // The second end trims; LimitHit follows that job's Completion, so the test waits for the hit itself.
        for (int index = 0; index < 2; index++)
        {
            _ = jobs.TryStart(new JobRequest("Short", "", "test.short", "Tests"), static _ => ValueTask.CompletedTask, out JobHandle? job,
                out _);
            await job!.Completion;
        }

        await hit.Task.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(sentences).Count().IsEqualTo(1);
        await Assert.That(sentences[0]).EndsWith(
            "Change the setting jobs.endedKept, or the value the application passes when it creates the job manager.");
        await Assert.That(sentences[0]).Contains("(setting jobs.endedKept)");
    }

    #endregion
}
