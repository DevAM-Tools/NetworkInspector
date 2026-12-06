// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Popups;

/// <summary>The sample's popups, its view state, and the handlers of its popup-related commands.</summary>
/// <remarks>Thread-safe: the view state is one UI state part changed by compare-free sets on the app queue (every
/// changing command of
/// the sample runs there one at a time); the job counter is the job's own.</remarks>
public sealed class SamplePopups
{
    /// <summary>The longest title.</summary>
    private const int _MaxTitle = 100;

    /// <summary>The UI state store.</summary>
    private readonly UiStateStore _Store;

    /// <summary>The composition, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Creates the popups and the view state part of one application builder.</summary>
    /// <param name="builder">The builder.</param>
    internal SamplePopups(BaseApplicationBuilder builder)
    {
        _Store = builder.Core.UiState;
        View = builder.Core.UiState.AddPart("sample.view", new SampleViewState("Alpha", []), SampleOwner.Name);
    }

    /// <summary><c>sample.rename</c>: asks for a new title; its answer runs <c>sample.counter.rename</c>.</summary>
    public static PopupType<RenameParameters, RenameResult> Rename { get; } = new("sample.rename", LocalText.Of<SampleTexts>(
        static t => t.Rename),
        SampleOwner.Name, ["Rename"], SamplePopupCommands.CounterRename);

    /// <summary><c>sample.counter.new</c>: the form of a new named counter; its answer runs
    /// <c>sample.counter.create</c>.</summary>
    public static OptionFormType<NewCounterResult> NewCounter { get; } = new("sample.counter.new", LocalText.Of<SampleTexts>(static t => t
        .NewCounter),
        SampleOwner.Name, SampleSettings.DeclareNewCounter, SamplePopupCommands.CounterCreate);

    /// <summary>The view state part.</summary>
    public UiStatePart<SampleViewState> View { get; }

    /// <summary>Binds the composition (the file rule and the jobs).</summary>
    /// <param name="composition">The composition.</param>
    internal void Attach(CoreComposition composition) => Volatile.Write(ref _Composition, composition);

    /// <summary>Sets the title.</summary>
    /// <param name="parameters">The title.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> RenameAsync(RenameResult parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        string title = parameters.Name.Length > _MaxTitle
            ? parameters.Name[.._MaxTitle]
            : parameters.Name;
        _Store.Set(View, View.Value with { Title = title });
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Adds a named counter.</summary>
    /// <param name="parameters">Name and start value.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done.</returns>
    internal ValueTask<CommandResult<Done>> CreateAsync(NewCounterResult parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        SampleViewState state = View.Value;
        _Store.Set(View, state with { Counters = [.. state.Counters, new NamedCounter(parameters.Name, parameters
            .StartValue)] });
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Removes the first named counter of a name (names may repeat; the oldest goes first).</summary>
    /// <param name="parameters">The name.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or NotFound naming the parameter when no counter has the name.</returns>
    internal ValueTask<CommandResult<Done>> RemoveAsync(CounterRemoveParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        SampleViewState state = View.Value;
        int index = -1;
        for (int i = 0; i < state.Counters.Count; i++)
        {
            if (string.Equals(state.Counters[i].Name, parameters.Name, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"There is no counter named {parameters.Name}."), "name")));
        }

        _Store.Set(View, state with { Counters = [.. state.Counters.Take(index), .. state.Counters.Skip(index + 1)] });
        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Imports files: each must exist and pass the agent file rule with the caller's origin.</summary>
    /// <param name="parameters">The paths.</param>
    /// <param name="context">The call.</param>
    /// <returns>The count, or the first refusal.</returns>
    internal ValueTask<CommandResult<SampleImportResult>> ImportAsync(SampleImportParameters parameters,
        CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        AgentFileAccess files = Volatile.Read(ref _Composition)!
            .Files; // Non-null: commands run only after the composition.
        foreach (string path in parameters.Paths)
        {
            if (!files.TryCheckRead(path, context.Origin, "paths", out CommandError? refused))
            {
                return ValueTask.FromResult(CommandResult.Fail<SampleImportResult>(refused.Value));
            }

            if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
            {
                return ValueTask.FromResult(CommandResult.Fail<SampleImportResult>(new CommandError(CommandErrorCode
                    .InvalidParameters,
                    Invariant($"{path} is no existing file."), "paths")));
            }
        }

        return ValueTask.FromResult(CommandResult.Ok(new SampleImportResult(parameters.Paths.Count)));
    }

