// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample counter: one value, added to by <c>sample.counter.add</c>.</summary>
/// <remarks>Thread safety: the value changes by compare-exchange; the logger is published once.</remarks>
public sealed class SampleCounter
{
    #region State

    /// <summary>The value.</summary>
    private long _Value;

    /// <summary>The logger, once the host exists.</summary>
    private ILogger<SampleCounter>? _Logger;

    /// <summary>Raised after the value changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The value now.</summary>
    /// <returns>The value.</returns>
    public long Read() => Interlocked.Read(ref _Value);

    /// <summary>What closing the application loses: the in-memory counter value; shown in the close question and in
    /// <c>app.exit</c>.</summary>
    /// <returns>One line of the group <c>Sample Application</c> while the value is above 0; none at 0 or below, so a
    /// counter that
    /// holds nothing adds no line to the close question.</returns>
    public IReadOnlyList<CloseImpactLine> CloseImpact()
    {
        // One read: the line names the value it was decided on.
        long value = Read();
        return value > 0
            ? [new CloseImpactLine("Sample Application", Invariant($"The counter value {value} is not kept"))]
            : [];
    }

    /// <summary>Sets the logger once the host exists.</summary>
    /// <param name="logger">The logger.</param>
    public void UseLogger(ILogger<SampleCounter> logger) => Volatile.Write(ref _Logger, logger);

    /// <summary>The target instances, once composed: <see cref="ResetAsync"/> refuses a counter that does not
    /// exist.</summary>
    private TargetRegistry? _Targets;

    /// <summary>The settings of the run, once composed: <see cref="RestartAsync"/> reads a counter's reset value from
    /// them.</summary>
    private SettingsService? _Settings;

    /// <summary>Keeps the target instances and the settings of the run (a <see cref="CoreBuilder.Composed"/>
    /// handler).</summary>
    /// <param name="composition">The composition.</param>
    internal void Attach(CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        Volatile.Write(ref _Settings, composition.Settings);
        Volatile.Write(ref _Targets, composition.Targets);
    }

    #endregion

    #region Action

    /// <summary>Why <c>Reset to 0</c> is disabled, in the window language (<see cref="SampleTexts.AlreadyZero"/>); one
    /// instance, so two
    /// disabled states compare equal.</summary>
    private static readonly LocalText _AlreadyZero = LocalText.Of<SampleTexts>(static t => t.AlreadyZero);

    /// <summary>The action <c>Reset to 0</c> of every counter: <c>sample.counter.reset</c> with the counter of the
    /// subject, disabled at
    /// 0 with the reason <c>Already 0</c>.</summary>
    /// <returns>The definition, for <see cref="ActionRegistry.AddAction"/>.</returns>
    internal ActionDefinition ResetAction() => new(SampleCommands.CounterReset.Name, LocalText.Of<SampleTexts>(
        static t => t.ResetToZero), Icons.Rotate,
        LocalText.Of<SampleTexts>(static t => t.ResetThisCounterTip), SampleInstances.Kind, SampleCommands.CounterReset
            .Name, ResetParameters, _ResetState);

    /// <summary>The parameters of <c>sample.counter.reset</c> for a counter subject.</summary>
    /// <param name="subject">The counter, for example <c>counter:1</c>.</param>
    /// <returns>The JSON text, for example <c>{"counter":"1"}</c>.</returns>
    /// <remarks>Security: written by the JSON serializer, so a value with a quote stays one string; the command still
    /// checks it.</remarks>
    internal static string ResetParameters(Subject subject) => JsonSerializer.Serialize(new CounterResetParameters(
        subject.Value), BaseJson.Options);

    /// <summary>Whether <c>Reset to 0</c> can run: not while the counter is 0.</summary>
    /// <param name="subject">The counter; every counter shows the one value.</param>
    /// <returns>The state.</returns>
    private ActionState _ResetState(Subject subject) => Read() == 0
        ? new ActionState(false, _AlreadyZero)
        : new ActionState();

