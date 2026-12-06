// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Widgets;

/// <summary>The clock widget: the time of its zone (<c>local</c> or <c>utc</c>), refreshed once a second while it
/// shows; its status
/// line reads <c>live</c> and the time, with the zone as the time's tooltip.</summary>
/// <remarks>The timer starts only in an interactive rendering and ends with the component; each tick sets the status on
/// the
/// component's dispatcher, so every window that shows the clock reads the newest time.</remarks>
public partial class ClockWidget : IDisposable
{
    /// <summary>The sample texts.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>Ends the timer.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>Whether the timer runs.</summary>
    private bool _Started;

    /// <summary>The shown time.</summary>
    private string _Text => _Now().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    public void Dispose()
    {
        _Stop.Cancel();
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    protected override void OnParametersSet() => _SetLiveStatus();

    /// <summary>Sets the status line: <c>live</c> and the time, the zone as its tooltip.</summary>
    private void _SetLiveStatus()
    {
        string zone = _IsUtc
            ? _T.Current.UtcTime
            : _T.Current.LocalTime;
        SetStatus(new WidgetStatus(StatusState.Live, [new WidgetStatusPart(_Text, zone)]));
    }

    /// <inheritdoc/>
    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender && RendererInfo.IsInteractive && !_Started)
        {
            _Started = true;
            _ = _TickAsync();
        }
    }

    /// <summary>Whether the clock shows UTC.</summary>
    private bool _IsUtc => string.Equals(State.Zone, "utc", StringComparison.Ordinal);

    /// <summary>The time of the zone.</summary>
    /// <returns>The time.</returns>
    private DateTimeOffset _Now() => _IsUtc
        ? TimeProvider.System.GetUtcNow()
        : TimeProvider.System.GetLocalNow();

    /// <summary>Re-renders once a second until the widget goes away.</summary>
    /// <returns>A task that never faults.</returns>
    private async Task _TickAsync()
    {
        try
        {
            using PeriodicTimer timer = new(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(_Stop.Token).ConfigureAwait(false))
            {
                await InvokeAsync(() =>
                {
                    _SetLiveStatus();
                    StateHasChanged();
                }).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The widget went away.
        }
        catch (ObjectDisposedException)
        {
            // The widget went away between the tick and the render.
        }
    }
}
