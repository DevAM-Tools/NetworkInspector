// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>Arguments that load the agent test plugin into the in-process host.</summary>
internal static class RestArguments
{
    /// <summary>The plugin paths override with the agent test plugin.</summary>
    public static string[] WithAgentPlugin => ["--set", TestPluginFolders.PathsOverride(TestPluginFolders.Of("AgentTestPlugin"))];
}

/// <summary>The REST surface: the OpenAPI document against the catalog, the run route, and the status of every error
/// code.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class RestSurfaceTests
{
    [Test]
    [Property("Card", "TEST-AGENT-REST")]
    public async Task OpenApiMatchesTheCatalogAndRunWorks()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: RestArguments.WithAgentPlugin);
        await sample.AcceptLicensesAsync();

        // The document: structure first, then one POST per command of the catalog.
        RawAnswer document = await sample.SendAsync(HttpMethod.Get, "/api/openapi.json");
        using JsonDocument openApi = document.Json();
        RawAnswer commands = await sample.SendAsync(HttpMethod.Get, "/api/commands");
        using JsonDocument catalog = commands.Json();
        string[] names = [.. catalog.RootElement.GetProperty("result").GetProperty("commands").EnumerateArray()
            .Select(static command => command.GetProperty("name").GetString()!)];
        JsonElement paths = openApi.RootElement.GetProperty("paths");

        await Assert.That(document.Status).IsEqualTo(200);
        await Assert.That(OpenApiStructure.Check(openApi.RootElement)).IsEmpty();
        await Assert.That(names).Contains("sample.counter.add");
        foreach (string name in names)
        {
            await Assert.That(paths.TryGetProperty(Invariant($"/api/commands/{name}"), out JsonElement item) && item.TryGetProperty(
                "post", out _)).IsTrue();
        }

        // The request schema of sample.counter.add: amount is an integer and required.
        JsonElement schema = paths.GetProperty("/api/commands/sample.counter.add").GetProperty("post").GetProperty("requestBody")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema");
        await Assert.That(schema.GetProperty("properties").GetProperty("amount").GetProperty("type").ToString()).Contains("integer");
        await Assert.That(schema.GetProperty("required").EnumerateArray().Select(static item => item.GetString()).ToArray())
            .Contains("amount");

        // Running it answers ok with result and sequence; a wrong method answers 405 with Allow.
        RawAnswer run = await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.add", "{\"amount\":2}");
        using JsonDocument ran = run.Json();
        RawAnswer put = await sample.SendAsync(HttpMethod.Put, "/api/commands/sample.counter.add", "{\"amount\":2}");

        await Assert.That(run.Status).IsEqualTo(200);
        await Assert.That(ran.RootElement.GetProperty("ok").GetBoolean()).IsTrue();
        await Assert.That(ran.RootElement.GetProperty("sequence").GetInt64()).IsGreaterThan(0);
        await Assert.That(put.Status).IsEqualTo(405);
        await Assert.That(put.Headers["Allow"]).Contains("POST");
        await Assert.That(put.Headers["Allow"]).Contains("GET");
    }

    [Test]
    [Property("Card", "TEST-AGENT-REST-STATUS")]
    public async Task EachCodeHasItsStatusAndNoStoreAndNoCors()
    {
        await using InProcessSample closed = await InProcessSample.StartAsync();
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: RestArguments.WithAgentPlugin);
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsync("commands.parametersSize", "1 KiB");
        string large = "{\"amount\":1,\"pad\":\"" + new string('x', 2_048) + "\"}";

        (string Code, int Status, RawAnswer Answer)[] calls =
        [
            ("UnknownCommand", 404, await sample.SendAsync(HttpMethod.Post, "/api/commands/no.such.command", "{}")),
            ("InvalidParameters", 400, await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.add", "{}")),
            ("InvalidState", 409, await sample.SendAsync(HttpMethod.Post, "/api/commands/license.accept", "{\"hash\":\"" + new string('0', 64) + "\"}")),
            ("NotFound", 404, await sample.SendAsync(HttpMethod.Post, "/api/commands/jobs.read", "{\"id\":999999}")),
            ("NotAllowed", 403, await sample.SendAsync(HttpMethod.Post, "/api/commands/access.token.rotate", "{}")),
            ("LicenseNotAccepted", 403, await closed.SendAsync(HttpMethod.Post, "/api/commands/messages.list", "{}")),
            ("LimitExceeded", 429, await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.add", large)),
            ("Cancelled", 409, await sample.SendAsync(HttpMethod.Post, "/api/commands/test.cancel.self", "{}")),
            ("Failed", 500, await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.fail", "{}")),
        ];
        foreach ((string code, int status, RawAnswer answer) in calls)
        {
            using JsonDocument body = answer.Json();
            JsonElement error = body.RootElement.GetProperty("error");
            await Assert.That(answer.Status).IsEqualTo(status).Because(code);
            await Assert.That(body.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
            await Assert.That(error.GetProperty("code").GetString()).IsEqualTo(code);
            await Assert.That(error.TryGetProperty("message", out _) && error.TryGetProperty("parameter", out _)).IsTrue();
            await NoStoreNoCorsAsync(answer);
        }

        // A preflight with the application's own origin and a text body: no CORS, no store, 405 and 415.
        string origin = sample.App.Address.GetLeftPart(UriPartial.Authority);
        RawAnswer preflight = await sample.SendAsync(HttpMethod.Options, "/api/commands/sample.counter.add", null, request =>
        {
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "POST");
        });
        RawAnswer text = await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.add", null,
            static request => request.Content = new StringContent("{\"amount\":1}", Encoding.UTF8, "text/plain"));

        await Assert.That(preflight.Status).IsEqualTo(405);
        await Assert.That(preflight.Headers["Allow"]).Contains("POST");
        await NoStoreNoCorsAsync(preflight);
        await Assert.That(text.Status).IsEqualTo(415);
        await NoStoreNoCorsAsync(text);
    }

    /// <summary>Asserts no-store and the absence of every Access-Control-* header.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>A task.</returns>
    internal static async Task NoStoreNoCorsAsync(RawAnswer answer)
    {
        await Assert.That(answer.Headers.TryGetValue("Cache-Control", out string? cache) ? cache : null).IsEqualTo("no-store");
        await Assert.That(answer.Headers.Keys.Any(static name => name.StartsWith("Access-Control-", StringComparison
            .OrdinalIgnoreCase))).IsFalse();
    }
}