    #endregion

    #region Commands

    /// <summary>Adds an amount; the sum may not pass the largest 64-bit value.</summary>
    /// <param name="parameters">The amount.</param>
    /// <param name="context">The call.</param>
    /// <returns>The new value, or InvalidState on overflow.</returns>
    public ValueTask<CommandResult<CounterValue>> AddAsync(CounterAddParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return ValueTask.FromResult(Add(parameters.Amount));
    }

    /// <summary>Adds an amount without a command: the command's body, and the one add of <c>Count on start</c> when the
    /// run starts.</summary>
    /// <param name="amount">The amount; negative subtracts.</param>
    /// <returns>The new value, or InvalidState when the sum would pass the largest 64-bit value.</returns>
    internal CommandResult<CounterValue> Add(int amount)
    {
        long value;
        while (true)
        {
            long current = Interlocked.Read(ref _Value);
            try
            {
                value = checked(current + amount);
            }
            catch (OverflowException)
            {
                return CommandResult.Fail<CounterValue>(new CommandError(CommandErrorCode.InvalidState,
                    "The counter would pass 9223372036854775807."));
            }

            if (Interlocked.CompareExchange(ref _Value, value, current) == current)
            {
                break;
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        if (Volatile.Read(ref _Logger) is { } logger)
        {
            SampleLog.CounterChanged(logger, value);
        }

        return CommandResult.Ok(new CounterValue(value));
    }

    /// <summary>Sets the counter to 0.</summary>
    /// <param name="parameters">The counter instance it is run for, or none.</param>
    /// <param name="context">The call.</param>
    /// <returns>The new value; NotFound naming <c>counter</c> for a counter instance that does not exist (nothing
    /// changes).</returns>
    public ValueTask<CommandResult<CounterValue>> ResetAsync(CounterResetParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        // A named counter must exist: a reset for counter 99 (an agent's typo, a forged subject) changes nothing.
        if (parameters.Counter is { } instance
            && (Volatile.Read(ref _Targets) is not { } targets || !targets.Exists(new TargetInstanceId(SampleInstances
                .Kind, instance))))
        {
            return ValueTask.FromResult(CommandResult.Fail<CounterValue>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"There is no counter {instance}."), "counter")));
        }

