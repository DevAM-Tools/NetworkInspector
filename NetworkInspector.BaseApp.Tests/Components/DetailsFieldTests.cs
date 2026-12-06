// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The fields of a details template: the absent value, the Messages fields, and the tooltips of their
/// names.</summary>
public sealed class DetailsFieldTests
{
    [Test]
    [Arguments(null, "—")]
    [Arguments("", "—")]
    [Arguments("x", "x")]
    public async Task AbsentValuesShowADash(string? value, string expected) =>
        await Assert.That(DetailsField.Text(value)).IsEqualTo(expected);

    [Test]
    public async Task MessageDetailsListEveryFieldWithTheExceptionAndItsStackTrace()
    {
        DateTimeOffset first = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        MessageEntry entry = new(new MessageId(7), MessageType.Error, "plugin Sample: disk", "Disk slow\nsecond line", false,
            "InvalidOperationException: sample failure", 3, first, first.AddSeconds(5), "counter:1", false, "   at Sample.Fail()");

        IReadOnlyList<DetailsField> fields = MessagesPage.DetailsOf(entry, new(), TimeZoneInfo.Utc, "Counter 1 · Front door");

        await Assert.That(fields.Select(static field => field.Id)).IsEquivalentTo(
            ["type", "count", "first", "last", "source", "instance", "text", "exception", "stack"], CollectionOrdering.Matching);
        await Assert.That(fields.Select(static field => field.Label)).IsEquivalentTo(
            ["Type", "Count", "First", "Last", "Source", "Instance", "Text", "Exception", "Stack trace"], CollectionOrdering.Matching);
        await Assert.That(fields[0].Value).IsEqualTo("Error");
        await Assert.That(fields[1].Value).IsEqualTo("3");
        await Assert.That(fields[2].Value).IsEqualTo(DisplayFormat.Time(first, TimeZoneInfo.Utc));
        await Assert.That(fields[3].Value).IsEqualTo(DisplayFormat.Time(first.AddSeconds(5), TimeZoneInfo.Utc));
        await Assert.That(fields[4].Value).IsEqualTo("plugin Sample: disk");
        await Assert.That(fields[5]).IsEqualTo(new DetailsField("instance", "Instance", "Counter 1 · Front door",
            Tip: "The instance the message belongs to: its kind, its number, and its name"));
        await Assert.That(fields[6]).IsEqualTo(new DetailsField("text", "Text", "Disk slow\nsecond line", Long: true));
        await Assert.That(fields[7]).IsEqualTo(new DetailsField("exception", "Exception", "InvalidOperationException: sample failure", Long: true,
            Tip: "The exception chain, type and message per level; its stack frames follow below"));
        await Assert.That(fields[8]).IsEqualTo(new DetailsField("stack", "Stack trace", "   at Sample.Fail()", Long: true,
            Tip: "The stack frames of the exception: where in the code it happened"));
        await Assert.That(MessagesPage.KeyOf(entry)).IsEqualTo("7");
    }

    [Test]
    public async Task MessageWithoutExceptionSourceInstanceOrStackTraceShowsDashes()
    {
        DateTimeOffset now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        MessageEntry entry = new(new MessageId(1), MessageType.Info, "", "note", false, null, 1, now, now);

        IReadOnlyList<DetailsField> fields = MessagesPage.DetailsOf(entry, new(), TimeZoneInfo.Utc, null);

        await Assert.That(fields.Single(static field => field.Id == "source").Value).IsEqualTo("—");
        await Assert.That(fields.Single(static field => field.Id == "instance").Value).IsEqualTo("—");
        await Assert.That(fields.Single(static field => field.Id == "exception").Value).IsEqualTo("—");
        await Assert.That(fields.Single(static field => field.Id == "stack").Value).IsEqualTo("—");
    }

