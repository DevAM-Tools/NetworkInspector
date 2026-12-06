// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The setting behind the sample's app menu entry <c>Count on start</c>: on, the run starts with one count;
/// the entry's command
/// switches it and applies it. The live branch Sample ▸ Counters follows the named counters, and a remove of no counter
/// is NotFound.</summary>
/// <remarks>Contained: the sample in process with its own settings folder; the run override lasts for this run
/// only.</remarks>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class SampleMenuTests
{
    [Test]
    public async Task CountOnStartAddsOneAtTheStartAndTheToggleSwitchesItBothWays()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", "sample.countOnStart=true");

        // Before the licenses are accepted no plugin runs, so the counter holds the start's count only.
        long atStart = await _CounterAsync(sample);
        await sample.AcceptLicensesAsync();
        bool first = await _ToggleAsync(sample);
        string? afterFirst = await _ValueAsync(sample);
        bool second = await _ToggleAsync(sample);
        string? afterSecond = await _ValueAsync(sample);

        await Assert.That(atStart).IsEqualTo(1);
        await Assert.That(first).IsFalse();
        await Assert.That(afterFirst).IsEqualTo("false");
        await Assert.That(second).IsTrue();
        await Assert.That(afterSecond).IsEqualTo("true");
    }

    [Test]
    public async Task CountersBranchFollowsTheNamedCountersAlsoTwoOfOneNameAndARemoveOfNoneIsNotFound()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        AppMenuEntries menu = sample.App.Services.GetRequiredService<AppMenuEntries>();

        // Two counters of one name get two entries; the oldest of them goes first on a remove.
        Task<string[]> three = _CountersWhenAsync(menu, 3);
        foreach (string name in (string[])["Same", "Same", "Other"])
        {
            (int created, JsonDocument answer) = await sample.PostCommandAsync("sample.counter.create", Invariant($"{{\"name\":\"{name}\",\"startValue\":0}}"));
            answer.Dispose();
            await Assert.That(created).IsEqualTo(200);
        }

        string[] labels = await three;
        Task<string[]> two = _CountersWhenAsync(menu, 2);
        (int removed, JsonDocument removeAnswer) = await sample.PostCommandAsync("sample.counter.remove", "{\"name\":\"Same\"}");
        removeAnswer.Dispose();
        string[] left = await two;
        (int missing, JsonDocument missingAnswer) = await sample.PostCommandAsync("sample.counter.remove", "{\"name\":\"None\"}");
        string? code;
        using (missingAnswer)
        {
            code = missingAnswer.RootElement.GetProperty("error").GetProperty("code").GetString();
        }

        await Assert.That(labels).IsEquivalentTo(["Same", "Same", "Other"], CollectionOrdering.Matching);
        await Assert.That(removed).IsEqualTo(200);
        await Assert.That(left).IsEquivalentTo(["Same", "Other"], CollectionOrdering.Matching);
        await Assert.That(missing).IsNotEqualTo(200);
        await Assert.That(code).IsEqualTo("NotFound");
    }

    /// <summary>The labels of the runtime entries under <c>Sample/Counters</c> once there are <paramref name="count"/>
    /// of them,
    /// waiting on <see cref="AppMenuEntries.Changed"/> (bounded, 10 s).</summary>
    /// <param name="menu">The runtime entries.</param>
    /// <param name="count">The count to wait for.</param>
    /// <returns>The labels in menu order.</returns>
    /// <exception cref="TimeoutException">The count did not come within 10 s.</exception>
    private static async Task<string[]> _CountersWhenAsync(AppMenuEntries menu, int count)
    {
        TaskCompletionSource<string[]> reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs args)
        {
            string[] labels = [.. menu.Current.Where(static entry => entry.Entry.Path.StartsWith("Sample/Counters/", StringComparison
                .Ordinal))
                .Select(static entry => entry.Entry.Label.Resolve(new(), "en"))];
            if (labels.Length == count)
            {
                _ = reached.TrySetResult(labels);
            }
        }

        menu.Changed += Check;
        try
        {
            Check(null, EventArgs.Empty);
            return await reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            menu.Changed -= Check;
        }
    }

    /// <summary>The status field <c>sampleCounter</c> of <c>app.status</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The value.</returns>
    private static async Task<long> _CounterAsync(InProcessSample sample)
    {
        (int status, JsonDocument answer) = await sample.PostCommandAsync("app.status", "{}");
        using (answer)
        {
            await Assert.That(status).IsEqualTo(200);
            return answer.RootElement.GetProperty("result").GetProperty("fields").EnumerateArray()
                .First(static field => field.GetProperty("name").GetString() == "sampleCounter").GetProperty("value").GetInt64();
        }
    }

    /// <summary>Runs <c>sample.countOnStart.toggle</c>.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>Whether the setting is on afterwards.</returns>
    private static async Task<bool> _ToggleAsync(InProcessSample sample)
    {
        (int status, JsonDocument answer) = await sample.PostCommandAsync("sample.countOnStart.toggle", "{}");
        using (answer)
        {
            await Assert.That(status).IsEqualTo(200).Because(answer.RootElement.GetRawText());
            return answer.RootElement.GetProperty("result").GetProperty("on").GetBoolean();
        }
    }

    /// <summary>The applied value of <c>sample.countOnStart</c> as <c>settings.read</c> shows it.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The value text.</returns>
    private static async Task<string?> _ValueAsync(InProcessSample sample)
    {
        (_, JsonDocument read) = await sample.PostCommandAsync("settings.read", "{\"scope\":\"application\",\"key\":\"sample.countOnStart\"}");
        using (read)
        {
            return read.RootElement.GetProperty("result").GetProperty("rows")[0].GetProperty("valueText").GetString();
        }
    }
}