        Interlocked.Exchange(ref _Value, 0);
        Changed?.Invoke(this, EventArgs.Empty);
        return ValueTask.FromResult(CommandResult.Ok(new CounterValue(0)));
    }

    /// <summary><c>sample.counter.restart</c>: the reset the target kind <c>counter</c> declares. It sets the sample
    /// counter to the
    /// <c>sample.counter.resetValue</c> of the counter it runs on; after it answers ok, the base puts that counter's
    /// values that wait
    /// for a reset into effect, so a changed reset value is used from this restart on.</summary>
    /// <remarks>
    /// Defined here, not in Sample.Application.Contract with the other sample commands: no plugin runs it. Sync: the
    /// <c>resetCommand</c> of the counter kind in <see cref="SampleApplication.Configure"/>.</remarks>
    internal static CommandDefinition<NoParameters, CounterValue> Restart { get; } = new("sample.counter.restart",
        "Sets the sample counter to the reset value of counter:<instance>; a changed reset value takes effect here.", CommandKind.Change,
        targetKind: SampleInstances.Kind, examples: [new CommandExample("Restart counter 1 (target counter:1)", "{}")]);

    /// <summary>Sets the counter to the <c>sample.counter.resetValue</c> of the counter instance the command runs
    /// on.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call; its target is the counter instance (the pipeline checked that it
    /// exists).</param>
    /// <returns>The new value; NotFound naming <c>target</c> when the counter's settings scope is gone (the instance
    /// ended meanwhile),
    /// InvalidState before the composition exists.</returns>
    /// <remarks>The value read is the applied one: the settings library applies at once, and the base only marks it as
    /// waiting until
    /// this command answers ok. The reset knows nothing else of settings.</remarks>
    public ValueTask<CommandResult<CounterValue>> RestartAsync(NoParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Volatile.Read(ref _Settings) is not { } settings || context.Target is not { } target)
        {
            return ValueTask.FromResult(CommandResult.Fail<CounterValue>(new CommandError(CommandErrorCode.InvalidState,
                "sample.counter.restart runs on a counter instance of a running sample.")));
        }

        // The scope may end between the pipeline's target check and this read: View then refuses it, and the counter
        // stays.
        long? resetValue;
        try
        {
            resetValue = settings.View(SettingScopeId.Of(target)).GetI64Setting(SampleInstances.ResetValueKey);
        }
        catch (ArgumentException)
        {
            return ValueTask.FromResult(CommandResult.Fail<CounterValue>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"Target {target} does not exist."), "target")));
        }

        // Invariant: every counter scope declares the reset value (RegisterCounterScope runs on each of them).
        long value = resetValue ?? 0;
        Interlocked.Exchange(ref _Value, value);
        Changed?.Invoke(this, EventArgs.Empty);
        if (Volatile.Read(ref _Logger) is { } logger)
        {
            SampleLog.CounterChanged(logger, value);
        }

        return ValueTask.FromResult(CommandResult.Ok(new CounterValue(value)));
    }

    /// <summary>Adds 1 <c>perSecond</c> times per second for <c>seconds</c>: every 10 ms a share of the changes, spread
    /// evenly. The
    /// handler holds the application queue meanwhile, which is its purpose (the refresh-cost test changes the counter
    /// only).</summary>
    /// <param name="parameters">Rate and duration (validated by the definition).</param>
    /// <param name="context">The call; its cancellation ends the burst early.</param>
    /// <returns>The value after the burst.</returns>
    public async ValueTask<CommandResult<CounterValue>> BurstAsync(CounterBurstParameters parameters,
        CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        // Paced by the clock, not by the tick count: a 10 ms timer ticks only every 15.6 ms on Windows, so counting
        // ticks would
        // stretch the burst. Each tick adds what is due by the elapsed time; the burst ends after exactly `seconds`.
        TimeSpan length = TimeSpan.FromSeconds(parameters.Seconds);
        long total = (long)parameters.PerSecond * parameters.Seconds;
        long added = 0;
        Stopwatch watch = Stopwatch.StartNew();
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(10));
        try
        {
            while (added < total && await timer.WaitForNextTickAsync(context.Cancellation).ConfigureAwait(false))
            {
                TimeSpan elapsed = watch.Elapsed;
                long due = elapsed >= length
                    ? total
                    : Math.Min(total, (long)(parameters.PerSecond * elapsed.TotalSeconds));
                for (; added < due; added++)
                {
                    _ = Interlocked.Increment(ref _Value);
                    Changed?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (OperationCanceledException) when (context.Cancellation.IsCancellationRequested)
        {
            // Cancelled: the value so far is the answer.
        }

        return CommandResult.Ok(new CounterValue(Read()));
    }

    #endregion

    #region Failure demo

    /// <summary>Fails on purpose: the exception text must never reach an agent.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>Never.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    public static ValueTask<CommandResult<Done>> FailAsync(NoParameters parameters, CommandContext context) =>
        throw new InvalidOperationException(@"C:\secret\counter.dat is locked");

    #endregion
}

/// <summary>Hands the host's logger to the counter when the host starts.</summary>
/// <param name="counter">The counter.</param>
/// <param name="logger">The logger.</param>
internal sealed class SampleCounterLogging(SampleCounter counter, ILogger<SampleCounter> logger) : IHostedService
{
    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        counter.UseLogger(logger);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The sample's log messages.</summary>
internal static partial class SampleLog
{
    /// <summary>The counter changed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="value">The value.</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Counter changed to {Value}")]
    public static partial void CounterChanged(ILogger logger, long value);
}
