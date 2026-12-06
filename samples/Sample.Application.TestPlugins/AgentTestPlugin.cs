// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.TestPlugins;

/// <summary>Parameters of <c>test.job.start</c>.</summary>
/// <param name="Name">The job name.</param>
/// <param name="IgnoreCancel">Whether the job ignores its cancellation.</param>
public sealed record TestJobParameters(string Name, bool IgnoreCancel = false);

/// <summary>The id of a started job.</summary>
/// <param name="Job">The id.</param>
public sealed record TestJobStarted(long Job);

/// <summary>Parameters of <c>test.messages.emit</c>.</summary>
/// <param name="Count">Messages per thread, 1 to 100,000.</param>
/// <param name="Prefix">The start of every text.</param>
/// <param name="Threads">Emitting threads, 1 to 16.</param>
public sealed record TestEmitParameters(int Count, string Prefix, int Threads = 1);

/// <summary>The longest single emit of a <c>test.messages.emit</c> call.</summary>
/// <param name="LongestMicroseconds">The longest <c>Emit</c> in microseconds.</param>
/// <param name="LongestIndex">The message number of the longest emit (on its thread).</param>
/// <param name="OverOneMillisecond">How many emits took longer than 1 ms, all threads together.</param>
public sealed record TestEmitResult(long LongestMicroseconds, int LongestIndex, int OverOneMillisecond);

/// <summary>Parameters of <c>test.messages.raise</c>.</summary>
/// <param name="Text">The text, any characters (markup included: the message list must show it as text).</param>
/// <param name="Source">The plugin's own source after its plugin name, any characters; empty for the plugin name
/// alone.</param>
/// <param name="Type">The message type: <c>info</c>, <c>warning</c>, or <c>error</c> (the default).</param>
/// <param name="Count">How often the same message arrives, 1 to 100,000.</param>
/// <param name="Exception">The message of an exception that is thrown and caught before the emit, so it carries a stack
/// trace; null
/// for a message without exception.</param>
/// <param name="Instance">The instance the message belongs to, <c>kind:instance</c> (for example <c>counter:1</c>);
/// null for none.</param>
public sealed record TestRaiseParameters(string Text, string Source = "", string Type = "error", int Count = 1,
    string? Exception = null,
    string? Instance = null);

/// <summary>Commands that hold, fail, and misbehave for the agent tests; nothing runs at start.</summary>
[PluginEntry("testplugins.agent", "Agent test plugin", "Commands that hold, fail, and misbehave for the agent tests.")]
public sealed class AgentTestPlugin : ISamplePlugin
{
    /// <summary><c>test.job.start</c>: starts a job that loops until cancelled (or ignores the cancel).</summary>
    public static CommandDefinition<TestJobParameters, TestJobStarted> JobStart { get; } = new("test.job.start",
        "Starts a job that runs until cancelled.", CommandKind.Change);

    /// <summary><c>test.messages.emit</c>: emits many distinct Info messages on dedicated threads and measures each
    /// emit.</summary>
    public static CommandDefinition<TestEmitParameters, TestEmitResult> MessagesEmit { get; } = new("test.messages.emit",
        "Emits distinct Info messages on dedicated threads and answers the longest single emit.", CommandKind.Change);

    /// <summary><c>test.messages.raise</c>: emits one message with any text and source, optionally with a thrown
    /// exception (a test
    /// aid for the Messages page: hostile plugin text and stack traces).</summary>
    public static CommandDefinition<TestRaiseParameters, Done> MessagesRaise { get; } = new("test.messages.raise",
        "Test device: emits one message of type info, warning, or error (default) with any text and source count times; exception "
        + "names the message of an exception that is thrown and caught first, so the message carries its stack trace; instance "
        + "(kind:instance) names the instance it belongs to.", CommandKind.Change,
        validate: static parameters => parameters switch
        {
            { Count: < 1 or > 100_000 } => new CommandError(CommandErrorCode.InvalidParameters, "count must be 1 to 100000.", "count"),
            { Text.Length: 0 } => new CommandError(CommandErrorCode.InvalidParameters, "text must not be empty.", "text"),
            { Type: not ("info" or "warning" or "error") } => new CommandError(CommandErrorCode.InvalidParameters,
                "type must be info, warning, or error.", "type"),
            { Instance: { } instance } when !TargetInstanceId.TryParse(instance, out _, out _) => new CommandError(
                CommandErrorCode.InvalidParameters, "instance must be kind:instance, for example counter:1.", "instance"),
            _ => null,
        });

