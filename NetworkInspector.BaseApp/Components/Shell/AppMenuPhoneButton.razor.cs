// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The app-menu button of the phone band: an icon button that opens the drawer, which holds the app menu and
/// the page rail.
/// From the tablet band (744 layout px) the CSS hides it and the rail's <see cref="AppMenu"/> button is the one
/// app-menu button. Not meant for direct use: the
/// shell renders it at the start of the top row.</summary>
/// <remarks>The drawer state lives in the window's <see cref="ShellSession"/>; the button re-renders on its change
/// (raised on the
/// window's dispatcher), so <c>aria-expanded</c> follows.</remarks>
public partial class AppMenuPhoneButton : IDisposable
{
    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The base texts now.</summary>
    private BaseTexts _T => _Texts.Current;

    /// <summary>Follows the drawer state.</summary>
    protected override void OnInitialized() => _Session.Changed += StateHasChanged;

    /// <summary>Opens the drawer.</summary>
    private void _OpenDrawer() => _Session.SetDrawer(true);

    /// <summary>Stops following the drawer state.</summary>
    public void Dispose()
    {
        _Session.Changed -= StateHasChanged;
        GC.SuppressFinalize(this);
    }
}
