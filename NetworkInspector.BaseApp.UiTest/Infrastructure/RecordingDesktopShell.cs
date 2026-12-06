// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using IDesktopShell = NetworkInspector.BaseApp.Hosting.IDesktopShell;

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>A further window the web package asked the desktop shell for.</summary>
/// <param name="Address">The page of the window.</param>
/// <param name="Title">The window title.</param>
/// <param name="Closed">What the shell runs when the window closes (returns the widget).</param>
internal sealed record RecordedWindow(Uri Address, string Title, Action Closed);

/// <summary>An <see cref="IDesktopShell"/> without windows for in-process desktop journeys: records the start address,
/// the close
/// question, and each further window; <see cref="Run"/> blocks until the stop token, as the real shell does.</summary>
/// <remarks>Thread safety: the start is published through a <see cref="TaskCompletionSource{T}"/> after the close
/// question was
/// stored (the completion orders the write before every reader); the windows go through an unbounded
/// <see cref="Channel{T}"/> (the
/// web package writes from any thread, the test reads). Not reusable: one run per instance.</remarks>
internal sealed class RecordingDesktopShell : IDesktopShell
{
    /// <summary>Completes with the start address once the run handed it over.</summary>
    private readonly TaskCompletionSource<Uri> _Started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The further windows in the order asked for.</summary>
    private readonly Channel<RecordedWindow> _Windows = Channel.CreateUnbounded<RecordedWindow>();

    /// <summary>The page's close question; set before <see cref="_Started"/> completes.</summary>
    private Func<ValueTask<bool>>? _ConfirmClose;

    /// <summary>The start address the run handed to the shell (the entry address with <c>host=desktop</c>).</summary>
    public Task<Uri> Started => _Started.Task;

    /// <summary>Asks the page whether to close, as the main window does when the person closes it.</summary>
    /// <returns>Whether the person confirmed.</returns>
    /// <exception cref="InvalidOperationException">The run has not started the shell yet.</exception>
    public ValueTask<bool> AskToCloseAsync()
    {
        Func<ValueTask<bool>> confirm = _Started.Task.IsCompleted && _ConfirmClose is not null
            ? _ConfirmClose
            : throw new InvalidOperationException("The run has not started the desktop shell yet.");
        return confirm();
    }

    /// <summary>Waits for the next further window.</summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The window.</returns>
    public ValueTask<RecordedWindow> NextWindowAsync(CancellationToken cancellationToken) => _Windows.Reader.ReadAsync(
        cancellationToken);

    /// <inheritdoc/>
    public bool TryCheckWebView([NotNullWhen(false)] out string? missing)
    {
        missing = null;
        return true;
    }

    /// <inheritdoc/>
    public int Run(Uri startAddress, Func<ValueTask<bool>> confirmClose, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(startAddress);
        ArgumentNullException.ThrowIfNull(confirmClose);
        _ConfirmClose = confirmClose;
        _ = _Started.TrySetResult(startAddress);

        // The contract: Run blocks the calling thread until the application ends (the real shell runs its window loop
        // here).
        _ = stop.WaitHandle.WaitOne();
        _ = _Windows.Writer.TryComplete();
        return 0;
    }

    /// <inheritdoc/>
    public void OpenWindow(Uri address, string title, Action closed)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(closed);
        _ = _Windows.Writer.TryWrite(new RecordedWindow(address, title, closed));
    }
}
