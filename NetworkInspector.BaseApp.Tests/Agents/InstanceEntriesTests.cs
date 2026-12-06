// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>Jobs and messages name the instance they belong to: agents read <c>instance</c> and <c>instanceName</c>
/// over REST and
/// MCP, narrow both lists to one instance, see a rename at the next read, and keep the instance text after the instance
/// ended.</summary>
/// <remarks>Host effect: contained. The sample runs in process on a loopback port the system picks.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class InstanceEntriesTests
{
    #region Helpers

    /// <summary>One row of a list as this test reads it.</summary>
    /// <param name="Id">The job or message id.</param>
    /// <param name="Instance">The <c>instance</c> field, or null.</param>
    /// <param name="InstanceName">The <c>instanceName</c> field, or null.</param>
    private sealed record Row(long Id, string? Instance, string? InstanceName);

    /// <summary>The instance fields of the counting jobs' messages (<c>Counting to 1 started.</c>), read over
    /// REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>One instance text, or null, per message.</returns>
    private static async Task<string?[]> _CountingMessagesAsync(InProcessSample sample)
    {
        using JsonDocument body = (await sample.SendAsync(HttpMethod.Post, "/api/commands/messages.list", "{\"pageSize\":1000}")).Json();
        return [.. body.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray()
            .Where(static row => row.GetProperty("text").GetString() == "Counting to 1 started.")
            .Select(static row => row.GetProperty("instance").GetString())];
    }

    /// <summary>Reads every row of one list over REST, with an optional instance filter.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="command">The list command.</param>
    /// <param name="instance">The filter, or null.</param>
    /// <returns>The rows.</returns>
    private static async Task<Row[]> _RestAsync(InProcessSample sample, string command, string? instance)
    {
        using JsonDocument body = (await sample.SendAsync(HttpMethod.Post, "/api/commands/" + command, _Parameters(instance))).Json();
        return _Rows(body.RootElement.GetProperty("result"));
    }

    /// <summary>Reads every row of one list over MCP, with an optional instance filter.</summary>
    /// <param name="mcp">The client.</param>
    /// <param name="command">The list command.</param>
    /// <param name="instance">The filter, or null.</param>
    /// <returns>The rows.</returns>
    private static async Task<Row[]> _McpAsync(McpClient mcp, string command, string? instance)
    {
        using JsonDocument body = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, command, _Parameters(
            instance))));
        return _Rows(body.RootElement);
    }

    /// <summary>The parameters of a list read: a page of 1000 rows and the filter.</summary>
    /// <param name="instance">The filter, or null.</param>
    /// <returns>The JSON text.</returns>
    private static string _Parameters(string? instance) => instance is null
        ? "{\"pageSize\":1000}"
        : JsonSerializer.Serialize(new Dictionary<string, object> { ["pageSize"] = 1000, ["instance"] = instance });

    /// <summary>The rows of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The rows.</returns>
    private static Row[] _Rows(JsonElement page) => [.. page.GetProperty("entries").EnumerateArray().Select(static row =>
        new Row(
        row.GetProperty("id").GetInt64(), row.GetProperty("instance").GetString(), row.GetProperty("instanceName").GetString()))];

    /// <summary>Starts the sample's counting job (to 1, 1 ms per step) for a counter or for none; the job emits its
    /// message.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="counter">The counter, or null.</param>
    /// <returns>The job id.</returns>
    private static async Task<long> _CountAsync(InProcessSample sample, int? counter)
    {
        string parameters = counter is { } number
            ? Invariant($"{{\"to\":1,\"stepMilliseconds\":1,\"counter\":{number}}}")
            : "{\"to\":1,\"stepMilliseconds\":1}";
        using JsonDocument body = (await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.job.count", parameters)).Json();
        return body.RootElement.GetProperty("result").GetProperty("jobId").GetInt64();
    }

    #endregion

    [Test, Property("Card", "TEST-INSTANCE-ENTRIES")]
    public async Task AgentsReadNarrowAndFollowTheInstanceOfJobsAndMessages()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await sample.WaitJobsEndedAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        long first = await _CountAsync(sample, 1);
        long second = await _CountAsync(sample, 2);
        long none = await _CountAsync(sample, null);
        await sample.WaitJobsEndedAsync();
        List<string> wrong = [];

        // Every row of both lists on both surfaces carries instance and instanceName together, or neither.
        foreach (string command in (string[])["jobs.list", "messages.list"])
        {
            foreach (Row row in (Row[])[.. await _RestAsync(sample, command, null), .. await _McpAsync(mcp, command,
                null)])
            {
                if ((row.Instance is null) != (row.InstanceName is null))
                {
                    wrong.Add(Invariant($"{command} {row}"));
                }
            }
        }

        // The filter counter:1 returns exactly the rows of counter 1, on both surfaces.
        Row[] jobsOne = await _RestAsync(sample, "jobs.list", "counter:1");
        Row[] jobsOneMcp = await _McpAsync(mcp, "jobs.list", "counter:1");
        Row[] messagesOne = await _RestAsync(sample, "messages.list", "counter:1");
        Row[] messagesOneMcp = await _McpAsync(mcp, "messages.list", "counter:1");
        Row[] allJobs = await _RestAsync(sample, "jobs.list", null);
        string?[] counting = await _CountingMessagesAsync(sample);

        // A rename shows at the next read; after the instance ends its rows keep the text and carry no name.
        _ = await sample.SendAsync(HttpMethod.Post, "/api/commands/instances.rename", "{\"target\":\"counter:1\",\"name\":\"Back door\"}");
        Row[] renamedJobs = await _RestAsync(sample, "jobs.list", "counter:1");
        Row[] renamedMessages = await _McpAsync(mcp, "messages.list", "counter:1");
        _ = await sample.SendAsync(HttpMethod.Post, "/api/commands/sample.instance.end", "{\"instance\":\"1\"}");
        Row[] endedJobs = await _McpAsync(mcp, "jobs.list", "counter:1");
        Row[] endedMessages = await _RestAsync(sample, "messages.list", "counter:1");

        await Assert.That(wrong).IsEmpty();
        await Assert.That(jobsOne).IsEquivalentTo([new Row(first, "counter:1", "Front door")]);
        await Assert.That(jobsOneMcp).IsEquivalentTo(jobsOne);
        await Assert.That(messagesOne.Length).IsEqualTo(1);
        await Assert.That(messagesOne[0] with { Id = 0 }).IsEqualTo(new Row(0, "counter:1", "Front door"));
        await Assert.That(messagesOneMcp).IsEquivalentTo(messagesOne);
        await Assert.That(allJobs.Single(row => row.Id == second)).IsEqualTo(new Row(second, "counter:2", "Workshop"));
        await Assert.That(allJobs.Single(row => row.Id == none)).IsEqualTo(new Row(none, null, null));
        await Assert.That(counting).IsEquivalentTo(["counter:1", "counter:2", null]);
        await Assert.That(renamedJobs.Single().InstanceName).IsEqualTo("Back door");
        await Assert.That(renamedMessages.Single().InstanceName).IsEqualTo("Back door");
        await Assert.That(endedJobs).IsEquivalentTo([new Row(first, "counter:1", null)]);
        await Assert.That(endedMessages.Single() with { Id = 0 }).IsEqualTo(new Row(0, "counter:1", null));
    }
}
