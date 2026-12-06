// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The one context menu of a window: opened by right click, long press, the ContextMenu key, or Shift+F10 on
/// an element
/// with <c>data-ctx</c>, or by a view through <see cref="ContextMenuService.Open"/>. Not meant for direct use: the
/// shell renders it.</summary>
/// <remarks>The menu is a <c>role="menu"</c> placed at the pointer (flipped near the edges by the script), with the
/// menu keys of
/// the app menu; disabled entries carry their reason as tooltip, enabled ones their own tooltip; a header line and a
/// text block are
/// no menu items. Submenus open on hover (after <c>--tip-delay</c>), ArrowRight, and click; from the tablet band (744
/// layout px) they fly out to the side and
/// flip to the left (and up) when they would leave the window, below the tablet band (744 layout px) they show inline.
/// Focus returns to the element that
/// opened the menu. Sync: README.md § Context menus.</remarks>
public partial class ContextMenu : IDisposable
{
    /// <summary>The window's context menu state.</summary>
    [Inject]
    private ContextMenuService _Service { get; set; } = null!;

    /// <summary>The window's script calls.</summary>
    [Inject]
    private ShellScript _Script { get; set; } = null!;

    /// <summary>Runs entry commands.</summary>
    [Inject]
    private ShellCommands _Commands { get; set; } = null!;

    /// <summary>The composition (texts).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's toasts: an action that ran names its result.</summary>
    [Inject]
    private ToastService _Toasts { get; set; } = null!;

    /// <summary>The window's appearance (language).</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }

    /// <summary>The menu element while open.</summary>
    private ElementReference _Element;

    /// <summary>The shown menu, or null.</summary>
    private OpenContextMenu? _Menu;

    /// <summary>The menu that was placed and focused.</summary>
    private OpenContextMenu? _Placed;

    /// <summary>The accessible name of the menu.</summary>
    private string _Label => _Texts.Current.ContextMenu;

    /// <summary>Follows the window's context menu.</summary>
    protected override void OnInitialized() => _Service.Changed += _OnChanged;

    /// <summary>Places and focuses a newly opened menu; releases the trap after a close.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    /// <returns>A task.</returns>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!RendererInfo.IsInteractive)
        {
            return;
        }

        if (_Menu is { } menu && !ReferenceEquals(menu, _Placed))
        {
            _Placed = menu;
            await _Script.OpenContextMenuAsync(_Element, menu.ClientX, menu.ClientY, menu.ReturnFocusId).ConfigureAwait(
                true);
        }
        else if (_Menu is null && _Placed is not null)
        {
            _Placed = null;
            await _Script.ReleaseDetachedAsync().ConfigureAwait(true);
        }
    }

    /// <summary>A text in the window language.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The resolved text.</returns>
    private string _Resolve(LocalText text) => text.Resolve(_Composition.Texts, _View?.Language ?? "en");

    /// <summary>The tooltip of an entry: the reason of a disabled entry, else its own tooltip, else none.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="reason">Why it is disabled, resolved, or null.</param>
    /// <returns>The text for <c>data-tip</c>, or null. The tooltip layer bounds what shows
    /// (<c>TooltipBound</c>).</returns>
    private string? _Tip(ContextMenuEntry entry, string? reason)
    {
        if (reason is not null)
        {
            return reason;
        }

        return entry.Tooltip is { } tooltip
            ? _Resolve(tooltip)
            : null;
    }

    /// <summary>Runs an entry: its local action or its command (origin Ui), then closes the menu.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="reason">Why it is disabled, or null.</param>
    /// <returns>A task.</returns>
    private async Task _RunAsync(ContextMenuEntry entry, string? reason)
    {
        if (reason is not null)
        {
            return;
        }

        _Service.Close();
        if (entry.Local is { } local)
        {
            await local().ConfigureAwait(true);
            return;
        }

        if (entry.CommandName is { } command)
        {
            JsonCommandAnswer answer = await _Commands.RunAsync(command, entry.ParametersJson, entry.Target)
                .ConfigureAwait(true);
            if (entry.IsAction && answer.Ok)
            {
                _Toasts.Show(ResultText(answer.ResultJson, _Resolve(entry.Label), _Texts.Current), ToastKind.Success);
            }
        }
    }

    /// <summary>The toast of an action that ran: the result's first text member (a greeting, a summary), else
    /// <c>{label}: done</c>.</summary>
    /// <param name="resultJson">The command's result as JSON, or null.</param>
    /// <param name="label">The action's label in the window language.</param>
    /// <param name="texts">The base texts of the window language.</param>
    /// <returns>The text; at most the first text member of a result object, never the raw JSON.</returns>
    /// <remarks>Security: the result is shown as text (the toast writes <c>textContent</c>); a malformed result falls
    /// back to the label.</remarks>
    internal static string ResultText(string? resultJson, string label, BaseTexts texts)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(texts);
        if (resultJson is not null)
        {
            try
            {
                using JsonDocument result = JsonDocument.Parse(resultJson);
                if (result.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty property in result.RootElement.EnumerateObject())
                    {
                        if (property.Value.ValueKind == JsonValueKind.String && property.Value
                            .GetString() is { Length: > 0 } text)
                        {
                            return text;
                        }

                        break;
                    }
                }
            }
            catch (JsonException)
            {
                // A result that is no JSON names nothing; the label does.
            }
        }

        return texts.ActionDone(label);
    }

    /// <summary>Re-renders on open and close.</summary>
    private void _OnChanged()
    {
        _Menu = _Service.Current;
        StateHasChanged();
    }

    /// <summary>Stops following the state.</summary>
    public void Dispose()
    {
        _Service.Changed -= _OnChanged;
        GC.SuppressFinalize(this);
    }
}
