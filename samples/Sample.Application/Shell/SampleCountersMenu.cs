// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace Sample.Application.Shell;

/// <summary>The sample's live app menu branch Sample ▸ Counters: one entry per named counter, in creation order, added
/// and removed
/// with the counters while the sample runs; the branch is gone with the last counter. An entry opens the Counter
/// page.</summary>
/// <remarks>Shows how an application changes its menu while it runs: it injects <see cref="AppMenuEntries"/>, adds an
/// entry with
/// <see cref="AppMenuEntries.Add"/>, and disposes the handle to remove it; every window follows. It watches the view
/// state part
/// <c>sample.view</c> (at most ten deliveries a second) and matches its counters with the shown entries. Each entry's
/// path ends in a
/// number of this run (<c>Sample/Counters/Counter 3</c>), so two counters of one name get two entries; the label is the
/// counter's
/// name. Thread safety: the watch delivers on a timer thread and the start runs on the host's thread, and both change
/// the entries;
/// one <see cref="SemaphoreSlim"/> lets one match run at a time (a blocking hand-off: a match calls into the menu,
/// which raises
/// its change event, so a lock would hold a callback).
/// Sync: the UI tests (AppMenuLiveTests: the node keys, the labels).
/// </remarks>
/// <param name="menu">The application's runtime app menu entries.</param>
/// <param name="store">The UI state store of the run.</param>
/// <param name="view">The sample's view state part, which holds the named counters.</param>
internal sealed class SampleCountersMenu(AppMenuEntries menu, UiStateStore store, UiStatePart<SampleViewState> view)
    : IHostedService, IDisposable
{
    #region Configuration and state

    /// <summary>Lets one match at a time change <see cref="_Shown"/> and <see cref="_Next"/>: the start or the watch's
    /// timer thread.</summary>
    private readonly SemaphoreSlim _Serial = new(1, 1);

    /// <summary>The shown counters in creation order, each with the handle of its entry.</summary>
    private readonly List<(NamedCounter Counter, IDisposable Entry)> _Shown = [];

    /// <summary>The number of the next entry's path; never reused in a run.</summary>
    private int _Next = 1;

    /// <summary>The watch of the view state, once started.</summary>
    private IDisposable? _Watch;

    #endregion

    #region Lifecycle

    /// <summary>Starts watching the view state, then shows the counters it holds now (restored from the last
    /// run).</summary>
    /// <param name="cancellationToken">Unused: the start does not wait.</param>
    /// <returns>A completed task.</returns>
    /// <remarks>The watch starts first, so a change between the two steps is delivered and never lost; a delivery that
    /// overlaps the
    /// first match waits for it (<see cref="_Serial"/>), and the later match wins.</remarks>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _Watch = store.Watch(view, _Follow);
        _Follow(view.Value);
        return Task.CompletedTask;
    }

    /// <summary>Stops watching; the entries end with the run.</summary>
    /// <param name="cancellationToken">Unused.</param>
    /// <returns>A completed task.</returns>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _Watch?.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Stops watching.</summary>
    /// <remarks>The hand-off is not disposed: a delivery that the watch started before its end may still wait on it,
    /// and a
    /// <see cref="SemaphoreSlim"/> whose wait handle was never read holds no unmanaged resource.</remarks>
    public void Dispose() => _Watch?.Dispose();

    #endregion

    #region Matching

    /// <summary>Matches the shown entries with the counters: keeps each shown counter that is still there in order,
    /// removes the
    /// others, and adds an entry for each new counter.</summary>
    /// <param name="state">The view state now.</param>
    /// <remarks>Counters are only appended or removed, so one pass that walks both lists in order finds every change;
    /// two equal
    /// counters (same name and value) are interchangeable, so matching either one shows the same menu.</remarks>
    private void _Follow(SampleViewState state)
    {
        _Serial.Wait();
        try
        {
            List<(NamedCounter Counter, IDisposable Entry)> next = new(state.Counters.Count);
            int shown = 0;
            foreach (NamedCounter counter in state.Counters)
            {
                // The next shown entry of this counter; the shown entries before it belong to removed counters.
                int match = shown;
                while (match < _Shown.Count && _Shown[match].Counter != counter)
                {
                    match++;
                }

                if (match < _Shown.Count)
                {
                    _DisposeRange(shown, match);
                    next.Add(_Shown[match]);
                    shown = match + 1;
                }
                else
                {
                    next.Add((counter, _Add(counter)));
                }
            }

            _DisposeRange(shown, _Shown.Count);
            _Shown.Clear();
            _Shown.AddRange(next);
        }
        finally
        {
            _Serial.Release();
        }
    }

    /// <summary>Adds the entry of one counter.</summary>
    /// <param name="counter">The counter.</param>
    /// <returns>The entry's handle.</returns>
    private IDisposable _Add(NamedCounter counter)
    {
        string path = Invariant($"Sample/Counters/Counter {_Next++}");
        return menu.Add(new AppMenuEntry(path, LocalText.Fixed(counter.Name), "ui.navigate", "{\"page\":\"counter\"}", SampleOwner.Name));
    }

    /// <summary>Removes the entries of the shown counters from <paramref name="start"/> up to <paramref name="end"/>
    /// (exclusive).</summary>
    /// <param name="start">The first index.</param>
    /// <param name="end">The index after the last.</param>
    private void _DisposeRange(int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            _Shown[i].Entry.Dispose();
        }
    }

    #endregion
}
