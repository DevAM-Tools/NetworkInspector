// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Status;

/// <summary>The status fields: names, concurrent use, and plugin fields that throw, hang, or belong to a disabled
/// plugin.</summary>
internal sealed class StatusRegistryTests
{
    /// <summary>The fixture plugin.</summary>
    private const string _Plugin = "Test.Status";

    /// <summary>A wait long enough for a slow machine.</summary>
    private static readonly TimeSpan _Wait = TimeSpan.FromSeconds(30);

    [Test]
    public async Task DuplicateRefused()
    {
        StatusRegistry status = new();
        status.AddField("app.one", static () => 1, "Owner A");

        ArgumentException duplicate = Assert.Throws<ArgumentException>(() => status.AddField("app.one", static () => 2, "Owner B"));
        ArgumentException badName = Assert.Throws<ArgumentException>(() => status.AddField("App.One", static () => 2, "Owner B"));

        await Assert.That(duplicate.Message).StartsWith("The status field app.one of Owner B is added already by Owner A.");
        await Assert.That(badName.Message).StartsWith("The status field name 'App.One' is not");
        await Assert.That(StatusRegistry.IsValidName("licenses.state")).IsTrue();
        await Assert.That(StatusRegistry.IsValidName("licenses.")).IsFalse();
        await Assert.That(StatusRegistry.IsValidName(new string('a', 101))).IsFalse();
    }

    [Test]
    public async Task ConcurrentAddAndRead()
    {
        await using CoreHarness harness = new();

        // Eight writers add 50 fields each while a reader reads; every read sees a consistent array.
        using CancellationTokenSource stop = new();
        Task reader = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                _ = await harness.Status.ReadAsync(harness.Containment);
            }
        });
        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (int index = 0; index < 50; index++)
            {
                harness.Status.AddField(Invariant($"t{thread}.f{index}"), () => index, "Owner");
            }
        })));
        await stop.CancelAsync();
        await reader.WaitAsync(_Wait);

        IReadOnlyList<StatusField> fields = await harness.Status.ReadAsync(harness.Containment);
        await Assert.That(fields.Count).IsEqualTo(400);
        await Assert.That(fields.Select(static field => field.Name).Distinct().Count()).IsEqualTo(400);
    }

    [Test]
    public async Task PluginFieldThatThrowsGivesProblemCountsAFaultAndReportsOnce()
    {
        await using CoreHarness harness = new();
        harness.Status.AddPluginField<int>("plugin.broken", static () => throw new InvalidOperationException("boom"), "Test Status", _Plugin);

        _ = await harness.Status.ReadAsync(harness.Containment);
        IReadOnlyList<StatusField> fields = await harness.Status.ReadAsync(harness.Containment);

        await Assert.That(fields.Single().Problem).IsEqualTo("The status field plugin.broken could not be read.");
        await Assert.That(harness.Containment.FaultsOf(_Plugin)).IsEqualTo(2);
        await Assert.That(harness.Messages.Read().Count(static entry => entry.Type == MessageType.Error)).IsEqualTo(1);
    }

    [Test]
    [Category("Slow")] // Slow by design: the field hangs until the 1 s call limit.
    public async Task HungPluginFieldAnswersAtTheLimitWithTheOthersPresent()
    {
        await using CoreHarness harness = new();
        using ManualResetEventSlim gate = new(false);
        harness.Status.AddField("app.answer", static () => 42, "Owner");
        harness.Status.AddPluginField("plugin.hung", () => gate.Wait(_Wait), "Test Status", _Plugin);
        try
        {
            IReadOnlyList<StatusField> fields = await harness.Status.ReadAsync(harness.Containment).AsTask().WaitAsync(
                _Wait);

            await Assert.That(fields[0].Value!.Value.GetInt32()).IsEqualTo(42);
            await Assert.That(fields[1].Value).IsNull();
            await Assert.That(fields[1].Problem).IsEqualTo("The status field plugin.hung did not answer within 1 s.");
        }
        finally
        {
            gate.Set();
        }
    }

    [Test]
    [Category("Slow")] // Slow by design: the field hangs until the 1 s call limit.
    public async Task HungPluginFieldIsNotStartedAgainWhileBusy()
    {
        await using CoreHarness harness = new();
        using ManualResetEventSlim gate = new(false);
        int calls = 0;
        harness.Status.AddPluginField("plugin.hung", () =>
        {
            _ = Interlocked.Increment(ref calls);
            return gate.Wait(_Wait);
        }, "Test Status", _Plugin);
        try
        {
            _ = await harness.Status.ReadAsync(harness.Containment).AsTask().WaitAsync(_Wait);
            IReadOnlyList<StatusField> second = await harness.Status.ReadAsync(harness.Containment).AsTask().WaitAsync(
                _Wait);

            await Assert.That(Volatile.Read(ref calls)).IsEqualTo(1);
            await Assert.That(second.Single().Problem).IsEqualTo("The status field plugin.hung is still running its previous read.");
        }
        finally
        {
            gate.Set();
        }
    }

    [Test]
    [Category("Slow")] // Slow by design: two fields hang until the 1 s call limit.
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task TwoHungFieldsWaitOneLimitInTotal()
    {
        await using CoreHarness harness = new();
        using ManualResetEventSlim gate = new(false);
        harness.Status.AddPluginField("plugin.one", () => gate.Wait(_Wait), "Test Status", _Plugin);
        harness.Status.AddPluginField("plugin.two", () => gate.Wait(_Wait), "Test Status", _Plugin);
        try
        {
            Stopwatch watch = Stopwatch.StartNew();
            IReadOnlyList<StatusField> fields = await harness.Status.ReadAsync(harness.Containment).AsTask().WaitAsync(
                _Wait);
            watch.Stop();

            await Assert.That(fields.All(static field => field.Problem is not null && field.Problem.Contains("did not answer",
                StringComparison.Ordinal))).IsTrue();
            await Assert.That(watch.Elapsed).IsLessThan(TimeSpan.FromSeconds(1.9));
        }
        finally
        {
            gate.Set();
        }
    }

    [Test]
    public async Task DisabledPluginFieldIsOmitted()
    {
        await using CoreHarness harness = new();
        int calls = 0;
        harness.Status.AddField("app.answer", static () => 42, "Owner");
        harness.Status.AddPluginField("plugin.value", () => Interlocked.Increment(ref calls), "Test Status", _Plugin);
        harness.Containment.MarkDisabled(_Plugin, "it hung");

        IReadOnlyList<StatusField> fields = await harness.Status.ReadAsync(harness.Containment);

        await Assert.That(fields.Single().Name).IsEqualTo("app.answer");
        await Assert.That(Volatile.Read(ref calls)).IsEqualTo(0);
    }
}
