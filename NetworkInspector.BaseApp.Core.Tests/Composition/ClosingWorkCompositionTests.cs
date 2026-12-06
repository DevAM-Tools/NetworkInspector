// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The closing work in a composed core: it runs once, first in the shutdown, also when no host ran it; the
/// shutdown names
/// each stage, the job stage with the jobs it waits for; a plugin stages its closing work through its
/// builder.</summary>
/// <remarks>Host effect: contained (each composition writes only into the test's own temporary folder).</remarks>
[Category("Slow")] // Slow by design: composes the whole core.
public sealed class ClosingWorkCompositionTests
{
    [Test]
    public async Task DisposeRunsTheClosingWorkFirstOnceWhenNoHostDid()
    {
        using TempFolder folder = new();
        int ran = 0;
        bool commandsOpen = false;
        CoreComposition? composed = null;
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder => builder.Closing.Add("count",
            async cancel =>
        {
            ran++;

            // First in the shutdown: a command still runs, so the pipeline has not completed yet.
            JsonCommandAnswer status = await Expect.NotNull(composed).Commands.RunJsonAsync("app.status", "{}"u8.ToArray(),
                CommandOrigin.Ui,
                new(), cancel);
            commandsOpen = status.Ok;
        }, "Test Owner"));
        composed = core;

        await core.DisposeAsync();
        await core.RunClosingWorkAsync(CancellationToken.None);

        await Assert.That(ran).IsEqualTo(1);
        await Assert.That(commandsOpen).IsTrue();
        await Assert.That(core.Shutdown.Current).IsEqualTo("releasing the settings");
    }

    [Test]
    public async Task HostCallAndDisposeRunEachPieceOnce()
    {
        using TempFolder folder = new();
        int ran = 0;
        CoreComposition core = await TestComposition.BuildAsync(folder.Path, builder => builder.Closing.Add("count", _ =>
        {
            ran++;
            return Task.CompletedTask;
        }, "Test Owner"));

        await core.RunClosingWorkAsync(CancellationToken.None);
        await core.RunClosingWorkAsync(CancellationToken.None);
        await core.DisposeAsync();

        await Assert.That(ran).IsEqualTo(1);
    }

    [Test]
    public async Task JobStageNamesTheJobItWaitsFor()
    {
        using TempFolder folder = new();
        CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        string? seen = null;
        bool started = core.Jobs.TryStart(new JobRequest("Watcher", "Reads the step at its cancel.", "test", "Test Owner"), async job =>
        {
            // The job's own work under test: at its cancel it reads the step the shutdown is in.
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, job.Cancellation);
            }
            catch (OperationCanceledException)
            {
                seen = core.Shutdown.Current;
            }
        }, out JobHandle? handle, out _);

        await core.DisposeAsync();

        await Assert.That(started).IsTrue();
        await Assert.That(seen).IsEqualTo(Invariant($"waiting for jobs: Watcher (job {Expect.NotNull(handle).Id.Value})"));
    }

    [Test]
    public async Task JobStageNamesFiveJobsAndCountsTheRest()
    {
        using TempFolder folder = new();
        CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        string? seen = null;
        for (int index = 1; index <= 6; index++)
        {
            _ = core.Jobs.TryStart(new JobRequest(Invariant($"Job{index}"), "Waits for its cancel.", "test", "Test Owner"),
                static async job => await Task.Delay(Timeout.InfiniteTimeSpan, job.Cancellation), out _, out _);
        }

        _ = core.Jobs.TryStart(new JobRequest("Watcher", "Reads the step at its cancel.", "test", "Test Owner"), async job =>
        {
            // The job's own work under test: at its cancel it reads the step the shutdown is in.
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, job.Cancellation);
            }
            catch (OperationCanceledException)
            {
                seen = core.Shutdown.Current;
            }
        }, out _, out _);

        await core.DisposeAsync();

        await Assert.That(seen).StartsWith("waiting for jobs: Job1 (job ");
        await Assert.That(seen).EndsWith(" and 2 more");
        await Assert.That(Expect.NotNull(seen).Split(", ").Length).IsEqualTo(5);
    }

    [Test]
    public async Task PluginStagesItsClosingWorkAndTheBuilderGuardsIt()
    {
        using TempFolder folder = new();
        ClosingGuardsPlugin.Reset();
        CoreComposition core = await TestComposition.BuildAsync(folder.Path,
            static builder => TestComposition.WithTestKind(builder, static kinds => kinds
                .AddBuiltIn<ClosingGuardsPlugin>()));
        await TestComposition.AcceptAndLoadAsync(core);
        PluginRow row = core.Plugins.Rows().Single(static row => row.Name == "Test.ClosingGuards");

        await core.DisposeAsync();

        await Assert.That(row.State).IsEqualTo(PluginState.Loaded).Because(row.Reason ?? string.Empty);
        await Assert.That(ClosingGuardsPlugin.Refusals).IsEquivalentTo([
            "ArgumentNullException",
            "ArgumentException: The name of closing work must not be empty.",
            "ArgumentException: The name of closing work holds 65 characters; the most is 64.",
            "ArgumentException: The closing work guards.save is added twice by Closing Guards Plugin.",
        ], CollectionOrdering.Matching);
        await Assert.That(ClosingGuardsPlugin.Ran).IsEqualTo(1);
        await Assert.That(() => Expect.NotNull(ClosingGuardsPlugin.Builder).AddClosingWork("late", static _ => Task
            .CompletedTask))
            .Throws<InvalidOperationException>();
    }
}

