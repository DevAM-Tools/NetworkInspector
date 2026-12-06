// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Shell;

/// <summary>The answer of <c>sample.countOnStart.toggle</c>.</summary>
/// <param name="On">Whether <c>sample.countOnStart</c> is on afterwards.</param>
public sealed record CountOnStartResult(bool On);

/// <summary>The sample's app menu entries in the branch Sample: <c>Sample counter</c>, <c>New counter</c>, and
/// <c>Reset counter 1</c>
/// (disabled at 0 with the reason <c>Already 0</c>) in the first group, and <c>Count on start</c> (an icon, a tooltip,
/// and a check
/// mark bound to the setting <c>sample.countOnStart</c>) in a second group. Declare them with
/// <see cref="Declare"/>.</summary>
/// <remarks>Shows how an application gives its entries parts that are read each time the menu opens: the check mark
/// reads the applied
/// setting, the enabled state reads the counter, so neither needs a refresh call. The reason needs the composition for
/// the texts in
/// the profile language, so it keeps the composition from <see cref="CoreBuilder.Composed"/>; before that no window
/// exists. Thread
/// safety: the checks run on each window's dispatcher, in several windows at once; they read only thread-safe parts and
/// the
/// composition published once with a volatile write.
/// Sync: the UI tests (AppMenuEntriesTests: the node keys, the icon, the tooltip),
/// docs/guides/base-app.md § Extension points (the branch Sample).</remarks>
internal sealed class SampleMenu
{
    #region Configuration and state

    /// <summary>
    /// The key of the setting behind <c>Count on start</c>. Sync: <see cref="SampleSettings.Register"/> declares it.
    /// </summary>
    internal const string CountOnStartKey = "sample.countOnStart";

    /// <summary>The counter the entries read and change.</summary>
    private readonly SampleCounter _Counter;

    /// <summary>The composition of the run, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Creates the entries' state over the sample counter.</summary>
    /// <param name="counter">The counter.</param>
    /// <exception cref="ArgumentNullException"><paramref name="counter"/> is null.</exception>
    internal SampleMenu(SampleCounter counter)
    {
        ArgumentNullException.ThrowIfNull(counter);
        _Counter = counter;
    }

    /// <summary><c>sample.countOnStart.toggle</c>: switches <c>sample.countOnStart</c> and applies it; the entry
    /// <c>Count on start</c>
    /// runs it.</summary>
    internal static CommandDefinition<NoParameters, CountOnStartResult> CountOnStartToggle { get; } = new("sample.countOnStart.toggle",
        "Switches sample.countOnStart (add one to the counter each time the sample starts) and applies the application settings.",
        CommandKind.Change);

    #endregion

    #region Declaration

    /// <summary>Declares the toggle command, the composition hook, and the entries after <c>Sample counter</c> and
    /// <c>New counter</c>.</summary>
    /// <param name="builder">The application builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal void Declare(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Core.Composed += _Attach;
        builder.Core.Commands.Add(CountOnStartToggle, _ToggleAsync, SampleOwner.Name);

        // The first group: what the counter does now. The entry names the action Reset to 0 for counter 1: its label,
        // icon, tooltip,
        // and state (off at 0, saying why) come from the action, like the Reset tool of the widget of counter 1.
        builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/Reset counter 1", LocalText.Of<SampleTexts>(static t => t.ResetCounterEntry(1)),
            SampleCommands.CounterReset.Name, null, SampleOwner.Name)
        {
            Action = SampleCommands.CounterReset.Name,
            Subject = new Subject(SampleInstances.Kind, "1"),
        });

        // The second group: an option, with an icon, a tooltip, and a check mark that follows the setting.
        builder.Shell.AddMenuEntry(new AppMenuEntry("Sample/Count on start", LocalText.Of<SampleTexts>(static t => t.CountOnStart),
            CountOnStartToggle.Name, null, SampleOwner.Name)
        {
            Icon = Icons.Add,
            Tooltip = LocalText.Of<SampleTexts>(static t => t.CountOnStartTip),
            Checked = _CountOnStart,
            Group = 1,
        });
    }

    /// <summary>Keeps the composition and, while <c>sample.countOnStart</c> is on, adds one to the counter: the start
    /// of the run.</summary>
    /// <param name="composition">The composition.</param>
    private void _Attach(CoreComposition composition)
    {
        Volatile.Write(ref _Composition, composition);
        if (composition.Settings.View(SettingScopeId.Application).GetBoolSetting(CountOnStartKey) == true)
        {
            _ = _Counter.Add(1);
        }
    }

    #endregion

    #region Entry parts

    /// <summary>The check mark of <c>Count on start</c>: the applied value of <c>sample.countOnStart</c>.</summary>
    /// <returns><see langword="true"/> while the setting is on; false before the run composed.</returns>
    private bool _CountOnStart() => Volatile.Read(ref _Composition) is { } composition
        && composition.Settings.View(SettingScopeId.Application).GetBoolSetting(CountOnStartKey) == true;

    #endregion

    #region Command

    /// <summary>Switches <c>sample.countOnStart</c> and applies the application settings.</summary>
    /// <param name="parameters">None.</param>
    /// <param name="context">The call.</param>
    /// <returns>The value afterwards, or InvalidState before the run composed or when the settings refuse the
    /// value.</returns>
    /// <remarks>The settings service applies one key only inside the base; an application applies its scope, so a
    /// pending edit of
    /// another application key on the Settings page is applied with it. The sample accepts that for a demo
    /// entry.</remarks>
    private async ValueTask<CommandResult<CountOnStartResult>> _ToggleAsync(NoParameters parameters,
        CommandContext context)
    {
        if (Volatile.Read(ref _Composition) is not { } composition)
        {
            return CommandResult.Fail<CountOnStartResult>(new CommandError(CommandErrorCode.InvalidState, "The sample is not composed yet."));
        }

        bool on = composition.Settings.View(SettingScopeId.Application).GetBoolSetting(CountOnStartKey) != true;
        string value = on
            ? "true"
            : "false";
        if (!composition.Settings.TrySetPending(SettingScopeId.Application, CountOnStartKey, value,
            out string? problem))
        {
            return CommandResult.Fail<CountOnStartResult>(new CommandError(CommandErrorCode.InvalidState, problem));
        }

        _ = await composition.Settings.ApplyAsync(SettingScopeId.Application).ConfigureAwait(false);
        return CommandResult.Ok(new CountOnStartResult(on));
    }

    #endregion
}
