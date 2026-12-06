// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Pages.Settings;

/// <summary>The profile management on the Profile tab: one line per profile (the name, cut with its full text as
/// tooltip, the current
/// chip, and the icon tools Switch, Rename, and Delete with a confirmation, whose tooltips name the action and the
/// profile) and a
/// create row (name, Copy from). Switch is disabled on the active profile with the reason. Rename shows a field holding
/// the name in
/// place of the name: Enter renames, Escape or leaving the field without a refusal closes it and keeps the name, and a
/// refusal keeps
/// it open with the sentence below it.</summary>
/// <remarks>Every action is a <c>profiles.*</c> command with origin Ui; a refusal shows its sentence below the row.
/// Refreshes on
/// <see cref="ProfileService.ProfilesChanged"/> and <see cref="ProfileService.ProfileChanged"/>. Renderer thread only:
/// the rename
/// state (<see cref="_Renaming"/>) and the typed names change in event handlers of this window.</remarks>
public partial class ProfileManager : IDisposable
{
    /// <summary>The composition (profiles).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>Runs commands with origin Ui.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The window's popups (the delete confirmation).</summary>
    [Inject]
    private PopupLauncher _Popups { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's appearance (re-render on a language change).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The typed new names per profile.</summary>
    private readonly Dictionary<string, string> _NewNames = new(StringComparer.Ordinal);

    /// <summary>The refusal per profile row (empty key: the create row).</summary>
    private readonly Dictionary<string, string> _Problems = new(StringComparer.Ordinal);

    /// <summary>The profiles.</summary>
    private IReadOnlyList<string> _Profiles = [];

    /// <summary>The active profile.</summary>
    private string _Active = string.Empty;

    /// <summary>The name of a new profile.</summary>
    private string _CreateName = string.Empty;

    /// <summary>The copy source of a new profile; empty for none.</summary>
    private string _CopyFrom = string.Empty;

    /// <summary>Whether the profile events are followed.</summary>
    private bool _Subscribed;

    /// <summary>The profile whose rename field shows, or null while none does.</summary>
    private string? _Renaming;

    /// <summary>The rename field while it shows.</summary>
    private ElementReference _RenameField;

    /// <summary>Whether the next render moves the focus into the rename field that Rename just opened.</summary>
    private bool _FocusRename;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>The explanation of what profiles hold and what stays shared across profiles.</summary>
    private string _Explanation => _Composition.PluginsEnabled
        ? _T.ProfileExplanationWithPlugins
        : _T.ProfileExplanationWithoutPlugins;

    /// <inheritdoc/>
    public void Dispose()
    {
        _Composition.Profiles.ProfilesChanged -= _OnChanged;
        _Composition.Profiles.ProfileChanged -= _OnChanged;
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnInitialized() => _Read();

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (!_Subscribed)
        {
            _Subscribed = true;
            _Composition.Profiles.ProfilesChanged += _OnChanged;
            _Composition.Profiles.ProfileChanged += _OnChanged;
        }

        // The field Rename opened exists only after this render: focus it once, so typing goes there at once.
        if (_FocusRename && _Renaming is not null)
        {
            _FocusRename = false;
            try
            {
                await _RenameField.FocusAsync().ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is JSDisconnectedException
                or TaskCanceledException
                or ObjectDisposedException)
            {
                // The window closed after the render: there is nothing left to focus.
            }
            catch (JSException)
            {
                // A profile event re-rendered the list between the render and the focus and the field is gone; the
                // person's next
                // Rename opens it again.
            }
        }
    }

    /// <summary>Re-reads on the dispatcher after a profile event of any thread.</summary>
    /// <param name="sender">The profiles.</param>
    /// <param name="args">The event.</param>
    private void _OnChanged(object? sender, EventArgs args) => _ = InvokeAsync(() =>
    {
        _Read();
        StateHasChanged();
    });

    /// <summary>Reads the profiles and the active one.</summary>
    private void _Read()
    {
        _Profiles = _Composition.Profiles.List();
        _Active = _Composition.Profiles.Active;
    }

    /// <summary>The refusal of a row, or null.</summary>
    /// <param name="row">The profile, or empty for the create row.</param>
    /// <returns>The sentence or null.</returns>
    private string? _ProblemOf(string row) => _Problems.TryGetValue(row, out string? problem)
        ? problem
        : null;

    /// <summary>The typed new name of a profile (its own name before typing).</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The name.</returns>
    private string _NewNameOf(string profile) => _NewNames.TryGetValue(profile, out string? name)
        ? name
        : profile;

    /// <summary>Takes a typed new name on every input (a render between typing and a change event would otherwise drop
    /// it).</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="args">The change.</param>
    private void _OnNewName(string profile, ChangeEventArgs args) => _NewNames[profile] = args.Value as string ?? string
        .Empty;

    /// <summary>Runs one profile command and records its refusal for a row.</summary>
    /// <param name="row">The row key.</param>
    /// <param name="name">The command.</param>
    /// <param name="parameters">The parameters.</param>
    /// <returns>Whether it ran.</returns>
    private async Task<bool> _RunAsync(string row, string name, object parameters)
    {
        string json = JsonSerializer.Serialize(parameters, parameters.GetType(), BaseJson.Options);
        JsonCommandAnswer answer = await _Commands.RunAsync(name, json, toastOnRefusal: false).ConfigureAwait(true);
        if (answer.Ok)
        {
            _ = _Problems.Remove(row);
        }
        else
        {
            _Problems[row] = answer.Error?.Message ?? string.Empty;
        }

        _Read();
        return answer.Ok;
    }

    /// <summary>Switches to a profile.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>A task.</returns>
    private async Task _SwitchAsync(string profile) =>
        _ = await _RunAsync(profile, ProfileCommands.Switch.Name, new ProfileNameParameters(profile)).ConfigureAwait(
            true);

    /// <summary>Opens the rename field of a profile in place of its name, holding the name, and focuses it after the
    /// render; a rename
    /// field open on another profile closes first, keeping that profile's name.</summary>
    /// <param name="profile">The profile.</param>
    private void _StartRename(string profile)
    {
        if (_Renaming is { } open && open != profile)
        {
            _EndRename(open);
        }

        _Renaming = profile;
        _NewNames[profile] = profile;
        _FocusRename = true;
    }

    /// <summary>The keys of the rename field: Enter renames to the typed name, Escape closes the field and keeps the
    /// name; any other
    /// key types.</summary>
    /// <param name="profile">The profile of the field.</param>
    /// <param name="args">The key.</param>
    /// <returns>A task.</returns>
    private Task _OnRenameKeyAsync(string profile, KeyboardEventArgs args)
    {
        switch (args.Key)
        {
            case "Enter":
                return _RenameAsync(profile);
            case "Escape":
                _EndRename(profile);
                return Task.CompletedTask;
            default:
                return Task.CompletedTask;
        }
    }

    /// <summary>The rename field lost the focus without Enter: it closes and keeps the name, unless a refusal shows for
    /// the row; then
    /// the field stays with its sentence until the person's next action.</summary>
    /// <param name="profile">The profile of the field.</param>
    private void _OnRenameBlur(string profile)
    {
        if (_Problems.ContainsKey(profile))
        {
            return;
        }

        _EndRename(profile);
    }

    /// <summary>Closes the rename field of a profile: drops the typed name and the row's refusal; the name
    /// stays.</summary>
    /// <param name="profile">The profile.</param>
    private void _EndRename(string profile)
    {
        if (_Renaming == profile)
        {
            _Renaming = null;
        }

        _ = _NewNames.Remove(profile);
        _ = _Problems.Remove(profile);
    }

    /// <summary>Renames a profile to the typed name; the field closes only when the command ran, and a refusal keeps it
    /// open with its
    /// sentence.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>A task.</returns>
    private async Task _RenameAsync(string profile)
    {
        if (await _RunAsync(profile, ProfileCommands.Rename.Name, new ProfileRenameParameters(profile, _NewNameOf(
            profile).Trim())).ConfigureAwait(true))
        {
            _ = _NewNames.Remove(profile);
            if (_Renaming == profile)
            {
                _Renaming = null;
            }
        }
    }

    /// <summary>Deletes a profile after the confirmation.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>A task.</returns>
    private async Task _DeleteAsync(string profile)
    {
        BaseTexts t = _T;
        PopupOutcome<ConfirmResult> outcome = await _Popups.OpenAsync(BasePopups.Confirm,
            new ConfirmParameters(t.DeleteProfileTitle(profile), t.DeleteProfileStatement, t.Delete, t.Cancel,
                Destructive: true),
            CancellationToken.None).ConfigureAwait(true);
        if (outcome is { Answered: true, Value.Confirmed: true })
        {
            _ = await _RunAsync(profile, ProfileCommands.Delete.Name, new ProfileNameParameters(profile))
                .ConfigureAwait(true);
        }
    }

    /// <summary>Creates a profile, copied from the chosen one or empty.</summary>
    /// <returns>A task.</returns>
    private async Task _CreateAsync()
    {
        string? copyFrom = _CopyFrom.Length == 0
            ? null
            : _CopyFrom;
        if (await _RunAsync(string.Empty, ProfileCommands.Create.Name, new ProfileCreateParameters(_CreateName.Trim(),
            copyFrom)).ConfigureAwait(true))
        {
            _CreateName = string.Empty;
        }
    }
}
