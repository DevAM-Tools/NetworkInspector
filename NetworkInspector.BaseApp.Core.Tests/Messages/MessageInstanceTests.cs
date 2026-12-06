// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>Code tests of messages that name an instance: the form check, the instance in the key that counts repeats,
/// and the
/// instance filter, name, and cursor of <c>messages.list</c> and <c>jobs.list</c>.</summary>
internal sealed class MessageInstanceTests
{
    #region Helpers

    /// <summary>A hub with the default limits and no log.</summary>
    /// <param name="textSize">The value of messages.textSize, or null for the default.</param>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub(string? textSize = null) => new(new ManualTimeProvider(), TestLimits.Live(
        BaseAppLimits.MessagesEntries),
        TestLimits.Live(BaseAppLimits.MessagesTextSize, textSize), null);

    #endregion

    #region The hub

    [Test]
    [Arguments("counter 1")]
    [Arguments("counter:")]
    [Arguments(":1")]
    [Arguments("a:b:c")]
    [Arguments("Counter:1")]
    public async Task AMalformedInstanceIsABugOfTheEmitter(string instance)
    {
        MessageHub hub = _Hub();

        await Assert.That(() => hub.Emit(MessageType.Info, "s", "t", instance)).Throws<ArgumentException>();
        await Assert.That(hub.Read()).IsEmpty();
    }

    [Test]
    public async Task EqualTextsOfTwoInstancesAreTwoEntriesAndRepeatsCountPerInstance()
    {
        MessageHub hub = _Hub();

        hub.Emit(MessageType.Info, "s", "Counting started.", "counter:1");
        hub.Emit(MessageType.Info, "s", "Counting started.", "counter:1");
        hub.Emit(MessageType.Info, "s", "Counting started.", "counter:2");
        hub.Emit(MessageType.Info, "s", "Counting started.", (string?)null);
        hub.Emit(MessageType.Info, "s", "Counting started.");
        MessageEntry[] entries = [.. hub.Read()];

        await Assert.That(entries.Select(static entry => (entry.Instance, entry.Count)).ToArray())
            .IsEquivalentTo([((string?)null, 2L), ("counter:2", 1L), ("counter:1", 2L)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AShortenedTextKeepsItsInstanceApart()
    {
        MessageHub hub = _Hub("256 B");
        string text = new('x', 400);

        hub.Emit(MessageType.Warning, "s", text, "counter:1");
        hub.Emit(MessageType.Warning, "s", text, "counter:1");
        hub.Emit(MessageType.Warning, "s", text, "counter:2");
        MessageEntry[] entries = [.. hub.Read()];

        await Assert.That(entries.Length).IsEqualTo(2);
        await Assert.That(entries.All(static entry => entry.Shortened)).IsTrue();
        await Assert.That(entries.Single(static entry => entry.Instance == "counter:1").Count).IsEqualTo(2);
    }

    #endregion

    #region The lists

    [Test]
    public async Task MessagesListNarrowsNamesAndBindsTheCursorToTheFilter()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _ = harness.Targets.TryAdd(new TargetInstanceId("counter", "1"), new InstanceFace("Front door", 4), out _);
        harness.Messages.Emit(MessageType.Info, "s", "one", "counter:1");
        harness.Messages.Emit(MessageType.Error, "s", "two", "counter:1");
        harness.Messages.Emit(MessageType.Info, "s", "gone", "counter:9");
        harness.Messages.Emit(MessageType.Info, "s", "none");

        CommandResult<ReadPage<MessageItem>> one = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            Instance: "counter:1"));
        CommandResult<ReadPage<MessageItem>> errorsOfOne = await pipeline.Run(MessageCommands.List,
            new MessageListParameters([MessageType.Error], Instance: "counter:1"));
        CommandResult<ReadPage<MessageItem>> all = await pipeline.Run(MessageCommands.List, new());
        CommandResult<ReadPage<MessageItem>> paged = await pipeline.Run(MessageCommands.List, new MessageListParameters(
            PageSize: 1, Instance: "counter:1"));
        CommandResult<ReadPage<MessageItem>> otherFilter = await pipeline.Run(MessageCommands.List,
            new MessageListParameters(PageSize: 1, Cursor: paged.Value!
                .Cursor)); // Two rows, page size 1: a cursor follows.

        await Assert.That(one.Value!.Entries.Select(static item => item.Text).ToArray()).IsEquivalentTo(["two", "one"],
            CollectionOrdering.Matching);
        await Assert.That(one.Value.Entries.All(static item => item.InstanceName == "Front door")).IsTrue();
        await Assert.That(errorsOfOne.Value!.Entries.Single().Text).IsEqualTo("two");
        await Assert.That(all.Value!.Entries.Single(static item => item.Text == "gone").InstanceName).IsNull();
        await Assert.That(all.Value.Entries.Single(static item => item.Text == "gone").Instance).IsEqualTo("counter:9");
        await Assert.That(all.Value.Entries.Single(static item => item.Text == "none").Instance).IsNull();
        await Assert.That(otherFilter.Error.Parameter).IsEqualTo("cursor");
    }

    [Test]
    public async Task JobsListNarrowsNamesAndBindsTheCursorToTheFilter()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        _ = harness.Targets.TryAdd(new TargetInstanceId("counter", "1"), new InstanceFace("Front door", 4), out _);
        foreach (string? instance in (string?[])["counter:1", "counter:1", "counter:9", null])
        {
            _ = harness.Jobs.TryStart(new JobRequest("Job", "A job.", "test", "Test Owner") { Instance = instance }, static _ => ValueTask
                .CompletedTask,
                out JobHandle? job, out _);
            await job!.Completion; // True above: every instance of the loop is well formed.
        }

        CommandResult<ReadPage<JobItem>> one = await pipeline.Run(JobCommands.List, new JobListParameters("counter:1"));
        CommandResult<ReadPage<JobItem>> all = await pipeline.Run(JobCommands.List, new());
        CommandResult<ReadPage<JobItem>> paged = await pipeline.Run(JobCommands.List, new JobListParameters("counter:1",
            PageSize: 1));
        CommandResult<ReadPage<JobItem>> otherFilter = await pipeline.Run(JobCommands.List, new JobListParameters(
            PageSize: 1, Cursor: paged.Value!.Cursor));
        CommandResult<JobItem> read = await pipeline.Run(JobCommands.Read, new JobIdParameters(one.Value!.Entries[0]
            .Id));

        await Assert.That(one.Value.Entries.Count).IsEqualTo(2);
        await Assert.That(one.Value.Entries.All(static item => item.Instance == "counter:1" && item.InstanceName == "Front door"))
            .IsTrue();
        await Assert.That(all.Value!.Entries.Count(static item => item.Instance == "counter:9" && item.InstanceName is null))
            .IsEqualTo(1);
        await Assert.That(all.Value.Entries.Count(static item => item.Instance is null && item.InstanceName is null))
            .IsEqualTo(1);
        await Assert.That(otherFilter.Error.Parameter).IsEqualTo("cursor");
        await Assert.That(read.Value!.InstanceName).IsEqualTo("Front door");
    }

    #endregion
}