    /// <summary><c>test.plugin.crash</c>: a thread the plugin created throws.</summary>
    public static CommandDefinition<NoParameters, Done> Crash { get; } = new("test.plugin.crash",
        "Starts a thread that throws; the unhandled exception ends the process.", CommandKind.Change);

    /// <summary><c>test.cancel.self</c>: answers Cancelled on purpose, so the agent surfaces can show that
    /// code.</summary>
    public static CommandDefinition<NoParameters, Done> CancelSelf { get; } = new("test.cancel.self",
        "Answers Cancelled on purpose; shows how a cancelled command looks on every surface.", CommandKind.Change);

    /// <summary><c>test.counter.slow</c>: waits on a named gate (a test device; Read so it runs at once and never
    /// blocks a queue).</summary>
    public static CommandDefinition<TestGateParameters, Done> CounterSlow { get; } = new("test.counter.slow",
        "Test device: waits until test.gate.open opens the named gate; Read so it never blocks a queue.", CommandKind.Read);

    /// <summary><c>test.gate.open</c>: opens a named gate (a test device).</summary>
    public static CommandDefinition<TestGateParameters, Done> GateOpen { get; } = new("test.gate.open",
        "Test device: opens the named gate that test.counter.slow waits on.", CommandKind.Read);

    /// <summary><c>test.console.write</c>: writes to the console from plugin code.</summary>
    public static CommandDefinition<TestConsoleParameters, Done> ConsoleWrite { get; } = new("test.console.write",
        "Writes a text to the console from plugin code; raw writes it with a bare line break and flushes.", CommandKind.Change);

    /// <summary><c>test.needs.app</c>: needs the running application (refused in a standalone command-line
    /// call).</summary>
    public static CommandDefinition<NoParameters, Done> NeedsApp { get; } = new("test.needs.app",
        "Test device: needs the running application, so a standalone command-line call refuses it.", CommandKind.Read,
        needsRunningApplication: true);

    /// <summary><c>test.job.make</c>: starts a job that settles in a named state (a test aid for the Jobs page:
    /// pending, running
    /// without a total, a percent, failed with a reason, cancelled).</summary>
    public static CommandDefinition<TestJobMakeParameters, TestJobStarted> JobMake { get; } = new("test.job.make",
        "Test device: starts a job that settles in state: pending (held until test.gate.open opens gate), running-no-total, "
        + "percent:{0-100} (held until cancelled), failed:{reason} (an IOException with the reason), or cancelled; answers once settled.",
        CommandKind.Change, validate: static parameters => _CheckMake(parameters));

    /// <summary><c>test.job.flood</c>: starts a job that reports a status of a given size as fast as it can (a test aid
    /// for the bound
    /// of job texts, <c>jobs.textLength</c>).</summary>
    public static CommandDefinition<TestJobFloodParameters, TestJobStarted> JobFlood { get; } = new("test.job.flood",
        "Test device: starts a job that reports a status of characters (1 to 10,000,000) as fast as it can for seconds (1 to 60), or "
        + "count times (1 to 1,000,000,000) when count is given, then completes with the number of reports as its count.",
        CommandKind.Change, validate: static parameters => _CheckFlood(parameters));

    /// <summary>The longest time a held pending job keeps its starter thread before it starts anyway. Tuning: longer
    /// than any
    /// journey that reads the pending job, short enough that a test which never opens its gate frees the thread within
    /// the run.</summary>
    private static readonly TimeSpan _HoldBound = TimeSpan.FromMinutes(5);

    /// <summary>The longest wait of <c>test.job.make</c> for its job to settle.</summary>
    private static readonly TimeSpan _SettleBound = TimeSpan.FromSeconds(20);

