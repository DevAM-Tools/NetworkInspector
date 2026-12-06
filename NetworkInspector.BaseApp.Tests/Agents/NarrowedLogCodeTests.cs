// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The command log over REST: a plugin command whose agent request gave up is logged <c>cancelled</c>, and
/// agents narrow the
/// log to it by outcome and text.</summary>
/// <remarks>Host effect: contained. The sample runs in process on a loopback port the system picks, with the agent test
/// plugin.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process and waits for the 1 s request time.
public sealed class NarrowedLogCodeTests
{
    /// <summary>Reads the cancelled <c>test.counter.slow</c> entries of the log over REST until one is there; bounded,
    /// 20 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>Each entry as <c>{name} {origin} {outcome} {error}</c>.</returns>
    /// <remarks>Polls every 20 ms: the request answers 408 when its time is up, and the pipeline logs the call once the
    /// plugin
    /// handler saw its token, a moment later.</remarks>
    private static async Task<string[]> _CancelledSlowEntriesAsync(InProcessSample sample)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            (int _, JsonDocument body) = await sample.PostCommandAsync("commands.log", "{\"outcomes\":[\"cancelled\"],\"text\":\"test.counter.slow\"}");
            using (body)
            {
                string[] entries = [.. body.RootElement.GetProperty("result").GetProperty("entries").EnumerateArray().Select(
                    static entry =>
                    string.Join(' ', entry.GetProperty("name").GetString(), entry.GetProperty("origin").GetString(),
                        entry.GetProperty("outcome").GetString(), entry.GetProperty("error").GetString()))];
                if (entries.Length > 0 || watch.Elapsed > TimeSpan.FromSeconds(20))
                {
                    return entries;
                }
            }

            // A short bounded wait for the pipeline to log the cancelled call.
            await Task.Delay(20);
        }
    }

    [Test]
    public async Task APluginCallWhoseRequestGaveUpIsLoggedCancelledAndNarrowsSo()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(arguments: RestArguments.WithAgentPlugin);
        await sample.AcceptLicensesAsync();
        await sample.SetSettingAsPersonAsync("agent.requestTime", "1 s");

        (int status, JsonDocument answer) = await sample.PostCommandAsync("test.counter.slow", "{\"gate\":\"never-opened\"}");
        answer.Dispose();
        string[] cancelled = await _CancelledSlowEntriesAsync(sample);

        // A cancel the caller asked for is no plugin failure: no Error names the command (the plugin guard reports
        // every throw).
        string[] errors = [.. sample.Composition.Messages.Read()
            .Where(static entry => entry.Type == MessageType.Error && entry.Text.Contains("test.counter.slow", StringComparison.Ordinal))
            .Select(static entry => entry.Text)];

        await Assert.That(status).IsEqualTo(408);
        await Assert.That(cancelled).IsEquivalentTo(["test.counter.slow rest cancelled cancelled"], CollectionOrdering.Matching);
        await Assert.That(errors).IsEmpty().Because(string.Join(" | ", errors));
    }
}
