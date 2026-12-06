// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Shell;

/// <summary>The base of the sample's views that show the counter: the value follows the counter at most ten times per
/// second
/// (a 100 ms timer that re-renders only when the value changed), started after the first interactive render.</summary>
/// <remarks>The base's refresh coalescer is internal; this is the sample's equivalent. Each view runs its loop on the
/// circuit's
/// dispatcher through <see cref="ComponentBase.InvokeAsync(Action)"/>.</remarks>
public abstract class CounterView : ComponentBase, IAsyncDisposable
{
    /// <summary>Ends the loop.</summary>
    private readonly CancellationTokenSource _Stop = new();

    /// <summary>Whether the loop runs.</summary>
    private bool _Started;

    /// <summary>The shown value.</summary>
    private long _Shown;

    /// <summary>The counter.</summary>
    [Inject]
    private SampleCounter _Counter { get; set; } = null!;

    /// <summary>The sample's texts in the window language.</summary>
    [Inject]
    protected ITexts<SampleTexts> Texts { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the view.</summary>
    [CascadingParameter]
    protected ShellView? View { get; set; }

    /// <summary>The shown value.</summary>
    protected long Value => Volatile.Read(ref _Shown);

    /// <summary>Reads the value.</summary>
    protected override void OnInitialized() => Volatile.Write(ref _Shown, _Counter.Read());

    /// <summary>Starts the loop after the first interactive render.</summary>
    /// <param name="firstRender">Whether this is the first render.</param>
    protected override void OnAfterRender(bool firstRender)
    {
        if (RendererInfo.IsInteractive && !_Started)
        {
            _Started = true;
            _ = _LoopAsync(_Stop.Token);
        }
    }

    /// <summary>Re-renders at most every 100 ms, only when the value changed.</summary>
    /// <param name="cancellationToken">Ends the loop.</param>
    /// <returns>A task.</returns>
    private Task _LoopAsync(CancellationToken cancellationToken) => CounterRefresh.RunAsync(_Counter.Read, () =>
        Volatile.Read(ref _Shown), value =>
    {
        Volatile.Write(ref _Shown, value);
        return InvokeAsync(StateHasChanged);
    }, cancellationToken);

    /// <summary>Ends the loop.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        await _Stop.CancelAsync().ConfigureAwait(true);
        _Stop.Dispose();
        GC.SuppressFinalize(this);
    }
}

/// <summary>The sample's status item <c>sample.counter</c>: <c>Counter 3</c> with a tooltip, in the language every
/// window shows;
/// information only, as every status item. Declare it with <see cref="Declare"/>.</summary>
/// <param name="counter">The counter it shows.</param>
/// <remarks>Shows how an application declares a status item: the read function returns the value now, and the counter's
/// <see cref="SampleCounter.Changed"/> asks every window to read it again (the bar reads at most ten times per second,
/// however often
/// the counter changes). The read needs the composition for the texts in the profile language, so it keeps the
/// composition from
/// <see cref="CoreBuilder.Composed"/>; before that no window exists. Thread safety: the read runs on each window's
/// dispatcher, in
/// several windows at once; it reads only thread-safe parts and the composition published once with a volatile
/// write.</remarks>
internal sealed class SampleCounterStatus(SampleCounter counter)
{
    /// <summary>The item id. Sync: the UI tests (<c>data-status='sample.counter'</c>).</summary>
    internal const string Id = "sample.counter";

    /// <summary>The composition of the run, once composed.</summary>
    private CoreComposition? _Composition;

    /// <summary>Declares the item (priority 400, the usual one of an application's items) and its refresh on every
    /// counter change.</summary>
    /// <param name="builder">The application builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    internal void Declare(BaseApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Core.Composed += composition => Volatile.Write(ref _Composition, composition);
        StatusItem item = builder.Shell.AddStatusItem(Id, 400, _Read);
        counter.Changed += (_, _) => item.Refresh();
    }

    /// <summary>The value now: <c>Counter {n}</c> (the German set leaves it English on purpose, the fallback demo) and
    /// its tooltip.</summary>
    /// <returns>The value, or null before the run composed.</returns>
    private StatusValue? _Read()
    {
        if (Volatile.Read(ref _Composition) is not { } composition)
        {
            return null;
        }

        string language = composition.Settings.View(SettingScopeId.Profile).GetStringSetting("ui.language") ?? "en";
        SampleTexts texts = composition.Texts.Get<SampleTexts>(language);
        return new StatusValue(texts.CounterValue(counter.Read()), Icons.Hash, StatusState.None, texts
            .CounterStatusTip);
    }
}

/// <summary>The sample's part of the About page: one row with the counter.</summary>
public partial class SampleAbout : CounterView;

/// <summary>The sample's part of the Welcome page.</summary>
public partial class SampleWelcome : ComponentBase
{
    /// <summary>The sample's texts in the window language.</summary>
    [Inject]
    private ITexts<SampleTexts> _T { get; set; } = null!;

    /// <summary>The window's appearance: a language change re-renders the view.</summary>
    [CascadingParameter]
    private ShellView? _View { get; set; }
}

/// <summary>The sample's refresh loop: re-renders a view when the counter changed, at most ten times per
/// second.</summary>
/// <remarks>Stateless; thread-safe. A short timer looks for a change and a stopwatch keeps at least 100 ms between two
/// renders,
/// because a 100 ms timer alone ticks faster than ten times per second on Windows (timer granularity 15.6
/// ms).</remarks>
internal static class CounterRefresh
{
    /// <summary>The smallest gap between two renders.</summary>
    private static readonly TimeSpan _Gap = TimeSpan.FromMilliseconds(100);

    /// <summary>Runs until cancelled: renders when the value changed and the gap since the last render
    /// passed.</summary>
    /// <param name="read">Reads the counter.</param>
    /// <param name="shown">The value the view shows now.</param>
    /// <param name="render">Shows a value (sets it and re-renders on the circuit).</param>
    /// <param name="cancellationToken">Ends the loop.</param>
    /// <returns>A task that ends quietly when cancelled or when the circuit is gone.</returns>
    internal static async Task RunAsync(Func<long> read, Func<long> shown, Func<long, Task> render,
        CancellationToken cancellationToken)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(20));
        Stopwatch sinceRender = Stopwatch.StartNew();
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                long value = read();
                if (value != shown() && sinceRender.Elapsed >= _Gap)
                {
                    sinceRender.Restart();
                    await render(value).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The view closed.
        }
        catch (ObjectDisposedException)
        {
            // The circuit is gone.
        }
    }
}