/// <summary>A built-in test plugin that tries every refused call of <see cref="BasePluginBuilder.AddClosingWork"/> and
/// stages one
/// piece that counts its runs.</summary>
/// <remarks>Static state: only
/// <see cref="ClosingWorkCompositionTests.PluginStagesItsClosingWorkAndTheBuilderGuardsIt"/> loads it.</remarks>
[PluginEntry("Test.ClosingGuards", "Closing Guards Plugin", "Tries the refused closing work calls.")]
public sealed class ClosingGuardsPlugin : ITestPlugin
{
    /// <summary>The refusals as <c>Type: message</c> (the message only for argument exceptions with a sentence of their
    /// own).</summary>
    internal static List<string> Refusals { get; } = [];

    /// <summary>How often the staged piece ran.</summary>
    internal static int Ran;

    /// <summary>The builder, kept to show that it refuses closing work after the commit.</summary>
    internal static TestPluginBuilder? Builder { get; private set; }

    /// <summary>Clears the static state before a run.</summary>
    internal static void Reset()
    {
        Refusals.Clear();
        Ran = 0;
        Builder = null;
    }

    /// <inheritdoc/>
    public void Configure(TestPluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Builder = builder;
        _Try(() => builder.AddClosingWork("guards.null", null!), withMessage: false);
        _Try(() => builder.AddClosingWork(" ", static _ => Task.CompletedTask), withMessage: true);
        _Try(() => builder.AddClosingWork(new string('x', 65), static _ => Task.CompletedTask), withMessage: true);
        builder.AddClosingWork("guards.save", static cancel =>
        {
            _ = Interlocked.Increment(ref Ran);
            return Task.CompletedTask;
        });
        _Try(() => builder.AddClosingWork("guards.save", static _ => Task.CompletedTask), withMessage: true);
    }

    /// <summary>Runs a call that must be refused and records the refusal.</summary>
    /// <param name="call">The call.</param>
    /// <param name="withMessage">Whether to record the message (without the parameter suffix).</param>
    private static void _Try(Action call, bool withMessage)
    {
        try
        {
            call();
            Refusals.Add("accepted");
        }
        catch (ArgumentException exception)
        {
            string message = exception.Message;
            int suffix = message.IndexOf(" (Parameter", StringComparison.Ordinal);
            string sentence = suffix < 0
                ? message
                : message[..suffix];
            Refusals.Add(withMessage
                ? Invariant($"{exception.GetType().Name}: {sentence}")
                : exception.GetType().Name);
        }
    }
}
