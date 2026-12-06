// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>
/// Where the base shows an instance: its id in a pill of its palette color, its display name beside it where room
/// allows, and a
/// tooltip naming kind, id, and name (<c>Counter 1 · Front door</c>). A rename or a color change shows in every window
/// within one
/// refresh interval (at most ten per second), without a reload.
/// </summary>
/// <remarks>
/// Render mode: rendered inside the interactive shell; it follows <see cref="TargetRegistry.Changed"/> after its first
/// interactive
/// render through a <see cref="RefreshCoalescer"/>, so a burst of renames costs at most ten renders per second per
/// badge. An
/// instance that does not exist (it ended) shows its id in the neutral pill and a tooltip with kind and id only.
/// Security: the name is shown as text (Blazor encodes it), and the color class is built from the registry's checked
/// number, never
/// from caller text.
/// Sync: <see cref="TargetRegistry"/> (the face), the classes <c>ni-swatch-c1</c> to <c>ni-swatch-c10</c> of
/// Styles/dashboard.css and <c>ni-badge-instance*</c> of Styles/shell.css.
/// </remarks>
/// <seealso cref="TargetRegistry"/>
/// <seealso cref="InstanceFace"/>
public partial class InstanceBadge : IDisposable
{
    #region Parameters and state

    /// <summary>The instance the badge shows.</summary>
    [Parameter, EditorRequired]
    public TargetInstanceId Instance { get; set; }

    /// <summary>The composition: the target registry and the texts.</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The window's view state: a hidden window refreshes when it shows again.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's appearance: the language of the kind name.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The face shown, or null when the instance does not exist.</summary>
    private InstanceFace? _Face;

    /// <summary>Coalesces the changes into renders; created after the first interactive render.</summary>
    private RefreshCoalescer? _Refresh;

    #endregion

    #region Reading the face

    /// <summary>Reads the face of the shown instance.</summary>
    protected override void OnParametersSet() => _Face = _ReadFace();

    /// <summary>The face now, or null when the instance does not exist.</summary>
    /// <returns>The face.</returns>
    private InstanceFace? _ReadFace() => Instance.Kind is not null && _Composition.Targets.TryGetFace(Instance,
        out InstanceFace? face)
        ? face
        : null;

    /// <summary>The tooltip: <c>{kind name} {id} · {name}</c>, or <c>{kind name} {id}</c> without a face.</summary>
    private string _Tip => TipOf(_Composition, _View?.Language ?? "en", Instance, _Face);

    /// <summary>The tooltip of an instance in a language, as the badge shows it; the Settings tab carries the same text
    /// so focus
    /// shows it too.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="language">The language code of the kind name.</param>
    /// <param name="instance">The instance.</param>
    /// <param name="face">Its face, or null when it does not exist.</param>
    /// <returns>The text; the kind text stands for the kind name of a kind nobody registered.</returns>
    internal static string TipOf(CoreComposition composition, string language, TargetInstanceId instance,
        InstanceFace? face)
    {
        ArgumentNullException.ThrowIfNull(composition);
        string kind = instance.Kind ?? string.Empty;
        string kindName = composition.Targets.TryGetKindName(kind, out LocalText? uiName)
            ? uiName.Resolve(composition.Texts, language)
            : kind;
        return face is null
            ? Invariant($"{kindName} {instance.Instance}")
            : Invariant($"{kindName} {instance.Instance} · {face.Name}");
    }

    /// <summary>The color as the text of <c>data-color</c>: the number, or <c>none</c>.</summary>
    private string _ColorText => _Face?.Color is { } color
        ? color.ToString(CultureInfo.InvariantCulture)
        : "none";

    /// <summary>The class that fills the pill: the swatch class of the color, or the neutral class.</summary>
    private string _ColorClass => _Face?.Color is { } color
        ? Invariant($"ni-swatch-c{color}")
        : "ni-badge-instance-none";

    #endregion

    #region Following changes

    /// <summary>Subscribes to the registry after the first interactive render and reads once more (a change before the
    /// subscription raised no handler here).</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(_OnRefresh), 10, _Session, _Composition
            .Messages);
        _Composition.Targets.Changed += _OnChanged;
        _Refresh.Signal();
    }

    /// <summary>Marks a change of the shown instance (raised on the changing thread).</summary>
    /// <param name="sender">The registry.</param>
    /// <param name="id">The instance that changed.</param>
    private void _OnChanged(object? sender, TargetInstanceId id)
    {
        if (id == Instance)
        {
            _Refresh?.Signal();
        }
    }

    /// <summary>Reads the face and renders when it differs.</summary>
    private void _OnRefresh()
    {
        InstanceFace? face = _ReadFace();
        if (face != _Face)
        {
            _Face = face;
            StateHasChanged();
        }
    }

    /// <summary>Ends the subscription and the coalescer.</summary>
    public void Dispose()
    {
        _Composition.Targets.Changed -= _OnChanged;
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }

    #endregion
}
