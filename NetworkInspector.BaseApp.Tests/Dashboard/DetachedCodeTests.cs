// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Dashboard;

/// <summary>The one decision of the detached page.</summary>
public sealed class DetachedPageModelTests
{
    /// <summary>A column with a placement.</summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The column.</returns>
    private static DashboardColumn _Column(WidgetPlacement placement) => new(new WidgetId(1), "t.one", 1, placement, "{}");

    [Test]
    public async Task GateClosedShowsGate() =>
        await Assert.That(DetachedPageModel.Decide(false, _Column(WidgetPlacement.Detached))).IsEqualTo(DetachedMode
            .Gate);

    [Test]
    public async Task MissingColumnShowsGone() => await Assert.That(DetachedPageModel.Decide(true, null)).IsEqualTo(
        DetachedMode.Gone);

    [Test]
    public async Task DockedShowsNotice() =>
        await Assert.That(DetachedPageModel.Decide(true, _Column(WidgetPlacement.Docked))).IsEqualTo(DetachedMode
            .Docked);

    [Test]
    public async Task DetachedShowsWidget() =>
        await Assert.That(DetachedPageModel.Decide(true, _Column(WidgetPlacement.Detached))).IsEqualTo(DetachedMode
            .Shown);
}

/// <summary>The process-wide window counts: the last release returns the widget; reloads and the person's Return stay
/// quiet.</summary>
public sealed class DetachedWindowsTests
{
    /// <summary>The widget of the tests.</summary>
    private static readonly WidgetId _Widget = new(7);

    [Test]
    public async Task LastReleaseReturnsWidget()
    {
        ConcurrentQueue<WidgetId> returned = new();
        DetachedWindows windows = new(widget => { returned.Enqueue(widget); return Task.FromResult<CommandErrorCode?>(
            null); }, new Lists.RecordingLogger());
        windows.Attach(_Widget);
        await windows.ReleaseAsync(_Widget, returnAtZero: true);

        await Assert.That(returned).IsEquivalentTo(new[] { _Widget });
        await Assert.That(windows.CountOf(_Widget)).IsEqualTo(0);
    }

    [Test]
    public async Task ReleaseWithOtherWindowOpenKeepsDetached()
    {
        int returns = 0;
        DetachedWindows windows = new(_ => { returns++; return Task.FromResult<CommandErrorCode?>(null); },
            new Lists.RecordingLogger());
        windows.Attach(_Widget);
        windows.Attach(_Widget);
        await windows.ReleaseAsync(_Widget, returnAtZero: true);

        await Assert.That(returns).IsEqualTo(0);
        await Assert.That(windows.CountOf(_Widget)).IsEqualTo(1);
    }

    [Test]
    public async Task ReleaseAfterReturnByPersonIsQuiet()
    {
        Lists.RecordingLogger logger = new();
        DetachedWindows windows = new(_ => Task.FromResult<CommandErrorCode?>(CommandErrorCode.InvalidState), logger);
        windows.Attach(_Widget);
        await windows.ReleaseAsync(_Widget, returnAtZero: true);

        await Assert.That(logger.Entries).IsEmpty();
    }

    [Test]
    public async Task UnexpectedReturnErrorIsLogged()
    {
        Lists.RecordingLogger logger = new();
        DetachedWindows windows = new(_ => Task.FromResult<CommandErrorCode?>(CommandErrorCode.Failed), logger);
        windows.Attach(_Widget);
        await windows.ReleaseAsync(_Widget, returnAtZero: true);

        await Assert.That(logger.Entries.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ReleaseWithoutReturnAtZeroRunsNoCommand()
    {
        int returns = 0;
        DetachedWindows windows = new(_ => { returns++; return Task.FromResult<CommandErrorCode?>(null); },
            new Lists.RecordingLogger());
        windows.Attach(_Widget);
        await windows.ReleaseAsync(_Widget, returnAtZero: false);
        await windows.ReleaseAsync(_Widget, returnAtZero: true);

        await Assert.That(returns).IsEqualTo(0);
    }

    [Test]
    public async Task ConcurrentAttachAndReleaseKeepCountExact()
    {
        int returns = 0;
        DetachedWindows windows = new(_ =>
        {
            Interlocked.Increment(ref returns);
            return Task.FromResult<CommandErrorCode?>(null);
        }, new Lists.RecordingLogger());

        // One window stays open the whole time, so no pair ever reaches zero.
        windows.Attach(_Widget);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            for (int i = 0; i < 10_000; i++)
            {
                windows.Attach(_Widget);
                await windows.ReleaseAsync(_Widget, returnAtZero: true);
            }
        })));

        await Assert.That(windows.CountOf(_Widget)).IsEqualTo(1);
        await Assert.That(returns).IsEqualTo(0);
    }
}

