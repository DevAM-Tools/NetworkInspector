// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The counter kind's reset <c>sample.counter.restart</c>: it sets the sample counter to the counter's
/// <c>sample.counter.resetValue</c>, and after it answers ok a reset value that waited takes effect.</summary>
/// <remarks>Host effect: Contained. Each test runs the sample in the test process over its own settings folder and
/// calls it over
/// loopback REST.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process.
public sealed class SampleRestartTests
{
    /// <summary>The state and value of one row of a counter scope, read over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="scope">The scope, for example <c>counter:1</c>.</param>
    /// <param name="key">The key.</param>
    /// <returns>The state and the value text.</returns>
    private static async Task<(string? State, string? Value)> _RowAsync(InProcessSample sample, string scope,
        string key)
    {
        (_, JsonDocument read) = await sample.PostCommandAsync("settings.read",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key }));
        using (read)
        {
            JsonElement row = read.RootElement.GetProperty("result").GetProperty("rows")[0];
            return (row.GetProperty("state").GetString(), row.GetProperty("valueText").GetString());
        }
    }

    /// <summary>Sets and applies one key of a counter scope over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="key">The key.</param>
    /// <param name="value">The value text.</param>
    /// <returns>A task.</returns>
    private static async Task _ApplyAsync(InProcessSample sample, string scope, string key, string value)
    {
        (_, JsonDocument set) = await sample.PostCommandAsync("settings.set",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["scope"] = scope, ["key"] = key, ["value"] = value }));
        set.Dispose();
        (_, JsonDocument applied) = await sample.PostCommandAsync("settings.apply", JsonSerializer.Serialize(new Dictionary<string,
            string> { ["scope"] = scope }));
        applied.Dispose();
    }

    [Test]
    public async Task RestartOfCounterOneActivatesItsResetValueAndSetsTheCounter()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        SampleCounter counter = sample.App.Services.GetRequiredService<SampleCounter>();
        await _ApplyAsync(sample, "counter:1", "sample.counter.resetValue", "42");
        (string? waitingState, _) = await _RowAsync(sample, "counter:1", "sample.counter.resetValue");

        (int status, JsonDocument restarted) = await sample.PostCommandAsync("sample.counter.restart", "{}", "target=counter:1");
        using JsonDocument answer = restarted;
        (string? state, string? value) = await _RowAsync(sample, "counter:1", "sample.counter.resetValue");
        (string? otherState, _) = await _RowAsync(sample, "counter:2", "sample.counter.resetValue");

        await Assert.That(waitingState).IsEqualTo("waitingForReset");
        await Assert.That(status).IsEqualTo(200).Because(answer.RootElement.GetRawText());
        await Assert.That(answer.RootElement.GetProperty("result").GetProperty("value").GetInt64()).IsEqualTo(42);
        await Assert.That(counter.Read()).IsEqualTo(42);
        await Assert.That(state).IsEqualTo("stored");
        await Assert.That(value).IsEqualTo("42");
        await Assert.That(otherState).IsEqualTo("default").Because("counter 2 kept its own reset value");
    }

    [Test]
    public async Task RestartUsesEachCountersOwnResetValueAndNeedsACounter()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        SampleCounter counter = sample.App.Services.GetRequiredService<SampleCounter>();
        _ = counter.Add(5);
        await _ApplyAsync(sample, "counter:2", "sample.counter.resetValue", "7");

        (int defaultStatus, JsonDocument atDefault) = await sample.PostCommandAsync("sample.counter.restart", "{}", "target=counter:1");
        atDefault.Dispose();
        long afterOne = counter.Read();
        (int ownStatus, JsonDocument own) = await sample.PostCommandAsync("sample.counter.restart", "{}", "target=counter:2");
        own.Dispose();
        long afterTwo = counter.Read();
        (int missingStatus, JsonDocument missing) = await sample.PostCommandAsync("sample.counter.restart", "{}");
        using JsonDocument refused = missing;

        await Assert.That(defaultStatus).IsEqualTo(200);
        await Assert.That(afterOne).IsEqualTo(0).Because("counter 1 has the default reset value 0");
        await Assert.That(ownStatus).IsEqualTo(200).Because("counter 2 keeps its settings in the sample's own manager");
        await Assert.That(afterTwo).IsEqualTo(7);
        await Assert.That(missingStatus).IsEqualTo(400);
        await Assert.That(refused.RootElement.GetProperty("error").GetProperty("message").GetString())
            .IsEqualTo("sample.counter.restart needs a target of kind counter.");
    }
}
