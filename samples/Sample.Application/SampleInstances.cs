// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application;

/// <summary>The sample's counter instances: target kind and scope kind <c>counter</c> with instances <c>counter:1</c>
/// (<c>Front door</c>, palette color 4) and <c>counter:2</c> (<c>Workshop</c>, palette color 7), each with its own
/// <c>sample.counter.step</c> and <c>sample.counter.resetValue</c> settings (the kind's reset is
/// <c>sample.counter.restart</c>);
/// <c>sample.instance.end</c> ends one. Counter 1's settings live in the base; counter 2's live in
/// an in-memory settings manager of the sample (step 5 at start), handed to the base with
/// <c>AddInstanceManager</c>.</summary>
/// <remarks>Sync: the names and colors with the UI and agent tests of the instance faces (InstanceIdentityTests,
/// InstanceNameRuleTests); counter 2's manager, its step 5, and its change notice with InstanceSettingsOwnerTests.
/// Thread safety: the composition and the hand-over handle are published with <see cref="Volatile"/> or
/// <see cref="Interlocked"/>;
/// the target registry and the settings manager are thread-safe.
/// Lifetime: registered as a hosted service (start and stop do nothing), so the host's container disposes it at the end
/// of the run:
/// the hand-over ends and the sample disposes the manager it owns.</remarks>
internal sealed class SampleInstances : IHostedService, IDisposable
{
    #region State

    /// <summary>The kind of the instances.</summary>
    internal const string Kind = "counter";

    /// <summary>The key of a counter's step.</summary>
    internal const string StepKey = "sample.counter.step";

    /// <summary>The key of the value a restart sets a counter to (<see cref="SampleCounter.RestartAsync"/>); it waits
    /// for that restart.</summary>
    internal const string ResetValueKey = "sample.counter.resetValue";

    /// <summary>The instance text of the counter whose settings live in the sample's own manager.</summary>
    private const string _OwnInstance = "2";

    /// <summary>The two counters the sample starts with: instance text and face.</summary>
    private static readonly (string Instance, InstanceFace Face)[] _Counters =
    [
        ("1", new InstanceFace("Front door", 4)),
        ("2", new InstanceFace("Workshop", 7)),
    ];

    /// <summary>Counter 2's settings: in memory, so nothing reaches a folder of the user; the sample keeps it for the
    /// whole run (the
    /// base never disposes it, and an in-memory manager holds no file).</summary>
    private readonly SettingsManager _OwnSettings = new();

    /// <summary>The composition, after compose.</summary>
    private CoreComposition? _Composition;

    /// <summary>The hand-over of counter 2's manager, or null after counter 2 ended.</summary>
    private IDisposable? _HandOver;

    #endregion

    #region Instances

    /// <summary>Adds the two instances with their faces once the core is composed; counter 2's own manager is handed
    /// over first,
    /// so its scope starts with it. A refused add is one Error message.</summary>
    /// <param name="composition">The composition.</param>
    internal void Attach(CoreComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        Volatile.Write(ref _Composition, composition);
        _PrepareOwnSettings(composition);
        foreach ((string instance, InstanceFace face) in _Counters)
        {
            if (!composition.Targets.TryAdd(new TargetInstanceId(Kind, instance), face, out string? problem))
            {
                composition.Messages.Emit(MessageType.Error, SampleOwner.Name, problem);
            }
        }
    }

    /// <summary>Declares the counter scope in counter 2's own manager with step 5, follows its applies with one Info
    /// each, and hands
    /// it to the base.</summary>
    /// <param name="composition">The composition.</param>
    private void _PrepareOwnSettings(CoreComposition composition)
    {
        RegisterCounterScope(new SettingsRegistrar(_OwnSettings));
        Setting step = _OwnSettings.GetSetting(StepKey)!; // Non-null: registered on the line above.
        _ = step.TrySetPendingValue(SettingValue.I64(5), out _);
        _ = _OwnSettings.ApplyChanges();

        // The sample's change notice: one Info per apply of its own manager, with the value it now holds.
        _OwnSettings.SettingsApplied += (_, _) =>
        {
            if (_OwnStep() is { } applied)
            {
                composition.Messages.Emit(MessageType.Info, SampleOwner.Name,
                    Invariant($"Counter {_OwnInstance}: {StepKey} is {applied.Step}."), new TargetInstanceId(Kind, _OwnInstance)
                        .ToString());
            }
        };
        Volatile.Write(ref _HandOver, composition.Settings.AddInstanceManager(new SettingScopeId(Kind, _OwnInstance),
            _OwnSettings));
    }

