// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components;

/// <summary>The document of every window: the one owner of <c>&lt;title&gt;</c>, the theme, the UI scale, and the
/// language.</summary>
/// <remarks>Render mode: Interactive Server (owner decision); the whole document is server-rendered first, so the first
/// frame has the
/// right theme without script. The appearance comes from the profile settings, run overrides included
/// (<see cref="Appearance"/>,
/// its one reader). The UI scale (the root font size) scales every rem length; borders, the focus ring, and touch
/// floors are px tokens and do not scale.
/// <para>Security: the session id of the document request travels to the browser that already holds it, inside the
/// protected
/// component-state payload of the interactive root; no other client receives it.</para></remarks>
public partial class App
{
    /// <summary>The application's identity.</summary>
    [Inject]
    private ApplicationIdentity _Identity { get; set; } = null!;

    /// <summary>The appearance of the active profile.</summary>
    [Inject]
    private Appearance _Appearance { get; set; } = null!;

    /// <summary>The style assets: the head links in order.</summary>
    [Inject]
    private StyleAssets _Styles { get; set; } = null!;

    /// <summary>The web registrations (the sessions).</summary>
    [Inject]
    private WebRegistrations _Web { get; set; } = null!;

    /// <summary>The request of the static render; null in an interactive render.</summary>
    [CascadingParameter]
    private HttpContext? _HttpContext { get; set; }

    /// <summary>The session id of this window, or null.</summary>
    private string? _SessionId;

    /// <summary>The style attribute of the html element: the UI scale of the profile.</summary>
    private string _RootStyle => Invariant($"font-size:{_Appearance.ScalePercent}%");

    /// <summary>True when this document is shown in the desktop window; turns on desktop-host.js.</summary>
    private bool _DesktopDocument => DesktopHostMarker.IsDesktopDocument(_HttpContext);

    /// <summary>Reads the session of the document request.</summary>
    protected override void OnInitialized()
    {
        string? cookie = _HttpContext?.Request.Cookies[AccessGateMiddleware.CookieName];
        _SessionId = _Web.Sessions is { } sessions && sessions.IsValid(cookie)
            ? cookie
            : null;
    }
}