    /// <summary>Starts the job <c>Count to {to}</c> and emits the Info <c>Counting to {to} started.</c>; with a
    /// counter, both name
    /// the instance <c>counter:{n}</c>. A job with a target sets the status text <c>Counting {k} of {to}</c> after each
    /// step, in the
    /// language the windows showed at the start.</summary>
    /// <param name="parameters">Target, step, and counter.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id, or the refusal of the job manager.</returns>
    internal ValueTask<CommandResult<DemoStarted>> CountAsync(SampleCountParameters parameters, CommandContext context)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        CoreComposition composition = Volatile.Read(
            ref _Composition)!; // Non-null: commands run only after the composition.
        JobManager jobs = composition.Jobs;
        TimeSpan step = TimeSpan.FromMilliseconds(parameters.StepMilliseconds);
        int to = parameters.To;
        string? instance = parameters.Counter is { } counter
            ? new TargetInstanceId(SampleInstances.Kind, counter.ToString(CultureInfo.InvariantCulture)).ToString()
            : null;
        JobRequest request = new(Invariant($"Count to {to}"), Invariant($"Adds one per step until {to}."), "sample.count", SampleOwner.Name, "steps")
        {
            Instance = instance,
        };

        // The status text is data of the job, written once per step: it takes the language every window shows at the
        // start, as the
        // counter widget's status does, and keeps it for the job's life.
        SampleTexts texts = composition.Texts.Get<SampleTexts>(composition.Settings.View(SettingScopeId.Profile)
            .GetStringSetting("ui.language") ?? "en");
        if (!jobs.TryStart(request,
            async job =>
            {
                // To 0 counts without a total until stopped (the busy pulse); otherwise the progress has its total.
                for (int i = 0; to == 0 || i < to; i++)
                {
                    // Real time on purpose: the job shows progress a person and the popup test can watch.
                    await Task.Delay(step, job.Cancellation).ConfigureAwait(false);
                    if (to == 0)
                    {
                        job.Progress.AddCount(1);
                    }
                    else
                    {
                        job.Progress.SetCount(i + 1, to);
                        job.Progress.SetStatus(texts.CountingStatus(i + 1, to));
                    }
                }
            }, out JobHandle? handle, out JobFailure? failure))
        {
            return ValueTask.FromResult(CommandResult.Fail<DemoStarted>(new CommandError(CommandErrorCode.InvalidState,
                failure.Value.Message)));
        }

        composition.Messages.Emit(MessageType.Info, SampleOwner.Name, Invariant($"Counting to {to} started."), instance);
        return ValueTask.FromResult(CommandResult.Ok(new DemoStarted(handle.Id.Value)));
    }

    /// <summary>The length of the status of the job Very long status: 500 times the default <c>jobs.textLength</c> of
    /// 2,000, so the
    /// base shortens it at every place.</summary>
    internal const int LongStatusLength = 1_000_000;

    /// <summary>How long the job Very long status runs, in seconds (one step per second).</summary>
    internal const int LongStatusSeconds = 5;

    /// <summary>The sentence the very long status repeats.</summary>
    private const string _LongStatusSentence = "A very long status text that goes on and on. ";

    /// <summary>Starts the job <c>Very long status</c>: it sets a status of <see cref="LongStatusLength"/> characters
    /// at its start,
    /// counts one step per second for <see cref="LongStatusSeconds"/> seconds, and completes.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The job id, or the refusal of the job manager.</returns>
    /// <remarks>Cost: one string of 1,000,000 characters (2 MB) per start, set once; the job manager keeps only the
    /// part within
    /// <c>jobs.textLength</c> for every reader.</remarks>
    internal ValueTask<CommandResult<DemoStarted>> LongStatusAsync(NoParameters parameters, CommandContext context)
    {
        CoreComposition composition = Volatile.Read(
            ref _Composition)!; // Non-null: commands run only after the composition.
        JobRequest request = new("Very long status", "Reports a status of 1,000,000 characters for 5 s, then completes.", "sample.demo",
            SampleOwner.Name, "seconds");
        if (!composition.Jobs.TryStart(request,
            static async job =>
            {
                job.Progress.SetStatus(LongStatus(LongStatusLength));

                // Real time on purpose: a person watches the job run with its long status, then complete.
                for (int second = 0; second < LongStatusSeconds; second++)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), job.Cancellation).ConfigureAwait(false);
                    job.Progress.SetCount(second + 1, LongStatusSeconds);
                }
            }, out JobHandle? handle, out JobFailure? failure))
        {
            return ValueTask.FromResult(CommandResult.Fail<DemoStarted>(new CommandError(CommandErrorCode.InvalidState,
                failure.Value.Message)));
        }

        return ValueTask.FromResult(CommandResult.Ok(new DemoStarted(handle.Id.Value)));
    }

    /// <summary>A text of exactly <paramref name="length"/> characters that repeats one sentence (the last copy
    /// cut).</summary>
    /// <param name="length">The length, 0 or more.</param>
    /// <returns>The text; empty for 0.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is negative.</exception>
    internal static string LongStatus(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        return string.Create(length, 0, static (span, _) =>
        {
            // Fill whole sentences, then the part of one that still fits.
            ReadOnlySpan<char> sentence = _LongStatusSentence;
            while (span.Length >= sentence.Length)
            {
                sentence.CopyTo(span);
                span = span[sentence.Length..];
            }

            sentence[..span.Length].CopyTo(span);
        });
    }
}