    [Test]
    public async Task MessageDetailsRefuseMissingArguments()
    {
        DateTimeOffset now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        MessageEntry entry = new(new MessageId(1), MessageType.Info, "", "note", false, null, 1, now, now);

        await Assert.That(() => MessagesPage.DetailsOf(null!, new(), TimeZoneInfo.Utc, null))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.DetailsOf(entry, null!, TimeZoneInfo.Utc, null))
            .Throws<ArgumentNullException>();
        await Assert.That(() => MessagesPage.DetailsOf(entry, new(), null!, null)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task GermanLabelsNameTheInstanceAndTheStackTrace()
    {
        DateTimeOffset now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        MessageEntry entry = new(new MessageId(1), MessageType.Info, "", "note", false, null, 1, now, now);

        IReadOnlyList<DetailsField> fields = MessagesPage.DetailsOf(entry, new BaseTextsGerman(), TimeZoneInfo.Utc,
            null);

        await Assert.That(fields.Single(static field => field.Id == "instance").Label).IsEqualTo("Instanz");
        await Assert.That(fields.Single(static field => field.Id == "stack").Label).IsEqualTo("Aufrufliste");
    }

    [Test]
    public async Task MessageNamesExceptTypeAndTextCarryTheirTooltipInBothLanguages()
    {
        DateTimeOffset now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
        MessageEntry entry = new(new MessageId(1), MessageType.Info, "", "note", false, null, 4, now, now);

        IReadOnlyList<DetailsField> fields = MessagesPage.DetailsOf(entry, new(), TimeZoneInfo.Utc, null);
        IReadOnlyList<DetailsField> german = MessagesPage.DetailsOf(entry, new BaseTextsGerman(), TimeZoneInfo.Utc,
            null);

        await Assert.That(fields.Where(static field => field.Tip is null).Select(static field => field.Id))
            .IsEquivalentTo(["type", "text"],
            CollectionOrdering.Matching);
        await Assert.That(fields.Single(static field => field.Id == "count").Tip)
            .IsEqualTo("Counts the arrivals of equal messages: an equal message adds to this entry instead of starting a new one");
        await Assert.That(german.Single(static field => field.Id == "count").Tip)
            .IsEqualTo("Zählt das Eintreffen gleicher Meldungen: eine gleiche Meldung zählt zu diesem Eintrag, statt einen neuen zu beginnen");
    }

    [Test]
    public async Task AFieldWithoutATipHasNoneAndTheTipTakesPartInEquality()
    {
        DetailsField plain = new("count", "Count", "4");
        DetailsField tipped = plain with { Tip = "Counts" };

        await Assert.That(plain.Tip).IsNull();
        await Assert.That(tipped).IsNotEqualTo(plain);
        await Assert.That(tipped).IsEqualTo(new DetailsField("count", "Count", "4", Tip: "Counts"));
    }
}

/// <summary>The details fields of Jobs, Commands, and Plugins: every field of a full entry, dashes for absent
/// values.</summary>
public sealed class ListPageDetailsTests
{
    /// <summary>A fixed instant.</summary>
    private static readonly DateTimeOffset _At = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task FailedJobListsEveryFieldWithItsFailure()
    {
        JobSnapshot job = new(new JobId(4), new JobRequest("Import", "Imports.", "uitest.import", "Sample", "rows"), JobState.Failed,
            JobEndReason.Failed, _At, _At, _At.AddSeconds(90), "InvalidOperationException: disk full", new(null, 0.4, 40, 100, 2));

        IReadOnlyList<DetailsField> fields = JobsPage.DetailsOf(job, new(), TimeZoneInfo.Utc);

        await Assert.That(fields.Select(static field => field.Label)).IsEquivalentTo(
            ["Name", "Description", "Owner", "State", "End reason", "Created", "Started", "Ended", "Count", "Rate", "Status", "Failure"],
            CollectionOrdering.Matching);
        await Assert.That(fields.Select(static field => field.Value)).IsEquivalentTo(["Import", "Imports.", "Sample", "failed", "failed",
            DisplayFormat.Time(_At, TimeZoneInfo.Utc), DisplayFormat.Time(_At, TimeZoneInfo.Utc), DisplayFormat.Time(_At
                .AddSeconds(90), TimeZoneInfo.Utc),
            "40 / 100 rows", "2/s rows", DetailsField.Absent, "InvalidOperationException: disk full"], CollectionOrdering.Matching);
        await Assert.That(fields[^1].Long).IsTrue();
    }

    [Test]
    public async Task GermanJobLabelsNameDescriptionCreatedAndEnded()
    {
        JobSnapshot job = new(new JobId(4), new JobRequest("Import", "", "uitest.import", "Sample"), JobState.Completed,
            JobEndReason.Completed, _At, _At, _At, null, new(null, null, 0, -1, 0));

        IReadOnlyList<DetailsField> fields = JobsPage.DetailsOf(job, new BaseTextsGerman(), TimeZoneInfo.Utc);

        await Assert.That(fields.Where(static field => field.Id is "description" or "created" or "ended").Select(static field => field.Label))
            .IsEquivalentTo(["Beschreibung", "Angelegt", "Beendet"], CollectionOrdering.Matching);
        await Assert.That(fields.Single(static field => field.Id == "description").Value).IsEqualTo("—");
    }

