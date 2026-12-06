// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using GalleryRow = Sample.Application.Pages.GalleryRow;
using GalleryRows = Sample.Application.Pages.GalleryRows;
using SamplePopups = Sample.Application.Popups.SamplePopups;

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The commands behind the sample's Demo pages: <c>sample.messages.emit</c> with a type and an exception,
/// <c>sample.job.fail</c>,
/// and the page list with the rail group.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class SampleDemoCommandTests
{
    [Test]
    public async Task UnknownMessageTypeIsRefusedNamingType()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int status, JsonDocument answer) = await sample.PostCommandAsync("sample.messages.emit", "{\"text\":\"x\",\"count\":1,\"type\":\"fatal\"}");
        using (answer)
        {
            JsonElement error = answer.RootElement.GetProperty("error");
            await Assert.That(status).IsNotEqualTo(200);
            await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
            await Assert.That(error.GetProperty("message").GetString()).IsEqualTo("type must be info, warning, or error.");
        }
    }

    [Test]
    public async Task TypeAndExceptionReachTheMessages()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int warned, JsonDocument warning) = await sample.PostCommandAsync("sample.messages.emit", "{\"text\":\"demo warning\",\"count\":1,\"type\":\"warning\"}");
        warning.Dispose();
        (int failed, JsonDocument error) = await sample.PostCommandAsync("sample.messages.emit",
            "{\"text\":\"demo error\",\"count\":2,\"distinct\":true,\"type\":\"error\",\"exception\":true}");
        error.Dispose();
        (int informed, JsonDocument info) = await sample.PostCommandAsync("sample.messages.emit", "{\"text\":\"demo info\",\"count\":1}");
        info.Dispose();

        IReadOnlyList<MessageEntry> messages = sample.Composition.Messages.Read();
        MessageEntry shownWarning = messages.Single(static message => message.Text == "demo warning");
        MessageEntry[] errors = [.. messages.Where(static message => message.Text.StartsWith("demo error ", StringComparison
            .Ordinal))];
        MessageEntry shownInfo = messages.Single(static message => message.Text == "demo info");
        await Assert.That((warned, failed, informed)).IsEqualTo((200, 200, 200));
        await Assert.That(shownWarning.Type).IsEqualTo(MessageType.Warning);
        await Assert.That(shownWarning.ExceptionText).IsNull();
        await Assert.That(errors.Length).IsEqualTo(2);
        await Assert.That(errors.All(static message => message.Type == MessageType.Error)).IsTrue();
        await Assert.That(errors.All(static message => message.ExceptionText!.Contains("Demo failure raised by sample.messages.emit.", StringComparison.Ordinal)))
            .IsTrue();
        await Assert.That(shownInfo.Type).IsEqualTo(MessageType.Info);
    }

    [Test]
    public async Task FailingDemoJobFailsAfterThreeStepsWithItsMessage()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();

        (int status, JsonDocument answer) = await sample.PostCommandAsync("sample.job.fail", "{}");
        long id;
        using (answer)
        {
            id = answer.RootElement.GetProperty("result").GetProperty("jobId").GetInt64();
        }

        await sample.WaitJobsEndedAsync();
        JobSnapshot job = sample.Composition.Jobs.Read().Single(snapshot => snapshot.Id.Value == id);
        await Assert.That(status).IsEqualTo(200);
        await Assert.That(job.Request.UiName).IsEqualTo("Failing demo");
        await Assert.That(job.State).IsEqualTo(JobState.Failed);
        await Assert.That(job.Progress.Count).IsEqualTo(3);
        await Assert.That(job.FailureReason).Contains("The failing demo job failed after three steps");
    }

    [Test]
    public async Task LongStatusJobKeepsItsStatusWithinTheTextLengthAndCompletesAfterFiveSteps()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();

        (int status, JsonDocument answer) = await sample.PostCommandAsync("sample.job.longStatus", "{}");
        long id;
        using (answer)
        {
            id = answer.RootElement.GetProperty("result").GetProperty("jobId").GetInt64();
        }

        await sample.WaitJobsEndedAsync();
        (int listed, JsonDocument list) = await sample.PostCommandAsync("jobs.list", "{\"pageSize\":100}");
        using (list)
        {
            JsonElement job = list.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
                .Single(entry => entry.GetProperty("id").GetInt64() == id);
            await Assert.That((status, listed)).IsEqualTo((200, 200));
            await Assert.That(job.GetProperty("uiName").GetString()).IsEqualTo("Very long status");
            await Assert.That(job.GetProperty("state").GetString()).IsEqualTo("completed");
            await Assert.That((job.GetProperty("count").GetInt64(), job.GetProperty("total").GetInt64())).IsEqualTo((5L, 5L));
            await Assert.That(job.GetProperty("status").GetString()!.Length).IsEqualTo(2000);
            await Assert.That(job.GetProperty("statusShortened").GetString()).Contains(DisplayFormat.Count(1_000_000));
        }
    }

    [Test]
    [Arguments(0)]
    [Arguments(5)]
    [Arguments(46)]
    [Arguments(47)]
    [Arguments(1_000_000)]
    public async Task LongStatusRepeatsItsSentenceToTheExactLength(int length)
    {
        const string sentence = "A very long status text that goes on and on. ";

        string text = SamplePopups.LongStatus(length);

        await Assert.That(text.Length).IsEqualTo(length);
        await Assert.That(text).IsEqualTo(string.Concat(Enumerable.Repeat(sentence, (length / sentence.Length) + 1))[
            ..length]);
    }

    [Test]
    public async Task LongStatusRefusesANegativeLength() =>
        await Assert.That(static () => SamplePopups.LongStatus(-1)).Throws<ArgumentOutOfRangeException>();

    [Test]
    public async Task APageAddedWithoutAnIconTakesFilePlus()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int added, JsonDocument answer) = await sample.PostCommandAsync("sample.page.add", "{\"id\":\"counter-2\",\"title\":\"Second counter\"}");
        answer.Dispose();
        (int status, JsonDocument pages) = await sample.PostCommandAsync("ui.pages", "{}");
        using (pages)
        {
            string? icon = pages.RootElement.GetProperty("result").GetProperty("pages").EnumerateArray()
                .Single(static page => page.GetProperty("id").GetString() == "counter-2").GetProperty("icon").GetString();
            await Assert.That((added, status)).IsEqualTo((200, 200));
            await Assert.That(icon).IsEqualTo("file-plus");
        }
    }

    [Test]
    public async Task UiPagesNamesTheRailGroup()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        (int status, JsonDocument answer) = await sample.PostCommandAsync("ui.pages", "{}");
        using (answer)
        {
            JsonElement[] pages = [.. answer.RootElement.GetProperty("result").GetProperty("pages").EnumerateArray()];
            string? Group(string id) => pages.Single(page => page.GetProperty("id").GetString() == id).GetProperty("group")
                .GetString();
            await Assert.That(status).IsEqualTo(200);
            await Assert.That(Group("lists")).IsEqualTo("Demo");
            await Assert.That(Group("demo")).IsNull();
            await Assert.That(Group("gallery")).IsEqualTo("Demo");
            await Assert.That(Group("counter")).IsNull();
            await Assert.That(Group("messages")).IsNull();
        }
    }
}

