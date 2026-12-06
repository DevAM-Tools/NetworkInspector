// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The recorder: kind names, record order, discard, a late record, and a discard racing a record.</summary>
internal sealed class ContributionRecorderTests
{
    /// <summary>A kind of the tests.</summary>
    private static readonly ContributionKind _Page = new("page");

    [Test]
    public async Task ABlankKindNameIsRefused()
    {
        ContributionRecorder recorder = new("Test.Recorder");

        await Assert.That(() => recorder.Record(new ContributionKind(" "), "x", string.Empty))
            .Throws<ArgumentException>();
        await Assert.That(() => recorder.Record(default, "x", string.Empty)).Throws<ArgumentException>();
    }

    [Test]
    public async Task TheRecordOrderIsKept()
    {
        ContributionRecorder recorder = new("Test.Recorder");

        recorder.Record(_Page, "b", "second kind first");
        recorder.Record(new ContributionKind("command"), "a", string.Empty);
        recorder.Record(_Page, "c", string.Empty);

        await Assert.That(recorder.Snapshot().Select(static entry => entry.Kind.Name + ":" + entry.Name))
            .IsEquivalentTo(["page:b", "command:a", "page:c"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ADiscardEmptiesTheSnapshotAndDropsLateRecords()
    {
        ContributionRecorder recorder = new("Test.Recorder");
        recorder.Record(_Page, "a", string.Empty);

        recorder.Discard();
        recorder.Record(_Page, "late", string.Empty);

        await Assert.That(recorder.Snapshot()).IsEmpty();
        await Assert.That(() => recorder.OnCommit(static () => { })).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task ARecordAndADiscardFromTwoThreadsNeverThrow()
    {
        // The race of an abandoned configure call: a late Record on a pool thread while the loading thread discards.
        for (int round = 0; round < 1_000; round++)
        {
            ContributionRecorder recorder = new("Test.Race");
            using Barrier barrier = new(2);
            Task writer = Task.Run(() =>
            {
                barrier.SignalAndWait();
                for (int index = 0; index < 8; index++)
                {
                    recorder.Record(_Page, "p" + index.ToString(CultureInfo.InvariantCulture), string.Empty);
                }
            });
            barrier.SignalAndWait();
            recorder.Discard();
            await writer;

            await Assert.That(recorder.Snapshot()).IsEmpty();
        }
    }
}