    [Test]
    public async Task JobDetailsRefuseNullArguments()
    {
        JobSnapshot job = new(new JobId(1), new JobRequest("Wait", "Waits.", "uitest.wait", "Sample"), JobState.Pending,
            JobEndReason.None, _At, null, null, null, new(null, null, 0, -1, 0));

        await Assert.That(() => JobsPage.DetailsOf(null!, new(), TimeZoneInfo.Utc)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.DetailsOf(job, null!, TimeZoneInfo.Utc)).Throws<ArgumentNullException>();
        await Assert.That(() => JobsPage.DetailsOf(job, new(), null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task PendingJobShowsDashesAndCountsWithoutTotal()
    {
        JobSnapshot pending = new(new JobId(1), new JobRequest("Wait", "Waits.", "uitest.wait", "Sample"), JobState.Pending,
            JobEndReason.None, _At, null, null, null, new(null, null, 0, -1, 0));
        JobSnapshot counting = pending with
        {
            State = JobState.Running,
            Started = _At,
            Request = pending.Request with { CountUnit = "steps" },
            Progress = new(null, null, 12, -1, 0),
        };

        IReadOnlyList<DetailsField> waiting = JobsPage.DetailsOf(pending, new(), TimeZoneInfo.Utc);
        IReadOnlyList<DetailsField> running = JobsPage.DetailsOf(counting, new(), TimeZoneInfo.Utc);

        await Assert.That(waiting.Where(static field => field.Id is "endReason" or "rate" or "started" or "ended" or "failure")
            .Select(static field => field.Value)).IsEquivalentTo(["—", "—", "—", "—", "—"], CollectionOrdering.Matching);
        await Assert.That(waiting.Single(static field => field.Id == "count").Value).IsEqualTo("0");
        await Assert.That(running.Single(static field => field.Id == "count").Value).IsEqualTo("12 steps");
        await Assert.That(running.Single(static field => field.Id == "started").Value).IsEqualTo(DisplayFormat.Time(_At,
            TimeZoneInfo.Utc));
    }

    [Test]
    public async Task RefusedCommandListsEveryPlainFieldAndLeavesTheParametersToTheirOwnField()
    {
        CommandLogEntry entry = new(12, _At, CommandOrigin.Rest, null, "sample.counter.add", CommandOutcome.Refused,
            CommandErrorCode.InvalidParameters, TimeSpan.FromMilliseconds(3), "{\"amount\":\"x\",\"note\":\"Grüße <b>\"}");

        IReadOnlyList<DetailsField> fields = CommandsPage.DetailsOf(entry, new(), TimeZoneInfo.Utc);

        await Assert.That(fields.Select(static field => field.Label)).IsEquivalentTo(
            ["No.", "Time", "Origin", "Target", "Command", "Outcome", "Duration"], CollectionOrdering.Matching);
        await Assert.That(fields.Select(static field => field.Value)).IsEquivalentTo(["12", DisplayFormat.Time(_At,
            TimeZoneInfo.Utc), "REST",
            "—", "sample.counter.add", "refused · InvalidParameters", "3 ms"], CollectionOrdering.Matching);
        await Assert.That(fields.Any(static field => field.Long)).IsFalse();
        await Assert.That(() => CommandsPage.DetailsOf(null!, new(), TimeZoneInfo.Utc)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task JobNamesOwnerCountAndRateCarryTheirTooltip()
    {
        JobSnapshot job = new(new JobId(4), new JobRequest("Import", "Imports.", "uitest.import", "Sample", "rows"), JobState.Running,
            JobEndReason.None, _At, _At, null, null, new(null, 0.4, 40, 100, 2));

        IReadOnlyList<DetailsField> fields = JobsPage.DetailsOf(job, new(), TimeZoneInfo.Utc);

        await Assert.That(fields.Where(static field => field.Tip is not null).Select(static field => field.Id))
            .IsEquivalentTo(
            ["owner", "count", "rate"], CollectionOrdering.Matching);
        await Assert.That(fields.Single(static field => field.Id == "owner").Tip).IsEqualTo("Who started the job");
        await Assert.That(fields.Single(static field => field.Id == "count").Tip).IsEqualTo("What the job counted so far, with its total when it knows one");
    }

    [Test]
    public async Task CommandNamesOriginTargetOutcomeAndDurationCarryTheirTooltipInBothLanguages()
    {
        CommandLogEntry entry = new(12, _At, CommandOrigin.Ui, "counter:1", "sample.counter.add", CommandOutcome.Ok, null,
            TimeSpan.FromMilliseconds(3), "{}");

        IReadOnlyList<DetailsField> fields = CommandsPage.DetailsOf(entry, new(), TimeZoneInfo.Utc);
        IReadOnlyList<DetailsField> german = CommandsPage.DetailsOf(entry, new BaseTextsGerman(), TimeZoneInfo.Utc);

        await Assert.That(fields.Where(static field => field.Tip is not null).Select(static field => field.Id))
            .IsEquivalentTo(
            ["origin", "target", "outcome", "duration"], CollectionOrdering.Matching);
        await Assert.That(fields.Single(static field => field.Id == "outcome").Tip)
            .IsEqualTo("How the call ended, with the error code when it did not end ok");
        await Assert.That(german.Single(static field => field.Id == "outcome").Tip)
            .IsEqualTo("Wie der Aufruf endete, mit dem Fehlercode, wenn er nicht ok endete");
    }
}