/// <summary>The fixed rows of the Gallery's lists.</summary>
public sealed class GalleryRowsTests
{
    [Test]
    public async Task ReadCopiesTheRowsAndStopsAtTheEnd()
    {
        GalleryRows rows = new(new RecordingSink());
        GalleryRow[] buffer = new GalleryRow[8];

        int first = await rows.ReadAsync(0, buffer, CancellationToken.None);
        long firstNumber = buffer[0].Number;
        int last = await rows.ReadAsync(97, buffer, CancellationToken.None);
        long lastNumber = buffer[2].Number;
        int past = await rows.ReadAsync(100, buffer, CancellationToken.None);
        int negative = await rows.ReadAsync(-1, buffer, CancellationToken.None);

        await Assert.That(rows.Count).IsEqualTo(100);
        await Assert.That((first, firstNumber)).IsEqualTo((8, 1L));
        await Assert.That((last, lastNumber)).IsEqualTo((3, 100L));
        await Assert.That((past, negative)).IsEqualTo((0, 0));
    }

    [Test]
    public async Task FindAnswersTheRowOfANumberInRange()
    {
        GalleryRows rows = new(new RecordingSink());

        bool found = rows.TryFind(new GalleryRow(42), out long row);
        bool missing = rows.TryFind(new GalleryRow(101), out long none);

        await Assert.That((found, row)).IsEqualTo((true, 41L));
        await Assert.That((missing, none)).IsEqualTo((false, -1L));
        await Assert.That(new GalleryRow(1234).Text).IsEqualTo("Item 1,234");
    }
}
