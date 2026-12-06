// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>How a <see cref="LifePlugin"/> behaves in <c>StartAsync</c>.</summary>
internal enum StartBehavior
{
    /// <summary>Logs <c>started</c> and returns.</summary>
    Normal,

    /// <summary>Throws <c>start boom</c>.</summary>
    Throw,

    /// <summary>Waits until its token is cancelled.</summary>
    WaitForToken,

    /// <summary>Never completes and ignores its token.</summary>
    NeverComplete,

    /// <summary>Blocks its thread for 30 s before it returns a task (a plugin that waits synchronously).</summary>
    BlockThread,

    /// <summary>Registers a callback on its token that throws, then waits for the token.</summary>
    ThrowingCallbackThenWait,

    /// <summary>Throws a <see cref="TimeoutException"/> of its own (a plugin that gave up on something it waited
    /// for).</summary>
    ThrowTimeoutException,

    /// <summary>Ignores its token and waits until the test calls <see cref="LifePlugin.ReleaseWithFailure"/>, then
    /// throws.</summary>
    WaitForReleaseThenThrow,

    /// <summary>Ignores its token and waits until the test calls <see cref="LifePlugin.Release"/>, then reads the
    /// token's wait
    /// handle and reports in <see cref="LifePlugin.TokenUse"/> whether the token was still usable.</summary>
    WaitForReleaseThenUseToken,
}

/// <summary>How a <see cref="LifePlugin"/> behaves in <c>StopAsync</c>.</summary>
internal enum StopBehavior
{
    /// <summary>Returns.</summary>
    Normal,

    /// <summary>Throws <c>stop boom</c>.</summary>
    Throw,

    /// <summary>Waits until its token is cancelled.</summary>
    WaitForToken,

    /// <summary>Blocks its thread for 30 s before it returns (a plugin that waits synchronously).</summary>
    BlockThread,

    /// <summary>Throws a <see cref="TimeoutException"/> of its own.</summary>
    ThrowTimeoutException,

    /// <summary>Ignores its token and waits until the test calls <see cref="LifePlugin.ReleaseWithFailure"/>, then
    /// throws.</summary>
    WaitForReleaseThenThrow,
}

/// <summary>
/// A built-in test plugin with configurable lifecycle behavior. It writes <c>name.Configure</c>, <c>name.Start</c>, and
/// <c>name.Stop</c> into a shared ordered list (guarded by a lock on the list), registers a source kind when asked, and
/// records
/// whether its stopping token was already cancelled when <c>StopAsync</c> ran. Thread safety: lifecycle calls are
/// sequential.
/// </summary>
internal sealed class LifePlugin : INamedTestPlugin
{
    #region Fields

    private readonly string _Name;

    private readonly List<string> _Calls;

    private readonly StartBehavior _Start;

    private readonly StopBehavior _Stop;

    private readonly string? _SourceKind;

    // Completed by ReleaseWithFailure; asynchronous continuations so that the test thread never runs the plugin's code.
    private readonly TaskCompletionSource _Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completed by <see cref="Release"/>; asynchronous continuations for the same reason as
    /// <see cref="_Release"/>.</summary>
    private readonly TaskCompletionSource _ReleaseOk = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private IPluginContext? _Context;

    #endregion

    #region Lifecycle

    /// <summary>Creates the plugin.</summary>
    /// <param name="name">Plugin name.</param>
    /// <param name="calls">Shared call log.</param>
    /// <param name="start">Behavior of <c>StartAsync</c>.</param>
    /// <param name="stop">Behavior of <c>StopAsync</c>.</param>
    /// <param name="sourceKind">Source kind to register, or <see langword="null"/>.</param>
    internal LifePlugin(string name, List<string> calls, StartBehavior start = StartBehavior.Normal, StopBehavior stop =
        StopBehavior.Normal,
        string? sourceKind = null)
    {
        _Name = name;
        _Calls = calls;
        _Start = start;
        _Stop = stop;
        _SourceKind = sourceKind;
    }

    #endregion

    #region Public API