/// <summary>The page bounds of a list read over REST: rows and bytes.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
[NotInParallel]
public sealed class PagingTests
{
    /// <summary>Reads one page of messages of one source over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="source">The source.</param>
    /// <param name="cursor">The cursor, or null.</param>
    /// <returns>The answer.</returns>
    internal static Task<RawAnswer> ReadAsync(InProcessSample sample, string source, string? cursor = null) =>
        sample.SendAsync(HttpMethod.Post, "/api/commands/messages.list", JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["source"] = source,
            ["cursor"] = cursor,
        }));

    /// <summary>Emits <paramref name="count"/> Info messages of one source.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="source">The source.</param>
    /// <param name="count">How many.</param>
    /// <param name="length">The length of each text, at least 7; the texts differ in their first six characters, so the
    /// hub never
    /// counts them as repeats of one entry.</param>
    internal static void Emit(InProcessSample sample, string source, int count, int length = 16)
    {
        for (int index = 0; index < count; index++)
        {
            sample.Composition.Messages.Emit(MessageType.Info, source, Invariant($"{index:D6}") + new string('x', length
                - 6));
        }
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-PAGE-ROWS")]
    public async Task PageRowsAtOverAndOff()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsync("agent.pageRows", "5");
        Emit(sample, "six", 6);
        Emit(sample, "five", 5);

        using JsonDocument six = (await ReadAsync(sample, "six")).Json();
        using JsonDocument five = (await ReadAsync(sample, "five")).Json();
        JsonElement sixPage = six.RootElement.GetProperty("result");
        JsonElement fivePage = five.RootElement.GetProperty("result");

        await Assert.That(sixPage.GetProperty("entries").GetArrayLength()).IsEqualTo(5);
        await Assert.That(sixPage.GetProperty("cursor").ValueKind).IsEqualTo(JsonValueKind.String);
        await Assert.That(sixPage.GetProperty("cut").GetString()).IsEqualTo("Page cut at 5 rows: agent.pageRows is 5. Read on with the cursor.");
        await Assert.That(fivePage.GetProperty("entries").GetArrayLength()).IsEqualTo(5);
        await Assert.That(fivePage.GetProperty("cursor").ValueKind).IsEqualTo(JsonValueKind.Null);

        // The second page of six: the one row left, no cursor.
        using JsonDocument rest = (await ReadAsync(sample, "six", sixPage.GetProperty("cursor").GetString())).Json();
        await Assert.That(rest.RootElement.GetProperty("result").GetProperty("entries").GetArrayLength()).IsEqualTo(1);
        await Assert.That(rest.RootElement.GetProperty("result").GetProperty("cursor").ValueKind).IsEqualTo(JsonValueKind.Null);

        // Off: 2,000 rows in one page.
        await sample.SetSettingAsync("agent.pageRows", "off");
        Emit(sample, "many", 2_000);
        using JsonDocument many = (await ReadAsync(sample, "many")).Json();
        await Assert.That(many.RootElement.GetProperty("result").GetProperty("entries").GetArrayLength()).IsEqualTo(2_000);
        await Assert.That(many.RootElement.GetProperty("result").GetProperty("cursor").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    [Test]
    [Property("Card", "TEST-AGENT-LIMIT-PAGE-BYTES")]
    public async Task PageDataSizeAtOverSingleRowAndOff()
    {
        // A fixed clock gives every entry the same time text, so the entry sizes are exact.
        ManualTime time = new();
        await using InProcessSample sample = await InProcessSample.StartAsync(configure: builder => builder.Core.Time =
            time, time: time);
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsync("agent.pageDataSize", "off");

        // The ids of the next rows must have one digit count, or one row is a byte longer than the others.
        for (long next = sample.Composition.Messages.View().Newest.Value + 1; _Digits(next) != _Digits(next
            + 20); next++)
        {
            sample.Composition.Messages.Emit(MessageType.Info, "pad", Invariant($"pad {next}"));
        }

        // Three rows of a known size; the fourth fills the page to exactly 4 KiB. The texts leave room for the row's
        // other fields
        // (four rows of 900 characters plus their fields stay below 4 KiB), so the fourth text only grows.
        const int TextLength = 900;
        Emit(sample, "bytes", 3, TextLength);
        long three = _Sizes(await ReadAsync(sample, "bytes")).Sum();
        long one = three / 3;
        Emit(sample, "bytes", 1, TextLength + (int)(4_096 - three - one));
        long[] sizes = _Sizes(await ReadAsync(sample, "bytes"));
        await Assert.That(sizes.Sum()).IsEqualTo(4_096);

        // At 4 KiB: all four rows fit; one more row cuts the page before the oldest row.
        await sample.SetSettingAsync("agent.pageDataSize", "4 KiB");
        using JsonDocument exact = (await ReadAsync(sample, "bytes")).Json();
        Emit(sample, "bytes", 1);
        using JsonDocument over = (await ReadAsync(sample, "bytes")).Json();
        JsonElement overPage = over.RootElement.GetProperty("result");

        await Assert.That(exact.RootElement.GetProperty("result").GetProperty("entries").GetArrayLength()).IsEqualTo(4);
        await Assert.That(exact.RootElement.GetProperty("result").GetProperty("cut").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(overPage.GetProperty("entries").GetArrayLength()).IsEqualTo(4);
        await Assert.That(overPage.GetProperty("cursor").ValueKind).IsEqualTo(JsonValueKind.String);
        await Assert.That(overPage.GetProperty("cut").GetString()).IsEqualTo("Page cut before 4 KiB: agent.pageDataSize is 4 KiB. Read on with the cursor.");

        // A single row above 4 KiB: LimitExceeded naming the limit.
        Emit(sample, "big", 1, 5_000);
        RawAnswer big = await ReadAsync(sample, "big");
        using JsonDocument bigBody = big.Json();
        await Assert.That(big.Status).IsEqualTo(429);
        await Assert.That(bigBody.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("agent.pageDataSize");
        await Assert.That(bigBody.RootElement.GetProperty("error").GetProperty("message").GetString()).Contains("4 KiB");

        // Off: 1 MiB of rows in one page.
        await sample.SetSettingAsync("agent.pageDataSize", "off");
        Emit(sample, "mib", 130, 8_100);
        long[] mib = _Sizes(await ReadAsync(sample, "mib"));
        await Assert.That(mib.Length).IsEqualTo(130);
        await Assert.That(mib.Sum()).IsGreaterThanOrEqualTo(1_048_576);
    }

    /// <summary>The decimal digits of a positive number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The digit count.</returns>
    private static int _Digits(long value) => value.ToString(CultureInfo.InvariantCulture).Length;

    /// <summary>The compact JSON size of each entry of a page answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The sizes in bytes.</returns>
    private static long[] _Sizes(RawAnswer answer)
    {
        using JsonDocument page = answer.Json();
        return [.. page.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Select(static entry => (long)Encoding.UTF8.GetByteCount(entry.GetRawText()))];
    }
}

/// <summary>The strict reader and the error mapping over REST.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class StrictOverRestTests
{
    [Test]
    [Property("Card", "TEST-CMD-STRICT")]
    public async Task UnknownMemberIsNamedAndNothingChanges()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        SampleCounter counter = sample.App.Services.GetRequiredService<SampleCounter>();
        long before = counter.Read();

        RawAnswer refused = await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.add", "{\"amount\": 1, \"colour\": \"x\"}");
        using JsonDocument body = refused.Json();
        JsonElement error = body.RootElement.GetProperty("error");

        await Assert.That(refused.Status).IsEqualTo(400);
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
        await Assert.That(error.GetProperty("parameter").GetString()).IsEqualTo("colour");
        await Assert.That(error.GetProperty("message").GetString()).Contains("colour");
        await Assert.That(error.GetProperty("message").GetString()).Contains("amount");
        await Assert.That(counter.Read()).IsEqualTo(before);
    }

    [Test]
    [Property("Card", "TEST-CMD-ERRORS")]
    public async Task HandlerExceptionBecomesFailedWithoutDetails()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        RawAnswer failed = await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.counter.fail", "{}");
        using JsonDocument body = failed.Json();
        MessageEntry[] errors = [.. sample.Composition.Messages.Read()
            .Where(static entry => entry.Type == MessageType.Error && entry.Text.StartsWith("sample.counter.fail failed", StringComparison
                .Ordinal))];

        await Assert.That(failed.Status).IsEqualTo(500);
        await Assert.That(body.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("Failed");
        await Assert.That(body.RootElement.GetProperty("error").GetProperty("message").GetString()).IsEqualTo("sample.counter.fail failed: see the Messages page");
        foreach (string leak in (string[])["   at ", "C:\\", "InvalidOperationException", "counter.dat"])
        {
            await Assert.That(failed.Body).DoesNotContain(leak);
        }

        await Assert.That(errors.Length).IsEqualTo(1);
        await Assert.That(errors[0].ExceptionText).Contains("counter.dat");
    }

    [Test]
    public async Task NavigateToSettingsRefusesAnUnknownTabAndTakesAKnownOne()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        RawAnswer refused = await sample.SendAsync(HttpMethod.Post, "/api/commands/ui.navigate", "{\"page\":\"settings\",\"parameters\":{\"tab\":\"nope\"}}");
        using JsonDocument body = refused.Json();
        JsonElement error = body.RootElement.GetProperty("error");
        RawAnswer known = await sample.SendAsync(HttpMethod.Post, "/api/commands/ui.navigate",
            "{\"page\":\"settings\",\"parameters\":{\"tab\":\"counter:1\",\"group\":\"counter\"}}");

        await Assert.That(refused.Status).IsEqualTo(400);
        await Assert.That(error.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
        await Assert.That(error.GetProperty("parameter").GetString()).IsEqualTo("tab");
        await Assert.That(error.GetProperty("message").GetString()).IsEqualTo("There is no settings tab \"nope\".");
        await Assert.That(known.Status).IsEqualTo(200).Because(known.Body);
    }
}

/// <summary>The origin policy of the token rotation.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class OriginPolicyTests
{
    [Test]
    [Property("Card", "TEST-CMD-ORIGIN-POLICY")]
    public async Task TokenRotateIsRefusedOverRestAndRunsFromCli()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        await sample.AcceptLicensesAsync();
        string before = sample.PrintedToken() ?? throw new InvalidOperationException("No token line.");
        sample.Token = before;

        RawAnswer refused = await sample.SendAsync(HttpMethod.Post, "/api/commands/access.token.rotate", "{}");
        using JsonDocument body = refused.Json();
        string message = body.RootElement.GetProperty("error").GetProperty("message").GetString()!;
        RawAnswer stillWorks = await sample.SendAsync(HttpMethod.Get, "/api/status");

        await Assert.That(refused.Status).IsEqualTo(403);
        await Assert.That(body.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("NotAllowed");
        await Assert.That(message).Contains("access.token.rotate");
        await Assert.That(message).Contains("rest");
        await Assert.That(message).Contains("can only be done in the application window or on the command line");
        await Assert.That(stillWorks.Status).IsEqualTo(200);

        // The command line may rotate: a new token is printed and the old one stops working.
        JsonCommandAnswer rotated = await sample.Composition.Commands.RunJsonAsync("access.token.rotate", "{}"u8.ToArray(), CommandOrigin
            .Cli, new(),
            CancellationToken.None);
        await Assert.That(rotated.Ok).IsTrue();
        string after = sample.Output.ToString().Split('\n', StringSplitOptions.TrimEntries)
            .Last(static line => line.StartsWith(WebMessages.AccessTokenRotatedLine, StringComparison.Ordinal))[
                WebMessages.AccessTokenRotatedLine.Length..];
        RawAnswer old = await sample.SendAsync(HttpMethod.Get, "/api/status");

        await Assert.That(rotated.Ok).IsTrue();
        await Assert.That(after).IsNotEqualTo(before);
        await Assert.That(old.Status).IsEqualTo(401);
    }
}

/// <summary>Destructive commands over REST: confirm, dry run, no popup.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class DestructiveOverRestTests
{
    [Test]
    [Property("Card", "TEST-CMD-AGENT-SAFE")]
    public async Task ProfileDeleteNeedsConfirmAndDryRunChangesNothing()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        RawAnswer created = await sample.SendAsync(HttpMethod.Post, "/api/commands/profiles.create", "{\"name\":\"Work\"}");
        await Assert.That(created.Status).IsEqualTo(200);

        RawAnswer unconfirmed = await sample.SendAsync(HttpMethod.Post, "/api/commands/profiles.delete", "{\"name\":\"Work\"}");
        using JsonDocument refused = unconfirmed.Json();
        int popupsAfterRefusal = await _PopupsAsync(sample);
        RawAnswer dryRun = await sample.SendAsync(HttpMethod.Post, "/api/commands/profiles.delete?dryRun=true", "{\"name\":\"Work\"}");
        using JsonDocument preview = dryRun.Json();
        int popupsAfterDryRun = await _PopupsAsync(sample);
        string[] listed = await _ProfilesAsync(sample);

        await Assert.That(unconfirmed.Status).IsEqualTo(400);
        await Assert.That(refused.RootElement.GetProperty("error").GetProperty("parameter").GetString()).IsEqualTo("confirm");
        await Assert.That(dryRun.Status).IsEqualTo(200);
        await Assert.That(preview.RootElement.GetProperty("result").GetProperty("names").EnumerateArray().Select(static name =>
            name.GetString()).ToArray())
            .DoesNotContain("Work");
        await Assert.That(listed).Contains("Work");
        await Assert.That(popupsAfterRefusal).IsEqualTo(0);
        await Assert.That(popupsAfterDryRun).IsEqualTo(0);

        RawAnswer confirmed = await sample.SendAsync(HttpMethod.Post, "/api/commands/profiles.delete?confirm=true", "{\"name\":\"Work\"}");
        await Assert.That(confirmed.Status).IsEqualTo(200);
        await Assert.That(await _ProfilesAsync(sample)).DoesNotContain("Work");
    }

    /// <summary>The open popups of <c>ui.state</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The count.</returns>
    private static async Task<int> _PopupsAsync(InProcessSample sample)
    {
        using JsonDocument state = (await sample.SendAsync(HttpMethod.Post, "/api/commands/ui.state", "{}")).Json();
        return state.RootElement.GetProperty("result").GetProperty("parts").GetProperty("ui.popups").GetProperty("value").GetProperty("stack")
            .GetArrayLength();
    }

    /// <summary>The profile names of <c>profiles.list</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The names.</returns>
    private static async Task<string[]> _ProfilesAsync(InProcessSample sample)
    {
        using JsonDocument list = (await sample.SendAsync(HttpMethod.Post, "/api/commands/profiles.list", "{}")).Json();
        return [.. list.RootElement.GetProperty("result").GetProperty("names").EnumerateArray().Select(static name => name
            .GetString()!)];
    }
}

/// <summary>Agent answers, the command log, the journal, and the log file do not follow the UI language.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed partial class EnglishAnswerTests
{
    /// <summary>The calls of the card, plus one changing call so the journal has a line.</summary>
    private static readonly (string Name, string Json)[] _Calls =
    [
        ("ui.navigate", "{\"page\":\"nope\"}"),
        ("commands.search", "{\"text\":\"settings\"}"),
        ("settings.read", "{\"key\":\"messages.entries\"}"),
        ("sample.counter.add", "{\"amount\":1}"),
    ];

    [Test]
    [Property("Card", "TEST-I18N-AGENT-ENGLISH")]
    public async Task AnswersLogsAndJournalAreEqualInEnglishAndGerman()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "commands.journalEnabled=true"]);
        await sample.AcceptLicensesAsync();

        Run english = await _RunAsync(sample, "en");
        Run german = await _RunAsync(sample, "de");

        await Assert.That(german.Answers).IsEquivalentTo(english.Answers, CollectionOrdering.Matching);
        await Assert.That(german.CommandLog).IsEquivalentTo(english.CommandLog, CollectionOrdering.Matching);
        await Assert.That(german.Journal).IsEquivalentTo(english.Journal, CollectionOrdering.Matching);
        await Assert.That(german.LogLines).IsEquivalentTo(english.LogLines, CollectionOrdering.Matching);
        await Assert.That(english.Answers[0]).Contains("page");
        await Assert.That(english.Answers.Length).IsEqualTo(_Calls.Length);
        await Assert.That(english.Journal).IsNotEmpty();
    }

    /// <summary>What one language run left, normalized.</summary>
    /// <param name="Answers">The REST answers.</param>
    /// <param name="CommandLog">The command log entries of the calls.</param>
    /// <param name="Journal">The journal lines of the calls.</param>
    /// <param name="LogLines">The log file lines between the markers.</param>
    private sealed record Run(string[] Answers, string[] CommandLog, string[] Journal, string[] LogLines);

    /// <summary>Sets the language as the person, runs the calls over REST, and collects what they left.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="language">The UI language.</param>
    /// <returns>The run.</returns>
    private static async Task<Run> _RunAsync(InProcessSample sample, string language)
    {
        JsonCommandAnswer set = await sample.Composition.Commands.RunJsonAsync("ui.language.set",
            Encoding.UTF8.GetBytes(Invariant($"{{\"value\":\"{language}\"}}")), CommandOrigin.Ui, new(), CancellationToken.None);
        if (!set.Ok)
        {
            throw new InvalidOperationException(set.Error?.Message);
        }

        string start = Invariant($"start {language}");
        string end = Invariant($"end {language}");
        _ = await sample.FlushedLogLinesAsync(start);
        await sample.Composition.Journal.FlushAsync();
        int journalBefore = _JournalLines(sample).Length;
        long sequenceBefore = sample.Composition.Commands.Log.Read().Max(static entry => entry.Sequence);

        List<string> answers = [];
        foreach ((string name, string json) in _Calls)
        {
            RawAnswer answer = await sample.SendAsync(HttpMethod.Post, Invariant($"/api/commands/{name}"), json);
            answers.Add(Invariant($"{answer.Status} {_Normalize(answer.Body)}"));
        }

        await sample.Composition.Journal.FlushAsync();
        IReadOnlyList<string> lines = await sample.FlushedLogLinesAsync(end);
        string[] between = [.. lines.SkipWhile(line => !line.EndsWith(start, StringComparison.Ordinal)).Skip(1)
            .TakeWhile(line => !line.EndsWith(end, StringComparison.Ordinal)).Select(_NormalizeLine)];
        string[] log = [.. sample.Composition.Commands.Log.Read().Where(entry => entry.Sequence > sequenceBefore)
            .Select(static entry => Invariant(
                $"{entry.Origin} {entry.Name} {entry.Outcome} {entry.Error} {entry.ParametersJson}"))];
        return new Run([.. answers], log, [.. _JournalLines(sample).Skip(journalBefore).Select(_NormalizeLine)],
            between);
    }

    /// <summary>Every journal line of the run.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The lines.</returns>
    private static string[] _JournalLines(InProcessSample sample)
    {
        string folder = Path.Combine(sample.SettingsPath, "journal");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        List<string> lines = [];
        foreach (string file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }
        }

        return [.. lines];
    }

    /// <summary>Replaces times and sequence numbers by placeholders.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalized text.</returns>
    private static string _Normalize(string text) =>
        _Numbers().Replace(_Times().Replace(text, "<time>"), static match => match.Groups[1].Value + "0");

    /// <summary>A log or journal line with its time and every number replaced; words stay, so a translated word still
    /// differs.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The normalized line.</returns>
    private static string _NormalizeLine(string line) => _Digits().Replace(_Times().Replace(line, "<time>"), "0");

    /// <summary>Digit runs.</summary>
    [GeneratedRegex("[0-9]+")]
    private static partial Regex _Digits();

    /// <summary>ISO 8601 times as the base writes them.</summary>
    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?(Z|[+-]\d{2}:\d{2})?")]
    private static partial Regex _Times();

    /// <summary>Sequence numbers, durations, and counter values that differ between the runs.</summary>
    [GeneratedRegex("(\"(?:sequence|durationMilliseconds|value|id)\":)[0-9.eE+-]+")]
    private static partial Regex _Numbers();
}

