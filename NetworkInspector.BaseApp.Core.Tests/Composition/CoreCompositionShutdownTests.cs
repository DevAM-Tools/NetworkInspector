// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The shutdown stage of the jobs: cooperative jobs are awaited within <c>jobs.stopWait</c>, a stubborn one is
/// left and
/// named with the hit sentence, and <c>off</c> waits as long as a job takes.</summary>
[Category("Slow")] // Slow by design: composes the core with a settings folder and waits for jobs.stopWait.
[NotInParallel(nameof(CompositionShutdownTests))]
internal sealed class CompositionShutdownTests
{
    /// <summary>Composes a core in a folder with a <c>jobs.stopWait</c> run override.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="stopWait">The override value.</param>
    /// <returns>The composition.</returns>
    private static async Task<CoreComposition> _ComposeAsync(string folder, string stopWait)
    {
        ApplicationIdentity identity = new("Shutdown.App", "Shutdown App", "ShutdownApp", "1.0.0");
        CoreBuilder builder = new(new CoreOptions(identity, StartMode.NoUi, folder, null, [new RunOverride("jobs.stopWait",
            stopWait)], null))
        {
            ApplicationInventory = TestInventory.Stream,
        };
        CoreStartResult start = await builder.BuildAsync(CancellationToken.None);
        return Expect.NotNull(start.Composition);
    }

    /// <summary>Starts a job that ends <paramref name="after"/> after its cancel.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="name">The job name.</param>
    /// <param name="after">The time the job still runs after the cancel.</param>
    private static void _StartLateJob(CoreComposition core, string name, TimeSpan after)
    {
        // The job's own work under test: it waits for its cancel, then still runs for a while before it ends.
        bool started = core.Jobs.TryStart(new JobRequest(name, "Ends a while after its cancel.", "test", "Test Owner"), async job =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, job.Cancellation);
            }
            catch (OperationCanceledException)
            {
                // The cancel arrived; the job finishes its work below.
            }

            await Task.Delay(after, CancellationToken.None);
        }, out _, out _);
        if (!started)
        {
            throw new InvalidOperationException("The job did not start.");
        }
    }

    /// <summary>The Warning texts of source <c>jobs</c>.</summary>
    /// <param name="core">The composition.</param>
    /// <returns>The texts.</returns>
    private static string[] _JobWarnings(CoreComposition core) =>
        [.. core.Messages.Read().Where(static entry => entry.Type == MessageType.Warning && entry.Source == "jobs").Select(
            static entry => entry.Text)];

    /// <summary>Every line of the log files of a settings folder.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <returns>The lines.</returns>
    private static string[] _LogLines(string folder) =>
        [.. Directory.EnumerateFiles(Path.Combine(folder, "logs"), "*.log").SelectMany(static file => File.ReadAllLines(file))];

    [Test]
    public async Task JobLeftRunningGivesWarning()
    {
        using TempFolder folder = new();
        CoreComposition core = await _ComposeAsync(folder.Path, "1 s");
        using ManualResetEventSlim gate = new(false);

        // A blocking job that ignores its token until the test ends.
        _ = core.Jobs.TryStartBlocking(new JobRequest("Stubborn", "Ignores cancellation.", "test", "Test Owner"), _ => gate.Wait(TimeSpan.FromSeconds(30)),
            out JobHandle? job, out _);
        try
        {
            await core.DisposeAsync();

            string warning = _JobWarnings(core).Single();
            await Assert.That(warning).StartsWith(Invariant($"Job {Expect.NotNull(job).Id.Value} (Stubborn) did not end and is left running"));
            await Assert.That(warning).Contains("jobs.stopWait");
        }
        finally
        {
            gate.Set();
        }
    }

    [Test, Property("Card", "TEST-JOBS-LIMIT-STOP-WAIT")]
    [NotInParallel] // Measures elapsed time: tests beside it would stretch the measured time.
    public async Task StopWaitAtOverAndOff()
    {
        // At 1 s: a job that ends 0.5 s after its cancel is awaited and nothing is reported.
        using TempFolder cooperative = new();
        CoreComposition first = await _ComposeAsync(cooperative.Path, "1 s");
        _StartLateJob(first, "Cooperative", TimeSpan.FromMilliseconds(500));
        long start = Stopwatch.GetTimestamp();
        await first.DisposeAsync();
        TimeSpan cooperativeTook = Stopwatch.GetElapsedTime(start);

        // At 1 s: a job that ignores its cancel is left after about 1 s, named with the hit sentence in the log.
        using TempFolder stubborn = new();
        CoreComposition second = await _ComposeAsync(stubborn.Path, "1 s");
        using ManualResetEventSlim gate = new(false);
        _ = second.Jobs.TryStartBlocking(new JobRequest("Stubborn", "Ignores cancellation.", "test", "Test Owner"), _ => gate.Wait(TimeSpan.FromSeconds(30)),
            out _, out _);
        start = Stopwatch.GetTimestamp();
        await second.DisposeAsync();
        TimeSpan stubbornTook = Stopwatch.GetElapsedTime(start);
        gate.Set();

        // Off: a job that ends 1.5 s after its cancel is awaited.
        using TempFolder unlimited = new();
        CoreComposition third = await _ComposeAsync(unlimited.Path, "off");
        _StartLateJob(third, "Slow", TimeSpan.FromMilliseconds(1_500));
        start = Stopwatch.GetTimestamp();
        await third.DisposeAsync();
        TimeSpan offTook = Stopwatch.GetElapsedTime(start);

        await Assert.That(_JobWarnings(first)).IsEmpty();
        await Assert.That(cooperativeTook).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(450));
        await Assert.That(stubbornTook).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(900)).And.IsLessThan(TimeSpan
            .FromSeconds(5));
        await Assert.That(_LogLines(stubborn.Path).Any(static line => line.Contains("(Stubborn) did not end", StringComparison.Ordinal)
            && line.Contains("jobs.stopWait", StringComparison.Ordinal))).IsTrue();
        await Assert.That(_JobWarnings(third)).IsEmpty();
        await Assert.That(offTook).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(1_450));
    }
}