    /// <inheritdoc/>
    public string Name => _Name;

    /// <summary>Whether <c>Stopping</c> was already cancelled when <c>StopAsync</c> ran; <see langword="null"/> before
    /// it ran.</summary>
    internal bool? StoppingWasCancelledAtStop { get; private set; }

    /// <summary>Lets a call that waits for the release finish with the exception <c>late boom</c>.</summary>
    internal void ReleaseWithFailure() => _Release.SetException(new InvalidOperationException("late boom"));

    /// <summary>Lets a call that waits for the release go on.</summary>
    internal void Release() => _ReleaseOk.SetResult();

    /// <summary>"usable" or "disposed": what <see cref="StartBehavior.WaitForReleaseThenUseToken"/> found after the
    /// release.</summary>
    internal TaskCompletionSource<string> TokenUse { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether a token can still be used: its wait handle needs a source that is not disposed.</summary>
    /// <param name="token">The token of the call.</param>
    /// <returns>"usable", or "disposed" when the source behind it was disposed.</returns>
    private static string _TokenState(CancellationToken token)
    {
        try
        {
            _ = token.WaitHandle;
            return "usable";
        }
        catch (ObjectDisposedException)
        {
            return "disposed";
        }
    }

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
        _Add(".Configure");
        if (_SourceKind is not null)
        {
            builder.AddSource(new SourceRegistration(_SourceKind, _Name, "Source of " + _Name, [], false, static _ => { },
                _Refuse));
        }
    }

    /// <inheritdoc/>
    public async ValueTask StartAsync(IPluginContext context, CancellationToken cancellationToken)
    {
        _Context = context;
        _Add(".Start");
        switch (_Start)
        {
            case StartBehavior.Throw:
                throw new InvalidOperationException("start boom");
            case StartBehavior.WaitForToken:
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                break;
            case StartBehavior.BlockThread:
                Thread.Sleep(TimeSpan.FromSeconds(30));
                break;
            case StartBehavior.ThrowingCallbackThenWait:
                cancellationToken.Register(static () => throw new InvalidOperationException("callback boom"));
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                break;
            case StartBehavior.NeverComplete:
                await new TaskCompletionSource().Task.ConfigureAwait(false);
                break;
            case StartBehavior.ThrowTimeoutException:
                throw new TimeoutException("start gave up");
            case StartBehavior.WaitForReleaseThenUseToken:
                await _ReleaseOk.Task.ConfigureAwait(false);
                _ = TokenUse.TrySetResult(_TokenState(cancellationToken));
                break;
            case StartBehavior.WaitForReleaseThenThrow:
                await _Release.Task.ConfigureAwait(false);
                break;
            default:
                context.Log.Info("started");
                break;
        }
    }

    /// <inheritdoc/>
    public async ValueTask StopAsync(CancellationToken cancellationToken)
    {
        _Add(".Stop");
        StoppingWasCancelledAtStop = _Context?.Stopping.IsCancellationRequested;
        switch (_Stop)
        {
            case StopBehavior.Throw:
                throw new InvalidOperationException("stop boom");
            case StopBehavior.BlockThread:
                Thread.Sleep(TimeSpan.FromSeconds(30));
                break;
            case StopBehavior.WaitForToken:
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                break;
            case StopBehavior.ThrowTimeoutException:
                throw new TimeoutException("stop gave up");
            case StopBehavior.WaitForReleaseThenThrow:
                await _Release.Task.ConfigureAwait(false);
                break;
            default:
                _Context?.Log.Info("stopped");
                break;
        }
    }

    #endregion

    #region Private helpers

    private void _Add(string suffix)
    {
        lock (_Calls)
        {
            _Calls.Add(_Name + suffix);
        }
    }

    private static bool _Refuse(SourceRequest request, [NotNullWhen(true)] out IFrameSource? source, [NotNullWhen(
        false)] out PluginError? error)
    {
        source = null;
        error = new PluginError(PluginErrorCode.Failed, "The lifecycle test source creates nothing.");
        return false;
    }

    #endregion
}