/// <summary>The message list over REST: filters, order, and paging during a flood.</summary>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class MessageReadTests
{
    [Test]
    [Property("Card", "TEST-MSG-READ")]
    public async Task TypesAndExactSourceFilterNewestFirst()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        MessageHub hub = sample.Composition.Messages;
        hub.Emit(MessageType.Error, "Sample Plugin", "first error");
        hub.Emit(MessageType.Warning, "Sample Plugin", "a warning");
        hub.Emit(MessageType.Error, "Other Plugin", "other error");
        hub.Emit(MessageType.Error, "Sample Plugin 2", "error of plugin 2");

        using JsonDocument exact = (await sample.SendAsync(HttpMethod.Post, "/api/commands/messages.list",
            "{\"types\":[\"error\"],\"source\":\"Sample Plugin\"}")).Json();
        using JsonDocument both = (await sample.SendAsync(HttpMethod.Post, "/api/commands/messages.list", "{\"types\":[\"error\",\"warning\"]}")).Json();
        string[] exactTexts = _Texts(exact);
        string[] bothTexts = _Texts(both);

        await Assert.That(exactTexts).IsEquivalentTo(["first error"], CollectionOrdering.Matching);
        await Assert.That(bothTexts.Where(static text => text is "first error" or "a warning" or "other error" or "error of plugin 2").ToArray())
            .IsEquivalentTo(["error of plugin 2", "other error", "a warning", "first error"], CollectionOrdering.Matching);
    }

    [Test]
    [Property("Card", "TEST-MSG-HIGH-RATE-PAGING")]
    public async Task PagingDuringAFloodSeesEachKeptEntryOnce()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsync("messages.entries", "100000");
        await sample.SetSettingAsync("agent.pageRows", "500");
        MessageHub hub = sample.Composition.Messages;
        PagingTests.Emit(sample, "seed", 20_000);

        // Four emitters and one view reader run until the walk ends.
        using CancellationTokenSource stop = new();
        Thread[] emitters = [.. Enumerable.Range(0, 4).Select(thread => new Thread(() =>
        {
            for (long index = 0; !stop.IsCancellationRequested; index++)
            {
                hub.Emit(MessageType.Info, "flood", Invariant($"f {thread} {index}"));
            }
        }) { IsBackground = true })];
        List<string> viewProblems = [];
        Thread reader = new(() =>
        {
            MessageEntry[] rows = new MessageEntry[50];
            while (!stop.IsCancellationRequested)
            {
                MessageView view = hub.View();
                int read = view.Read(0, rows);
                for (int index = 0; index < read; index++)
                {
                    bool order = index == 0
                        ? rows[0].Id.Value <= view.Newest.Value
                        : rows[index].Id.Value < rows[index - 1].Id.Value;
                    if (!order)
                    {
                        lock (viewProblems)
                        {
                            viewProblems.Add(Invariant($"row {index} id {rows[index].Id.Value}"));
                        }
                    }
                }
            }
        }) { IsBackground = true };
        foreach (Thread thread in emitters)
        {
            thread.Start();
        }

        reader.Start();

        // The walk: newest to the end, cursor by cursor.
        List<long> ids = [];
        List<string> refusals = [];
        string? cursor = null;
        int pages = 0;
        do
        {
            RawAnswer answer = await sample.SendAsync(HttpMethod.Post, "/api/commands/messages.list",
                JsonSerializer.Serialize(new Dictionary<string, object?> { ["cursor"] = cursor }));
            using JsonDocument page = answer.Json();
            if (answer.Status != 200)
            {
                refusals.Add(answer.Body);
                break;
            }

            JsonElement result = page.RootElement.GetProperty("result");
            ids.AddRange(result.GetProperty("entries").EnumerateArray().Select(static entry => entry.GetProperty("id")
                .GetInt64()));
            cursor = result.GetProperty("cursor").GetString();
            pages++;
        }
        while (cursor is not null && pages < 10_000);

        await stop.CancelAsync();
        foreach (Thread thread in emitters)
        {
            thread.Join();
        }

        reader.Join();

        await Assert.That(refusals).IsEmpty();
        await Assert.That(cursor).IsNull();
        // The flood may overwrite the old rows before the walk reaches them; those rows are absent by design, so only
        // the first
        // page is sure to be full.
        await Assert.That(ids.Count).IsGreaterThanOrEqualTo(500);
        await Assert.That(ids.Zip(ids.Skip(1)).All(static pair => pair.First > pair.Second)).IsTrue();
        await Assert.That(viewProblems).IsEmpty();
    }

    /// <summary>The texts of a page answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The texts in page order.</returns>
    private static string[] _Texts(JsonDocument answer) =>
        [.. answer.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray().Select(static entry => entry
            .GetProperty("text").GetString()!)];
}