    /// <summary>Ends one instance; counter 2 also ends its hand-over (its manager stays with the sample).</summary>
    /// <param name="parameters">The instance.</param>
    /// <param name="context">The call.</param>
    /// <returns>Done, or NotFound for an unknown instance.</returns>
    internal ValueTask<CommandResult<Done>> EndAsync(SampleInstanceParameters parameters, CommandContext context)
    {
        CoreComposition? composition = Volatile.Read(ref _Composition);
        TargetInstanceId id = new(Kind, parameters.Instance);
        if (composition is null || !composition.Targets.Remove(id))
        {
            return ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.NotFound, Invariant(
                $"There is no instance {id}."),
                "instance")));
        }

        if (parameters.Instance == _OwnInstance)
        {
            Interlocked.Exchange(ref _HandOver, null)?.Dispose();
        }

        return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
    }

    /// <summary>Reads the step of a counter straight from the sample's own manager.</summary>
    /// <param name="parameters">The instance.</param>
    /// <param name="context">The call.</param>
    /// <returns>The step and its pending value, or NotFound for a counter whose settings live in the base.</returns>
    internal ValueTask<CommandResult<SampleInstanceStep>> StepAsync(SampleInstanceParameters parameters,
        CommandContext context) =>
        ValueTask.FromResult(parameters.Instance == _OwnInstance && _OwnStep() is { } step
            ? CommandResult.Ok(step)
            : CommandResult.Fail<SampleInstanceStep>(new CommandError(CommandErrorCode.NotFound,
                "This counter keeps its settings in the base, not in a manager of the sample.",
                "instance")));

    /// <summary>The step and its pending value in counter 2's own manager.</summary>
    /// <returns>The values, or null before the scope was declared in it.</returns>
    private SampleInstanceStep? _OwnStep()
    {
        Setting? setting = _OwnSettings.GetSetting(StepKey);
        if (setting is null || !setting.Value.TryGetAsI64(out long value))
        {
            return null;
        }

        long? pending = setting.IsDirty && setting.PendingValue.TryGetAsI64(out long next)
            ? next
            : null;
        return new SampleInstanceStep(value, pending);
    }

    #endregion

    #region Lifetime

    /// <summary>Does nothing: the instances start when the core is composed (<see cref="Attach"/>).</summary>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Does nothing: the end of the run disposes the instances.</summary>
    /// <param name="cancellationToken">Not used.</param>
    /// <returns>A completed task.</returns>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Ends the hand-over and disposes counter 2's manager, which the sample owns.</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _HandOver, null)?.Dispose();
        _OwnSettings.Dispose();
    }

    #endregion

    #region Declaration

    /// <summary>Declares <c>sample.counter.step</c> (at once) and <c>sample.counter.resetValue</c> (after the counter's
    /// restart, the
    /// reset its kind declares) in the counter scope kind (the base's managers and counter 2's own).</summary>
    /// <param name="registrar">The registrar of the scope kind.</param>
    internal static void RegisterCounterScope(SettingsRegistrar registrar)
    {
        registrar.RegisterGroup("counter", "Counter", "The settings of one counter instance.");
        _ = registrar.RegisterSetting(Setting.I64(StepKey, "Step", "counter", 1, 1, 1_000, "How much one add counts.",
            placeholder: "e.g. 1"));
        _ = registrar.RegisterSetting(Setting.I64(ResetValueKey, "Reset value", "counter", 0, 0, 1_000_000,
            "The value a restart sets this counter to; a change takes effect at the counter's next restart.",
            SettingActivation.SessionReset, placeholder: "e.g. 0"));
    }

    #endregion
}
