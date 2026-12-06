// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The layer over the page rail, the top row, and the page area while the plugins load and start after
/// acceptance: it names every
/// plugin still waiting or starting. Not meant for direct use: the shell shows it until every plugin settled.</summary>
public partial class LoadingScreen : IDisposable
{
    /// <summary>The composition (the plugin rows).</summary>
    [Inject]
    private CoreComposition _Composition { get; set; } = null!;

    /// <summary>The base texts.</summary>
    [Inject]
    private ITexts<BaseTexts> _Texts { get; set; } = null!;

    /// <summary>The window's view state.</summary>
    [Inject]
    private ShellSession _Session { get; set; } = null!;

    /// <summary>The UI names of the plugins still waiting or starting.</summary>
    private IReadOnlyList<string> _Starting = [];

    /// <summary>The coalescer of plugin events.</summary>
    private RefreshCoalescer? _Refresh;

    /// <summary>Reads the rows.</summary>
    protected override void OnInitialized() => _Read();

    /// <summary>Follows the plugins after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (!RendererInfo.IsInteractive || _Refresh is not null)
        {
            return;
        }

        _Refresh = new RefreshCoalescer(TimeProvider.System, () => InvokeAsync(() =>
        {
            _Read();
            StateHasChanged();
        }), 10, _Session, _Composition.Messages);
        _Composition.Plugins.Changed += _OnPluginsChanged;
        _Refresh.Signal();
    }

    /// <summary>Reads the plugins still waiting or starting.</summary>
    private void _Read() => _Starting = [.. _Composition.Plugins.Rows()
        .Where(static row => row.State is PluginState.Waiting or PluginState.Starting).Select(static row => row
            .UiName)];

    /// <summary>A plugin event (any thread).</summary>
    /// <param name="sender">The host.</param>
    /// <param name="args">The event.</param>
    private void _OnPluginsChanged(object? sender, EventArgs args) => _Refresh?.Signal();

    /// <summary>Stops following the plugins.</summary>
    public void Dispose()
    {
        _Composition.Plugins.Changed -= _OnPluginsChanged;
        _Refresh?.Dispose();
        GC.SuppressFinalize(this);
    }
}