    /// <summary>The pending job the current thread is starting, or null: set only on the dedicated starter thread of a
    /// held pending
    /// job, so the Changed handler holds that thread and no other.</summary>
    /// <remarks>Thread-static on purpose: the job manager raises Changed on the thread that changed the list, so the
    /// starter thread
    /// is the one inside the add's raise; every other thread sees null and passes at once.</remarks>
    [ThreadStatic]
    private static PendingHold? _Hold;

    /// <summary>The gates by name; created by the first waiter or opener.</summary>
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _Gates = new(StringComparer.Ordinal);

    /// <summary>The jobs.</summary>
    private JobManager? _Jobs;

    /// <summary>The message sink of the plugin.</summary>
    private IMessageSink? _Messages;

    /// <inheritdoc/>
    public void Configure(SamplePluginBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        _Jobs = builder.Jobs;
        _Messages = builder.Messages;
        builder.Jobs.Changed += _OnJobsChanged;
        builder.AddCommand(JobStart, _StartJob);
        builder.AddCommand(JobMake, _MakeJobAsync);
        builder.AddCommand(JobFlood, _FloodJob);
        builder.AddCommand(MessagesEmit, _EmitMessages);
        builder.AddCommand(MessagesRaise, _RaiseMessage);
        builder.AddCommand(NeedsApp, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())));
        builder.AddCommand(CounterSlow, async (parameters, context) =>
        {
            await _Gate(parameters.Gate).Task.WaitAsync(context.Cancellation).ConfigureAwait(false);
            return CommandResult.Ok<Done>(new());
        });
        builder.AddCommand(GateOpen, (parameters, context) =>
        {
            _ = _Gate(parameters.Gate).TrySetResult();
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
        builder.AddCommand(ConsoleWrite, static (parameters, _) =>
        {
            if (parameters.Raw)
            {
                Console.Out.Write(parameters.Text + "\n");
                Console.Out.Flush();
            }
            else
            {
                Console.WriteLine(parameters.Text);
            }

            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
        builder.AddCommand(CancelSelf, static (_, _) => ValueTask.FromResult(CommandResult.Fail<Done>(
            new CommandError(CommandErrorCode.Cancelled, "test.cancel.self was cancelled on purpose."))));
        builder.AddCommand(Crash, static (_, _) =>
        {
            Thread thread = new(CrashSite.ThrowNow) { IsBackground = true };
            thread.Start();
            return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
        });
    }

    /// <summary>The gate of a name, created on first use.</summary>
    /// <param name="name">The gate name.</param>
    /// <returns>The gate.</returns>
    private TaskCompletionSource _Gate(string name) =>
        _Gates.GetOrAdd(name, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    /// <summary>Emits <c>count</c> messages on each of <c>threads</c> dedicated threads released together.</summary>
    /// <param name="parameters">Count, prefix, and threads.</param>
    /// <param name="context">The call.</param>
    /// <returns>The longest emit in microseconds.</returns>
    private ValueTask<CommandResult<TestEmitResult>> _EmitMessages(TestEmitParameters parameters,
        CommandContext context)
    {
        if (parameters.Count is < 1 or > 100_000 || parameters.Threads is < 1 or > 16 || _Messages is not { } messages)
        {
            return ValueTask.FromResult(CommandResult.Fail<TestEmitResult>(new CommandError(CommandErrorCode
                .InvalidParameters,
                "count must be 1 to 100000 and threads 1 to 16.", "count")));
        }

        // Dedicated threads, released together by a barrier, so the emits of all threads overlap.
        long[] longest = new long[parameters.Threads];
        int[] longestIndex = new int[parameters.Threads];
        int over = 0;
        long oneMillisecond = Stopwatch.Frequency / 1_000;
        using Barrier start = new(parameters.Threads);
        Thread[] threads = new Thread[parameters.Threads];
        for (int thread = 0; thread < threads.Length; thread++)
        {
            int index = thread;
            threads[thread] = new Thread(() =>
            {
                start.SignalAndWait();
                for (int message = 0; message < parameters.Count; message++)
                {
                    string text = parameters.Threads == 1
                        ? Invariant($"{parameters.Prefix} {message}")
                        : Invariant($"{parameters.Prefix} {index} {message}");
                    long before = Stopwatch.GetTimestamp();
                    messages.Emit(MessageType.Info, "test", text);
                    long took = Stopwatch.GetTimestamp() - before;
                    if (took > oneMillisecond)
                    {
                        _ = Interlocked.Increment(ref over);
                    }

                    if (took > longest[index])
                    {
                        longest[index] = took;
                        longestIndex[index] = message;
                    }
                }
            }) { IsBackground = true };
            threads[thread].Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        int worst = Array.IndexOf(longest, longest.Max());
        return ValueTask.FromResult(CommandResult.Ok(new TestEmitResult(longest[worst] * 1_000_000 / Stopwatch
            .Frequency, longestIndex[worst],
            Volatile.Read(ref over))));
    }

    /// <summary>Emits the message of <c>test.messages.raise</c> <c>count</c> times through the plugin's sink.</summary>
    /// <param name="parameters">Text, source, type, count, and exception message; the definition checked them.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done; Failed when the plugin has no message sink.</returns>
    private ValueTask<CommandResult<Done>> _RaiseMessage(TestRaiseParameters parameters, CommandContext context)
    {
        if (_Messages is not { } messages)
        {
            return ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.Failed, "The plugin has no message sink.")));
        }

        // A thrown exception carries frames; one created with new has none, so the details would show no stack trace.
        // One exception for
        // the whole call keeps the key equal, so the count arrivals collapse into one entry.
        InvalidOperationException? exception = null;
        if (parameters.Exception is { } text)
        {
            try
            {
                throw new InvalidOperationException(text);
            }
            catch (InvalidOperationException caught)
            {
                exception = caught;
            }
        }

        MessageType type = parameters.Type switch
        {
            "info" => MessageType.Info,
            "warning" => MessageType.Warning,
            _ => MessageType.Error,
        };
        for (int i = 0; i < parameters.Count; i++)
        {
            messages.Emit(type, parameters.Source, parameters.Text, parameters.Instance, exception);
        }

        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Starts a looping job.</summary>
    /// <param name="parameters">Name and cancel behavior.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id.</returns>
    private ValueTask<CommandResult<TestJobStarted>> _StartJob(TestJobParameters parameters, CommandContext context)
    {
        bool ignore = parameters.IgnoreCancel;
        if (_Jobs is null || !_Jobs.TryStart(new JobRequest(parameters.Name, "Runs until cancelled.", "test.job", "Agent test plugin"), async job =>
        {
            // The job's own work under test: it loops until cancelled, or forever when it ignores the cancel.
            while (ignore || !job.Cancellation.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), ignore
                    ? CancellationToken.None
                    : job.Cancellation).ConfigureAwait(false);
            }
        }, out JobHandle? handle, out _))
        {
            return ValueTask.FromResult(CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed,
                "The job did not start.")));
        }

        return ValueTask.FromResult(CommandResult.Ok(new TestJobStarted(handle.Id.Value)));
    }

    /// <summary>Checks the parameters of <c>test.job.flood</c>.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal naming the parameter out of range, or null when all are in range.</returns>
    /// <remarks>The ranges keep a test device bounded: two texts of at most 10,000,000 characters (40 MB) and at most a
    /// minute of
    /// load on one thread.</remarks>
    private static CommandError? _CheckFlood(TestJobFloodParameters parameters) => parameters switch
    {
        { Characters: < 1 or > 10_000_000 } => new CommandError(CommandErrorCode.InvalidParameters, "characters must be 1 to 10000000.",
            "characters"),
        { Seconds: < 1 or > 60 } => new CommandError(CommandErrorCode.InvalidParameters, "seconds must be 1 to 60.", "seconds"),
        { Count: < 1 or > 1_000_000_000 } => new CommandError(CommandErrorCode.InvalidParameters, "count must be 1 to 1000000000.",
            "count"),
        _ => null,
    };

    /// <summary>Starts the job of <c>test.job.flood</c> and answers its id at once.</summary>
    /// <param name="parameters">Name, characters, seconds, and count; the definition checked them.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id; Failed when the plugin has no job manager or the manager refused the job.</returns>
    /// <remarks>The job alternates between two texts of the given size that differ from their first character on
    /// (<c>AAA…</c>,
    /// <c>BBB…</c>), so every report hands the readers another reference and another start, the worst case of a
    /// reader's cache, at no
    /// cost per report: the texts are built once. It runs on one thread without a pause until its count or its seconds
    /// are reached
    /// (it reads the clock every 1,024 reports), or it is cancelled; then it sets its count to the reports it
    /// made.</remarks>
    private ValueTask<CommandResult<TestJobStarted>> _FloodJob(TestJobFloodParameters parameters,
        CommandContext context)
    {
        if (_Jobs is not { } jobs)
        {
            return ValueTask.FromResult(CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed,
                "The plugin has no job manager.")));
        }

        JobRequest request = new(parameters.Name, "Reports a status of many characters as fast as it can.", "test.job", "Agent test plugin",
            "reports");
        TimeSpan budget = TimeSpan.FromSeconds(parameters.Seconds);
        if (!jobs.TryStart(request, async job =>
        {
            await Task.Yield();
            string[] texts = [new string('A', parameters.Characters), new string('B', parameters.Characters)];
            long limit = parameters.Count ?? long.MaxValue;
            Stopwatch watch = Stopwatch.StartNew();
            long reports = 0;
            while (reports < limit && !job.Cancellation.IsCancellationRequested)
            {
                job.Progress.SetStatus(texts[reports & 1]);
                reports++;
                if ((reports & 1023) == 0 && watch.Elapsed >= budget)
                {
                    break;
                }
            }

            job.Progress.SetCount(reports);
        }, out JobHandle? handle, out JobFailure? failure))
        {
            return ValueTask.FromResult(CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed,
                failure.Value.Message)));
        }

        return ValueTask.FromResult(CommandResult.Ok(new TestJobStarted(handle.Id.Value)));
    }

    /// <summary>Checks the state form of <c>test.job.make</c>.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal naming <c>state</c> or <c>gate</c>, or null when the form holds.</returns>
    private static CommandError? _CheckMake(TestJobMakeParameters parameters) => parameters.State switch
    {
        "pending" when string.IsNullOrEmpty(parameters.Gate) => new CommandError(CommandErrorCode.InvalidParameters,
            "gate must name the gate that releases a pending job.", "gate"),
        "pending" or "running-no-total" or "cancelled" => null,
        _ when parameters.State.StartsWith("percent:", StringComparison.Ordinal) => _PercentOf(parameters.State) is null
            ? new CommandError(CommandErrorCode.InvalidParameters, "percent must be percent:0 to percent:100.", "state")
            : null,
        _ when parameters.State.StartsWith("failed:", StringComparison.Ordinal) && parameters.State.Length > "failed:".Length => null,
        _ => new CommandError(CommandErrorCode.InvalidParameters,
            "state must be pending, running-no-total, percent:{0-100}, failed:{reason}, or cancelled.", "state"),
    };

    /// <summary>The percent of a <c>percent:{n}</c> state.</summary>
    /// <param name="state">The state text, starting with <c>percent:</c>.</param>
    /// <returns>0 to 100, or null when the number is missing or out of range.</returns>
    private static int? _PercentOf(string state) =>
        int.TryParse(state.AsSpan("percent:".Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo
            .InvariantCulture,
            out int percent) && percent <= 100
            ? percent
            : null;

    /// <summary>Starts the job of <c>test.job.make</c> and answers once it settled in the asked state.</summary>
    /// <param name="parameters">Name, state, and gate; the definition checked the state form.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id; Failed when the job manager refused the job or it did not settle within
    /// <see cref="_SettleBound"/>.</returns>
    private async ValueTask<CommandResult<TestJobStarted>> _MakeJobAsync(TestJobMakeParameters parameters,
        CommandContext context)
    {
        if (_Jobs is not { } jobs)
        {
            return CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed, "The plugin has no job manager."));
        }

        JobRequest request = new(parameters.Name, "Settles in the state the test asked for.", "test.job", "Agent test plugin", "steps");
        if (parameters.State == "pending")
        {
            return await _HoldPendingAsync(jobs, request, parameters.Gate!, context.Cancellation).ConfigureAwait(
                false); // Non-null: _CheckMake.
        }

        // The work of each settled state; failed and cancelled end, the others run until cancelled.
        JobWork work = parameters.State switch
        {
            "running-no-total" => static async job =>
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), job.Cancellation).ConfigureAwait(false);
                    job.Progress.AddCount(1);
                }
            },
            _ when _PercentOf(parameters.State) is int percent => async job =>
            {
                job.Progress.SetCount(percent, 100);
                await Task.Delay(Timeout.InfiniteTimeSpan, job.Cancellation).ConfigureAwait(false);
            },
            _ when parameters.State.StartsWith("failed:", StringComparison.Ordinal) => _FailWith(parameters.State["failed:"
                .Length..]),
            _ => static job => new ValueTask(Task.Delay(Timeout.InfiniteTimeSpan, job.Cancellation)),
        };
        if (!jobs.TryStart(request, work, out JobHandle? handle, out JobFailure? failure))
        {
            return CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed, failure.Value.Message));
        }

        // Failed and cancelled answer after the end, so the end times follow the order of the calls.
        if (parameters.State == "cancelled" && !jobs.TryCancel(handle.Id, JobEndReason.Cancelled, out JobFailure? cancelFailure))
        {
            return CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed, cancelFailure.Value
                .Message));
        }

        if (parameters.State == "cancelled" || parameters.State.StartsWith("failed:", StringComparison.Ordinal))
        {
            await handle.Completion.WaitAsync(_SettleBound, context.Cancellation).ConfigureAwait(false);
        }

        return CommandResult.Ok(new TestJobStarted(handle.Id.Value));
    }

    /// <summary>The work of a job that fails at once with an <see cref="IOException"/> carrying
    /// <paramref name="reason"/>.</summary>
    /// <param name="reason">The message of the exception; the job's failure reason reads
    /// <c>IOException: {reason}</c>.</param>
    /// <returns>The work.</returns>
    private static JobWork _FailWith(string reason) => async job =>
    {
        await Task.Yield();
        throw new IOException(reason);
    };

    /// <summary>Starts a job that stays pending until <paramref name="gate"/> opens: a dedicated thread starts it and
    /// is held inside the
    /// job manager's Changed raise of the add, before the manager publishes Running.</summary>
    /// <param name="jobs">The job manager.</param>
    /// <param name="request">The job.</param>
    /// <param name="gate">The gate of <c>test.gate.open</c> that releases the start.</param>
    /// <param name="cancellationToken">Cancels the wait for the hold.</param>
    /// <returns>The id of the held job; Failed when the manager refused it.</returns>
    /// <remarks>The job manager has no queue: a job is pending only between its add and its Running switch, and a
    /// Changed handler of
    /// the add runs in between on the starting thread. Holding that thread keeps the job pending; the thread is the
    /// test aid's own,
    /// so no caller of the application waits on it. Once released the job runs until cancelled. A stop of the
    /// application cancels
    /// the pending job at once; the held thread then leaves at the gate or at <see cref="_HoldBound"/>.</remarks>
    private static async ValueTask<CommandResult<TestJobStarted>> _HoldPendingAsync(JobManager jobs, JobRequest request,
        string gate,
        CancellationToken cancellationToken)
    {
        PendingHold hold = new(request.UiName, gate, new TaskCompletionSource<long>(TaskCreationOptions
            .RunContinuationsAsynchronously));
        Thread starter = new(() =>
        {
            _Hold = hold;
            try
            {
                if (!jobs.TryStart(request, static job => new ValueTask(Task.Delay(Timeout.InfiniteTimeSpan, job
                    .Cancellation)), out _,
                    out JobFailure? failure))
                {
                    _ = hold.Held.TrySetException(new InvalidOperationException(failure.Value.Message));
                }
            }
            finally
            {
                _Hold = null;
            }
        }) { IsBackground = true, Name = "test.job.make pending" };
        starter.Start();
        try
        {
            long id = await hold.Held.Task.WaitAsync(_SettleBound, cancellationToken).ConfigureAwait(false);
            return CommandResult.Ok(new TestJobStarted(id));
        }
        catch (InvalidOperationException refused)
        {
            return CommandResult.Fail<TestJobStarted>(new CommandError(CommandErrorCode.Failed, refused.Message));
        }
    }

    /// <summary>Holds the starter thread of a pending job inside the add's Changed raise until its gate opens; every
    /// other raise
    /// passes at once.</summary>
    /// <param name="sender">The job manager.</param>
    /// <param name="e">Empty.</param>
    private void _OnJobsChanged(object? sender, EventArgs e)
    {
        if (_Hold is not { } hold || _Jobs is not { } jobs)
        {
            return;
        }

        foreach (JobSnapshot job in jobs.Read())
        {
            if (job.State != JobState.Pending || !string.Equals(job.Request.UiName, hold.Name, StringComparison
                .Ordinal))
            {
                continue;
            }

            // The raises of this thread after the release pass; the command answers with the id, then the thread waits
            // for the gate.
            // A blocking hand-off by design: the job must stay pending while the thread waits. The event is not
            // disposed, because the
            // gate's continuation may set it after a wait that ended at the bound.
            _Hold = null;
            _ = hold.Held.TrySetResult(job.Id.Value);
            ManualResetEventSlim open = new(false);
            _ = _Gate(hold.Gate).Task.ContinueWith(static (_, state) => ((ManualResetEventSlim)state!).Set(), open,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _ = open.Wait(_HoldBound);
            return;
        }
    }

    /// <summary>The pending job a starter thread holds.</summary>
    /// <param name="Name">The job name the handler looks for.</param>
    /// <param name="Gate">The gate that releases it.</param>
    /// <param name="Held">Completes with the job id once the thread holds.</param>
    private sealed record PendingHold(string Name, string Gate, TaskCompletionSource<long> Held);
}