/// <summary>The launcher of a detached window.</summary>
public sealed class DetachLauncherTests
{
    [Test]
    public async Task BlockedWindowReturnsWidgetAndShowsToast()
    {
        List<WidgetId> returned = [];
        List<string> warnings = [];
        DetachLauncher launcher = new(new AnsweringScript(false), widget => { returned.Add(widget); return Task
            .CompletedTask; }, warnings.Add,
            new FixedTexts(), new DesktopHostState(), static _ => Task.FromResult<CommandErrorCode?>(null), static _ =>
                { }, "Test");
        bool opened = await launcher.OpenAsync(new WidgetId(3), CancellationToken.None);

        await Assert.That(opened).IsFalse();
        await Assert.That(returned).IsEquivalentTo(new[] { new WidgetId(3) });
        await Assert.That(warnings).IsEquivalentTo(new[] { new BaseTexts().WindowBlocked });
    }

    [Test]
    public async Task OpenedWindowKeepsTheWidgetDetached()
    {
        List<WidgetId> returned = [];
        DetachLauncher launcher = new(new AnsweringScript(true), widget => { returned.Add(widget); return Task
            .CompletedTask; }, static _ => { },
            new FixedTexts(), new DesktopHostState(), static _ => Task.FromResult<CommandErrorCode?>(null), static _ =>
                { }, "Test");
        bool opened = await launcher.OpenAsync(new WidgetId(3), CancellationToken.None);

        await Assert.That(opened).IsTrue();
        await Assert.That(returned).IsEmpty();
    }

    /// <summary>English base texts.</summary>
    private sealed class FixedTexts : ITexts<BaseTexts>
    {
        /// <inheritdoc/>
        public BaseTexts Current { get; } = new();
    }

    /// <summary>A script runtime whose module import answers a module that answers <c>openDetached</c> with a fixed
    /// result.</summary>
    /// <param name="opened">The answer of <c>openDetached</c>.</param>
    private sealed class AnsweringScript(bool opened) : IJSRuntime, IJSObjectReference
    {
        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => _Answer<TValue>(identifier);

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken,
            object?[]? args) =>
            _Answer<TValue>(identifier);

        /// <inheritdoc/>
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        /// <summary>The module for <c>import</c>, the fixed result for <c>openDetached</c>.</summary>
        /// <typeparam name="TValue">The answer type.</typeparam>
        /// <param name="identifier">The call.</param>
        /// <returns>The answer.</returns>
        private ValueTask<TValue> _Answer<TValue>(string identifier) => identifier == "import"
            ? ValueTask.FromResult((TValue)(object)this)
            : ValueTask.FromResult((TValue)(object)opened);
    }
}

/// <summary>The page host's comparison of parameter texts (a normalized shared page keeps the shown page).</summary>
public sealed class PageParametersTests
{
    [Test]
    public async Task NullMembersAndMissingParametersAreTheSame()
    {
        await Assert.That(PageHost.SameParameters("{\"tab\":\"profile\"}", "{\"tab\":\"profile\",\"search\":null}")).IsTrue();
        await Assert.That(PageHost.SameParameters(null, "{\"tab\":null,\"search\":null}")).IsTrue();
        await Assert.That(PageHost.SameParameters(null, null)).IsTrue();
    }

    [Test]
    public async Task DifferentValuesOrNoObjectDiffer()
    {
        await Assert.That(PageHost.SameParameters("{\"tab\":\"profile\"}", "{\"tab\":\"application\"}")).IsFalse();
        await Assert.That(PageHost.SameParameters("{\"tab\":\"profile\"}", "[1]")).IsFalse();
        await Assert.That(PageHost.SameParameters("{\"tab\":\"profile\"}", "{")).IsFalse();
    }
}
