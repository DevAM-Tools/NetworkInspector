// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The per-window notices above the page: a removed page, a refused deep link, the license decline, the values
/// of an Apply
/// that wait for a restart or a reset. Not meant for direct use: the shell renders it.</summary>
/// <remarks>The strip lives as long as the window, so it lends its dispatcher to the window's
/// <see cref="SettingsNotices"/>, which
/// removes a settings notice from any thread's settings change only through it.</remarks>
public partial class NoticeStrip : IDisposable
{
    /// <summary>The window's view state (the notices).</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The window's settings notices (they need this window's dispatcher).</summary>
    [Inject]
    private SettingsNotices _SettingsNotices { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>Follows the notices and attaches the window's dispatcher to the settings notices.</summary>
    protected override void OnInitialized()
    {
        _Session.Changed += _OnChanged;
        _SettingsNotices.Attach(InvokeAsync);
    }

    /// <summary>Re-renders (dispatcher).</summary>
    private void _OnChanged() => StateHasChanged();

    /// <summary>Stops following the notices and detaches the dispatcher.</summary>
    public void Dispose()
    {
        _Session.Changed -= _OnChanged;
        _SettingsNotices.Attach(null);
        GC.SuppressFinalize(this);
    }
}
