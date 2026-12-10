// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The bound of job texts as agents read them: <c>jobs.list</c> and <c>jobs.read</c> answer a status text or a
/// failure
/// reason longer than <c>jobs.textLength</c> as its first characters and a mark, never half a character, and whole with
/// the limit
/// off.</summary>
/// <remarks>Host effect: Contained (in-process jobs and pipeline). The answers are read as the JSON an agent receives
/// (<see cref="BaseJson.Options"/>), by their field names <c>status</c>, <c>statusShortened</c>, <c>failureReason</c>,
/// and
/// <c>failureReasonShortened</c>. Sync: docs/agents.md (the job answer fields).</remarks>
internal sealed class JobsTextBoundTests
{
    #region Helpers

    /// <summary>The key of the limit.</summary>
    private const string _Key = "jobs.textLength";

    /// <summary>A wait long enough for a slow machine.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    /// <summary>The mark of a shortened text, in English. Sync: <c>BaseTexts.JobTextShortened</c>.</summary>
    /// <param name="kept">The characters kept.</param>
    /// <param name="original">The characters of the whole text.</param>
    /// <returns>The mark.</returns>
    private static string _Mark(long kept, long original) =>
        Invariant($"shortened · {DisplayFormat.Count(kept)} of {DisplayFormat.Count(original)} characters kept · jobs.textLength");

    /// <summary>A job of the agent's view: one entry of <c>jobs.list</c> and the answer of <c>jobs.read</c> for the
    /// same id.</summary>
    /// <param name="pipeline">The pipeline.</param>
    /// <param name="id">The job id.</param>
    /// <returns>The two JSON objects.</returns>
    private static async Task<(JsonElement Listed, JsonElement Read)> _AgentViewAsync(CommandPipeline pipeline, long id)
    {
        CommandResult<ReadPage<JobItem>> list = await pipeline.Run(JobCommands.List, new());
        CommandResult<JobItem> read = await pipeline.Run(JobCommands.Read, new JobIdParameters(id));
        JobItem listed = list.Value!.Entries.Single(job => job.Id == id); // Non-null: the list read succeeds.
        return (JsonSerializer.SerializeToElement(listed, BaseJson.Options), JsonSerializer.SerializeToElement(read
            .Value, BaseJson.Options));
    }

    /// <summary>A string field of an answer, or null when it is absent or null.</summary>
    /// <param name="item">The answer.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The text.</returns>
    private static string? _Field(JsonElement item, string name) => item.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        ? value.GetString()
        : null;

    #endregion

    #region Card

    [Test, Property("Card", "TEST-JOBS-TEXT-BOUND")]
    public async Task ListAndReadShortenAtTheLimitWithAMarkKeepWholeCharactersAndAnswerWholeWhenOff()
    {
        await using CoreHarness harness = new();
        CommandPipeline pipeline = harness.BuildWithBase(new());
        harness.Set(_Key, "2000");
        string exact = new('a', 2_000);
        string oneAbove = new('b', 2_001);
        // 2,002 Unicode scalar values; the 2,000th is an emoji surrogate pair.
        string surrogate = new string('c', 1_999) + "\U0001F600" + "dd";
        string[] statuses = [exact, oneAbove, surrogate];
        string reason = new('r', 5_000 - "IOException: ".Length);

        // A job that reports the three statuses one after the other; the test reads each before the next.
        using SemaphoreSlim reported = new(0);
        using SemaphoreSlim next = new(0);
        if (!harness.Jobs.TryStart(new JobRequest("Reporter", "Reports three statuses.", "test", "Test Owner"), async job =>
        {
            foreach (string status in statuses)
            {
                job.Progress.SetStatus(status);
                _ = reported.Release();
                await next.WaitAsync(job.Cancellation);
            }
        }, out JobHandle? reporter, out JobFailure? reporterFailure))
        {
            throw new InvalidOperationException(reporterFailure.Value.Message);
        }

        // A second job fails with a reason of 5,000 characters.
        if (!harness.Jobs.TryStart(new JobRequest("Failer", "Fails.", "test", "Test Owner"), async _ =>
        {
            await Task.Yield();
            throw new IOException(reason);
        }, out JobHandle? failer, out JobFailure? failerFailure))
        {
            throw new InvalidOperationException(failerFailure.Value.Message);
        }

        await failer.Completion.WaitAsync(_Wait).ContinueWith(static _ => { }, TaskScheduler.Default);
        List<(JsonElement Listed, JsonElement Read)> views = [];
        for (int step = 0; step < statuses.Length; step++)
        {
            await reported.WaitAsync(_Wait);
            views.Add(await _AgentViewAsync(pipeline, reporter.Id.Value));
            _ = next.Release();
        }

        // The limit off: the last status and the reason whole.
        (JsonElement failedListed, JsonElement failedRead) = await _AgentViewAsync(pipeline, failer.Id.Value);
        harness.Set(_Key, "off");
        (JsonElement offListed, JsonElement offRead) = await _AgentViewAsync(pipeline, reporter.Id.Value);
        (JsonElement offFailedListed, JsonElement offFailedRead) = await _AgentViewAsync(pipeline, failer.Id.Value);
        await reporter.Completion.WaitAsync(_Wait);

        foreach (JsonElement item in new[] { views[0].Listed, views[0].Read })
        {
            await Assert.That(_Field(item, "status")).IsEqualTo(exact);
            await Assert.That(_Field(item, "statusShortened")).IsNull();
        }

        foreach (JsonElement item in new[] { views[1].Listed, views[1].Read })
        {
            await Assert.That(_Field(item, "status")).IsEqualTo(oneAbove[..2_000]);
            await Assert.That(_Field(item, "statusShortened")).IsEqualTo(_Mark(2_000, 2_001));
        }

        foreach (JsonElement item in new[] { views[2].Listed, views[2].Read })
        {
            await Assert.That(_Field(item, "status")).IsEqualTo(surrogate[..2_001]);
            await Assert.That(_Field(item, "statusShortened")).IsEqualTo(_Mark(2_000, 2_002));
        }

        foreach (JsonElement item in new[] { failedListed, failedRead })
        {
            await Assert.That(_Field(item, "failureReason")).IsEqualTo(("IOException: " + reason)[..2_000]);
            await Assert.That(_Field(item, "failureReasonShortened")).IsEqualTo(_Mark(2_000, 5_000));
        }

        foreach (JsonElement item in new[] { offListed, offRead })
        {
            await Assert.That(_Field(item, "status")).IsEqualTo(surrogate);
            await Assert.That(_Field(item, "statusShortened")).IsNull();
        }

        foreach (JsonElement item in new[] { offFailedListed, offFailedRead })
        {
            await Assert.That(_Field(item, "failureReason")).IsEqualTo("IOException: " + reason);
            await Assert.That(_Field(item, "failureReasonShortened")).IsNull();
        }
    }

    #endregion
}
