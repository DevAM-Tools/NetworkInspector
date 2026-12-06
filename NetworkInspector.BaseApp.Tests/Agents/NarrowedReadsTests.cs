// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>Agents narrow the same reads as the pages over REST: <c>messages.list</c> by types and text, paged newest
/// first;
/// <c>jobs.list</c> by states; <c>commands.log</c> by origins, outcomes, and instance; an unknown state or origin is
/// refused with
/// <c>InvalidParameters</c> naming the field and the allowed values.</summary>
/// <remarks>Host effect: contained. The sample runs in process on a loopback port the system picks, with the agent test
/// plugin. Calls of
/// origin ui run through the in-process pipeline, as a window's controls run them.
/// Sync: the parameter names of MessageListParameters
/// (types, text), JobListParameters (states), CommandLogParameters (origins, outcomes, instance), and the JSON names of
/// JobState,
/// CommandOrigin, and CommandOutcome.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class NarrowedReadsTests
{
    #region Seeds and reads

    /// <summary>The facet value list of the type Error.</summary>
    private static readonly string[] _Errors = ["error"];

    /// <summary>The facet value list of the state running.</summary>
    private static readonly string[] _Running = ["running"];

    /// <summary>The facet value list of the origin ui.</summary>
    private static readonly string[] _Ui = ["ui"];

    /// <summary>The facet value list of the outcome failed.</summary>
    private static readonly string[] _Failed = ["failed"];

    /// <summary><c>test.counter.break</c>: fails on purpose on its target counter, so the log holds failed calls with a
    /// target.</summary>
    private static readonly CommandDefinition<NoParameters, Done> _Break = new("test.counter.break",
        "Fails on purpose on its target counter.", CommandKind.Change, targetKind: "counter");

    /// <summary>Adds <see cref="_Break"/> to the sample.</summary>
    /// <param name="builder">The builder.</param>
    private static void _AddBreak(BaseApplicationBuilder builder) => builder.Core.Commands.Add(_Break, static (_, _) =>
        ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.Failed, "The counter broke on purpose."))),
        "Narrowed Reads Test");

    /// <summary>One answer of a list read as this test reads it.</summary>
    /// <param name="Status">The HTTP status.</param>
    /// <param name="Body">The body text, for a failure message.</param>
    /// <param name="Rows">One text per entry, in the answer's order (see the callers for what each text holds).</param>
    /// <param name="Cursor">The cursor of the next page, or null.</param>
    private sealed record Answer(int Status, string Body, string[] Rows, string? Cursor);

    /// <summary>Posts a list read and reads its entries with <paramref name="row"/>.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="command">The list command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="row">The text of one entry.</param>
    /// <returns>The answer; no rows when it is refused.</returns>
    private static async Task<Answer> _ReadAsync(InProcessSample sample, string command, object parameters,
        Func<JsonElement, string> row)
    {
        (int status, JsonDocument body) = await sample.PostCommandAsync(command, JsonSerializer.Serialize(parameters));
        using (body)
        {
            JsonElement root = body.RootElement;
            if (!root.TryGetProperty("result", out JsonElement result) || result.ValueKind != JsonValueKind.Object)
            {
                return new Answer(status, root.GetRawText(), [], null);
            }

            string? cursor = result.TryGetProperty("cursor", out JsonElement next) && next.ValueKind == JsonValueKind.String
                ? next.GetString()
                : null;
            return new Answer(status, root.GetRawText(), [.. result.GetProperty("entries").EnumerateArray().Select(row)],
                cursor);
        }
    }

    /// <summary>The refusal of a read: its code, its parameter, and the allowed values its message lacks.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="command">The list command.</param>
    /// <param name="json">The parameters with an unknown value.</param>
    /// <param name="allowed">The values the message must name.</param>
    /// <returns><c>{code} {parameter} missing: {values}</c>, for example
    /// <c>InvalidParameters states missing: </c>.</returns>
    private static async Task<string> _RefusalAsync(InProcessSample sample, string command, string json,
        string[] allowed)
    {
        (int _, JsonDocument body) = await sample.PostCommandAsync(command, json);
        using (body)
        {
            if (!body.RootElement.TryGetProperty("error", out JsonElement error))
            {
                return "not refused: " + body.RootElement.GetRawText();
            }

            string message = error.GetProperty("message").GetString() ?? string.Empty;
            string parameter = error.TryGetProperty("parameter", out JsonElement named)
                ? named.GetString() ?? "null"
                : "none";
            string[] missing = [.. allowed.Where(value => !message.Contains(value, StringComparison
                .OrdinalIgnoreCase))];
            return Invariant($"{error.GetProperty("code").GetString()} {parameter} missing: {string.Join(',', missing)}");
        }
    }

    /// <summary>Runs a command with origin ui through the in-process pipeline, as a window's control runs it.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="target">The target, or null.</param>
    /// <returns>Whether the command answered ok.</returns>
    private static async Task<bool> _RunAsUiAsync(InProcessSample sample, string name, string json, string? target)
    {
        JsonCommandAnswer answer = await sample.Composition.Commands.RunJsonAsync(name, Encoding.UTF8.GetBytes(json),
            CommandOrigin.Ui,
            new CommandCallOptions(target), CancellationToken.None);
        return answer.Ok;
    }

    /// <summary>Waits until a job ended; bounded, 20 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="id">The job id.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">The job still runs after 20 s.</exception>
    /// <remarks>Polls the snapshot every 20 ms: a poll keeps this helper free of a subscription that would outlive a
    /// failed wait.</remarks>
    private static async Task _WaitEndedAsync(InProcessSample sample, long id)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (sample.Composition.Jobs.TryRead(new JobId(id), out JobSnapshot? job) && job.State is not (JobState
                .Pending or JobState.Running))
            {
                return;
            }

            // A short bounded wait for the job's own thread.
            await Task.Delay(20);
        }

        throw new TimeoutException(Invariant($"Job {id} still ran after 20 s."));
    }

    /// <summary>The id a job-starting command answered.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="command">The command.</param>
    /// <param name="json">The parameters.</param>
    /// <param name="property">The id's property, <c>jobId</c> or <c>job</c>.</param>
    /// <returns>The id.</returns>
    private static async Task<long> _StartJobAsync(InProcessSample sample, string command, string json, string property)
    {
        (int _, JsonDocument body) = await sample.PostCommandAsync(command, json);
        using (body)
        {
            return body.RootElement.GetProperty("result").GetProperty(property).GetInt64();
        }
    }

    #endregion

    [Test, Property("Card", "TEST-UI-PAGE-NARROW-AGENT")]
    public async Task AgentReadsNarrowLikeThePagesAndRefuseUnknownFacetValues()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(_AddBreak, arguments: RestArguments
            .WithAgentPlugin);
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();

        // The messages of TEST-UI-PAGE-NARROW: two plugin Errors (one for counter 1), one application Error, two
        // Warnings, four Infos.
        (_, JsonDocument cleared) = await sample.PostCommandAsync("messages.clear", "{}", "confirm=true");
        using (cleared)
        {
            RunningSample.ThrowUnlessOk(cleared);
        }

        foreach ((string command, string json) in (ValueTuple<string, string>[])[
            ("test.messages.raise", "{\"text\":\"Disk full\",\"source\":\"Sample plugin\",\"instance\":\"counter:1\"}"),
            ("test.messages.raise", "{\"text\":\"Link lost\",\"source\":\"Sample plugin\"}"),
            ("sample.messages.emit", "{\"text\":\"Counter jammed\",\"count\":1,\"type\":\"error\"}"),
            ("sample.messages.emit", "{\"text\":\"Slow disk\",\"count\":1,\"type\":\"warning\"}"),
            ("sample.messages.emit", "{\"text\":\"Low memory\",\"count\":1,\"type\":\"warning\"}"),
            ("sample.messages.emit", "{\"text\":\"Note\",\"count\":4,\"distinct\":true}")])
        {
            (_, JsonDocument seeded) = await sample.PostCommandAsync(command, json);
            using (seeded)
            {
                RunningSample.ThrowUnlessOk(seeded);
            }
        }

        // messages.list with types Error and text plugin: the page's two entries, newest first, one per page.
        Func<JsonElement, string> messageText = static entry => entry.GetProperty("text").GetString() ?? string.Empty;
        Answer firstPage = await _ReadAsync(sample, "messages.list", new { types = _Errors, text = "plugin", pageSize = 1 }, messageText);
        Answer secondPage = firstPage.Cursor is { } cursor
            ? await _ReadAsync(sample, "messages.list", new { types = _Errors, text = "plugin", pageSize = 1, cursor }, messageText)
            : new Answer(0, "no cursor", [], null);

        // commands.log with origin ui, outcome failed, and instance counter:1: only the matching call, not its three
        // near misses.
        bool brokeAsUi = await _RunAsUiAsync(sample, "test.counter.break", "{}", "counter:1");
        bool failedAsUi = await _RunAsUiAsync(sample, "sample.counter.fail", "{}", null);
        bool greetedAsUi = await _RunAsUiAsync(sample, "sampleplugin.greet", "{\"counter\":\"1\"}", "counter:1");
        (_, JsonDocument brokeOverRest) = await sample.PostCommandAsync("test.counter.break", "{}", "target=counter:1");
        bool brokeOverRestOk = brokeOverRest.RootElement.GetProperty("ok").GetBoolean();
        brokeOverRest.Dispose();
        if (brokeAsUi || failedAsUi || !greetedAsUi || brokeOverRestOk)
        {
            throw new InvalidOperationException(Invariant(
                $"The command seed went wrong: break {brokeAsUi}, fail {failedAsUi}, greet {greetedAsUi}, break over REST {brokeOverRestOk}."));
        }

        Answer log = await _ReadAsync(sample, "commands.log",
            new { origins = _Ui, outcomes = _Failed, instance = "counter:1", pageSize = 100 },
            static entry => string.Join(' ', entry.GetProperty("name").GetString(), entry.GetProperty("origin").GetString(),
                entry.GetProperty("outcome").GetString(), entry.GetProperty("target").GetString()));

        // jobs.list with state running: the running job, not the completed and the cancelled one.
        long running = await _StartJobAsync(sample, "sample.job.count", "{\"to\":0,\"stepMilliseconds\":50,\"counter\":1}", "jobId");
        long completed = await _StartJobAsync(sample, "sample.job.count", "{\"to\":1,\"stepMilliseconds\":1}", "jobId");
        long stopped = await _StartJobAsync(sample, "test.job.start", "{\"name\":\"Stopped\"}", "job");
        (_, JsonDocument cancelAnswer) = await sample.PostCommandAsync("jobs.cancel", Invariant($"{{\"id\":{stopped}}}"));
        using (cancelAnswer)
        {
            RunningSample.ThrowUnlessOk(cancelAnswer);
        }

        await _WaitEndedAsync(sample, completed);
        await _WaitEndedAsync(sample, stopped);
        Answer jobs = await _ReadAsync(sample, "jobs.list", new { states = _Running, pageSize = 100 },
            static entry => entry.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture));

        // An unknown state or origin: refused, naming the field and every allowed value.
        string stateRefusal = await _RefusalAsync(sample, "jobs.list", "{\"states\":[\"nope\"]}",
            ["pending", "running", "completed", "cancelled", "failed"]);
        string originRefusal = await _RefusalAsync(sample, "commands.log", "{\"origins\":[\"nope\"]}",
            ["ui", "rest", "mcp", "cli", "plugin", "replay"]);

        await Assert.That(firstPage.Rows).IsEquivalentTo(["Link lost"], CollectionOrdering.Matching).Because(firstPage.Body);
        await Assert.That(firstPage.Cursor).IsNotNull().Because(firstPage.Body);
        await Assert.That(secondPage.Rows).IsEquivalentTo(["Disk full"], CollectionOrdering.Matching).Because(secondPage.Body);
        await Assert.That(secondPage.Cursor).IsNull().Because(secondPage.Body);
        await Assert.That(log.Rows).IsEquivalentTo(["test.counter.break ui failed counter:1"], CollectionOrdering.Matching).Because(log.Body);
        await Assert.That(jobs.Rows).IsEquivalentTo([running.ToString(CultureInfo.InvariantCulture)], CollectionOrdering
            .Matching)
            .Because(jobs.Body);
        await Assert.That(stateRefusal).IsEqualTo("InvalidParameters states missing: ");
        await Assert.That(originRefusal).IsEqualTo("InvalidParameters origins missing: ");
    }
}
