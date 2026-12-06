// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Widgets;

/// <summary>Parameters of <c>sample.widget.count</c>.</summary>
/// <param name="Widget">The counter widget whose status line follows the job.</param>
/// <param name="To">The steps, 1 to 1,000.</param>
/// <param name="StepMilliseconds">Time per step, 1 to 10,000 ms.</param>
public sealed record SampleWidgetCountParameters(long Widget, int To, int StepMilliseconds);

/// <summary>The sample's counting service of a counter widget: <c>sample.widget.count</c> starts a job that counts
/// steps and sets the
/// widget's status line by its id, <c>busy</c> with <c>counting</c> and <c>3 of 10</c>, for every window; when the job
/// ends (done,
/// cancelled, or failed) the line returns to <c>idle</c> and the widget's value as counts.</summary>
/// <remarks>Shows how an application sets a widget's status line from a service: it keeps
/// <see cref="WidgetBuilder.Statuses"/> and
/// the composition from <see cref="CoreBuilder.Composed"/>. Thread safety: the composition is published once with a
/// volatile write
/// before any command runs; the statuses are thread-safe.</remarks>
internal sealed class SampleWidgetCounting
{
    /// <summary><c>sample.widget.count</c>.</summary>
    internal static CommandDefinition<SampleWidgetCountParameters, DemoStarted> Count { get; } = new("sample.widget.count",
        "Starts a job that counts steps and shows them in the status line of a counter widget (busy, counting, n of to).", CommandKind.Change,
        validate: static parameters => parameters switch
        {
            { Widget: < 1 } => new CommandError(CommandErrorCode.InvalidParameters, "widget must be 1 or more.", "widget"),
            { To: < 1 or > 1_000 } => new CommandError(CommandErrorCode.InvalidParameters, "to must be 1 to 1000.", "to"),
            { StepMilliseconds: < 1 or > 10_000 } => new CommandError(CommandErrorCode.InvalidParameters, "stepMilliseconds must be 1 to 10000.",
                "stepMilliseconds"),
            _ => null,
        });

    /// <summary>The status lines by widget id.</summary>
    private readonly WidgetStatuses _Statuses;

    /// <summary>The composition of the run, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Creates the service over the application's widget statuses.</summary>
    /// <param name="statuses">The statuses.</param>
    internal SampleWidgetCounting(WidgetStatuses statuses) => _Statuses = statuses;

    /// <summary>Declares the command and keeps the composition.</summary>
    /// <param name="builder">The application builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal static void Configure(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        SampleWidgetCounting counting = new(builder.Widgets.Statuses);
        builder.Core.Composed += composition => Volatile.Write(ref counting._Composition, composition);
        builder.Core.Commands.Add(Count, counting._CountAsync, SampleOwner.Name);
    }

    /// <summary>Starts the counting job; refused when the widget cannot show a status line.</summary>
    /// <param name="parameters">Widget, steps, step time.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id, or the refusal.</returns>
    private ValueTask<CommandResult<DemoStarted>> _CountAsync(SampleWidgetCountParameters parameters,
        CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        CoreComposition composition = Volatile.Read(
            ref _Composition)!; // Non-null: commands run only after the composition.
        WidgetId widget = new(parameters.Widget);
        SampleTexts texts = _Texts(composition);
        if (!_Statuses.TrySet(widget, _Step(texts, 0, parameters.To), out string? problem))
        {
            return ValueTask.FromResult(CommandResult.Fail<DemoStarted>(new CommandError(CommandErrorCode.InvalidState,
                problem, "widget")));
        }

        TimeSpan step = TimeSpan.FromMilliseconds(parameters.StepMilliseconds);
        int to = parameters.To;
        if (!composition.Jobs.TryStart(new JobRequest(Invariant($"Count widget {widget.Value}"), Invariant($"Counts {to} steps in the widget's status line."),
            "sample.widget.count", SampleOwner.Name, "steps"), async job =>
            {
                try
                {
                    for (int i = 1; i <= to; i++)
                    {
                        // Real time on purpose: a person and the UI test watch the line move.
                        await Task.Delay(step, job.Cancellation).ConfigureAwait(false);
                        job.Progress.SetCount(i, to);
                        _ = _Statuses.TrySet(widget, _Step(_Texts(composition), i, to), out _);
                    }
                }
                finally
                {
                    // Done, cancelled, or failed: the line shows the widget's value again (refused quietly when it was
                    // closed).
                    _ = _Statuses.TrySet(widget, _Idle(composition, widget), out _);
                }
            }, out JobHandle? handle, out JobFailure? failure))
        {
            return ValueTask.FromResult(CommandResult.Fail<DemoStarted>(new CommandError(CommandErrorCode.InvalidState,
                failure.Value.Message)));
        }

        return ValueTask.FromResult(CommandResult.Ok(new DemoStarted(handle.Id.Value)));
    }

    /// <summary>The status of a step: busy, <c>counting</c>, and <c>{step} of {to}</c> with its tooltip.</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="step">The steps done.</param>
    /// <param name="to">The steps in all.</param>
    /// <returns>The status.</returns>
    private static WidgetStatus _Step(SampleTexts texts, int step, int to) =>
        new(StatusState.Busy, [new WidgetStatusPart(texts.Counting), new WidgetStatusPart(texts.StepsOf(step, to), texts
            .StepsTip)]);

    /// <summary>The idle status of a counter widget: its value from the dashboard layout as counts (0 when the state
    /// cannot be read).</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="widget">The widget.</param>
    /// <returns>The status.</returns>
    private static WidgetStatus _Idle(CoreComposition composition, WidgetId widget)
    {
        long value = 0;
        foreach (DashboardColumn column in composition.Dashboard.Value.Columns)
        {
            if (column.Widget == widget && column.StateJson is { Length: > 0 } json)
            {
                // The state is the counter's own record, written by the dashboard; a foreign shape counts as 0.
                try
                {
                    value = JsonSerializer.Deserialize<CounterWidgetState>(json, BaseJson.Options)?.Value ?? 0;
                }
                catch (JsonException)
                {
                    value = 0;
                }
            }
        }

        return new WidgetStatus(StatusState.Idle, [new WidgetStatusPart(_Texts(composition).WidgetCounts(value))]);
    }

    /// <summary>The sample texts in the language every window shows.</summary>
    /// <param name="composition">The composition.</param>
    /// <returns>The texts.</returns>
    private static SampleTexts _Texts(CoreComposition composition) =>
        composition.Texts.Get<SampleTexts>(composition.Settings.View(SettingScopeId.Profile).GetStringSetting("ui.language")
            ?? "en");
}