/// <summary>Parameters of <c>test.job.make</c>.</summary>
/// <param name="Name">The job name, 1 to 200 characters.</param>
/// <param name="State">The settled state: <c>pending</c>, <c>running-no-total</c>, <c>percent:{0-100}</c>,
/// <c>failed:{reason}</c>, or
/// <c>cancelled</c>.</param>
/// <param name="Gate">For <c>pending</c>, the gate of <c>test.gate.open</c> that releases the start; ignored
/// otherwise.</param>
public sealed record TestJobMakeParameters(string Name, string State, string? Gate = null);

/// <summary>Parameters of <c>test.job.flood</c>.</summary>
/// <param name="Name">The job name.</param>
/// <param name="Characters">The length of the reported status, 1 to 10,000,000 characters.</param>
/// <param name="Seconds">How long the job reports, 1 to 60 seconds; with <paramref name="Count"/> the most it may
/// take.</param>
/// <param name="Count">How many reports the job makes, 1 to 1,000,000,000, or null to report for
/// <paramref name="Seconds"/>.</param>
public sealed record TestJobFloodParameters(string Name, int Characters, int Seconds, long? Count = null);

/// <summary>Where the crash of a plugin thread happens; a test also calls it through reflection.</summary>
public static class CrashSite
{
    /// <summary>Throws the crash exception.</summary>
    /// <exception cref="InvalidOperationException">Always.</exception>
    public static void ThrowNow() => throw new InvalidOperationException("Crash on a thread the plugin created");
}

/// <summary>Parameters of the gate commands.</summary>
/// <param name="Gate">The gate name.</param>
public sealed record TestGateParameters(string Gate);

/// <summary>Parameters of <c>test.console.write</c>.</summary>
/// <param name="Text">The text.</param>
/// <param name="Raw">Write with a bare line break and flush instead of WriteLine.</param>
public sealed record TestConsoleParameters(string Text, bool Raw = false);
