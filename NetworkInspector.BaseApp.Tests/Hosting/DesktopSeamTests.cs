// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>A desktop shell that records what it is asked and never shows a window.</summary>
/// <param name="hasWebView">The answer of <see cref="TryCheckWebView"/>.</param>
internal sealed class RecordingShell(bool hasWebView = true) : IDesktopShell
{
    /// <summary>The windows asked for: address, title, close callback.</summary>
    public List<(Uri Address, string Title, Action Closed)> Opened { get; } = [];

    /// <summary>How often <see cref="Run"/> ran.</summary>
    public int Runs { get; private set; }

    /// <inheritdoc/>
    public bool TryCheckWebView([System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? missing)
    {
        missing = hasWebView
            ? null
            : "Microsoft Edge WebView2 Runtime";
        return hasWebView;
    }

    /// <inheritdoc/>
    public int Run(Uri startAddress, Func<ValueTask<bool>> confirmClose, CancellationToken stop)
    {
        Runs++;
        return 0;
    }

    /// <inheritdoc/>
    public void OpenWindow(Uri address, string title, Action closed) => Opened.Add((address, title, closed));
}

/// <summary>The launcher of a detached widget in a desktop run.</summary>
public sealed class DetachLauncherDesktopTests
{
    /// <summary>English base texts.</summary>
    private sealed class FixedTexts : ITexts<BaseTexts>
    {
        /// <inheritdoc/>
        public BaseTexts Current { get; } = new();
    }

    /// <summary>A script runtime that fails every call (the desktop path must not call it).</summary>
    private sealed class FailingScript : IJSRuntime
    {
        /// <summary>The calls.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Calls++;
            throw new InvalidOperationException("No script in this test.");
        }

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken,
            object?[]? args)
        {
            Calls++;
            throw new InvalidOperationException("No script in this test.");
        }
    }

    /// <summary>A launcher of a desktop run with a recording shell.</summary>
    /// <param name="returnAnswer">The answer of the return command.</param>
    /// <param name="warnings">Collects the emitted Warnings.</param>
    /// <param name="shell">The shell.</param>
    /// <param name="script">The script runtime.</param>
    /// <returns>The launcher.</returns>
    private static DetachLauncher _Launcher(CommandErrorCode? returnAnswer, List<string> warnings, RecordingShell shell,
        FailingScript script)
    {
        DesktopHostState state = new();
        state.MarkDesktopRun(shell, new Uri("http://127.0.0.1:5100/start?key=x"));
        return new DetachLauncher(script, static _ => Task.CompletedTask, static _ => { }, new FixedTexts(), state,
            _ => Task.FromResult(returnAnswer), warnings.Add, "Sample Application");
    }

    [Test]
    public async Task DesktopRunOpensShellWindowNotBrowser()
    {
        RecordingShell shell = new();
        FailingScript script = new();
        bool opened = await _Launcher(null, [], shell, script).OpenAsync(new WidgetId(3), CancellationToken.None);

        await Assert.That(opened).IsTrue();
        await Assert.That(script.Calls).IsEqualTo(0);
        await Assert.That(shell.Opened.Single().Address.AbsoluteUri).IsEqualTo("http://127.0.0.1:5100/detached/3?host=desktop");
        await Assert.That(shell.Opened.Single().Title).IsEqualTo("Sample Application - widget 3");
    }

    [Test]
    public async Task WebRunKeepsBrowserPath()
    {
        FailingScript script = new();
        DetachLauncher launcher = new(script, static _ => Task.CompletedTask, static _ => { }, new FixedTexts(),
            new DesktopHostState(),
            static _ => Task.FromResult<CommandErrorCode?>(null), static _ => { }, "Sample Application");

        await Assert.That(async () => await launcher.OpenAsync(new WidgetId(3), CancellationToken.None))
            .Throws<InvalidOperationException>();
        await Assert.That(script.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task ClosedWindowReturnsWidget()
    {
        RecordingShell shell = new();
        List<string> warnings = [];
        TaskCompletionSource<WidgetId> returned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        DesktopHostState state = new();
        state.MarkDesktopRun(shell, new Uri("http://127.0.0.1:5100/"));
        DetachLauncher launcher = new(new FailingScript(), static _ => Task.CompletedTask, static _ => { },
            new FixedTexts(), state, widget =>
        {
            returned.TrySetResult(widget);
            return Task.FromResult<CommandErrorCode?>(null);
        }, warnings.Add, "Sample Application");
        _ = await launcher.OpenAsync(new WidgetId(5), CancellationToken.None);
        shell.Opened.Single().Closed();

        await Assert.That(await returned.Task.WaitAsync(TimeSpan.FromSeconds(5))).IsEqualTo(new WidgetId(5));
        await Assert.That(warnings).IsEmpty();
    }

    [Test]
    public async Task ClosedAfterReturnIsQuiet()
    {
        RecordingShell shell = new();
        List<string> warnings = [];
        _ = await _Launcher(CommandErrorCode.InvalidState, warnings, shell, new()).OpenAsync(new WidgetId(5),
            CancellationToken.None);
        shell.Opened.Single().Closed();

        // The return runs on the pool; a quiet answer leaves nothing to wait for, so give the pool a moment by awaiting
        // a yield loop.
        for (int i = 0; i < 20; i++)
        {
            await Task.Yield();
        }

        await Assert.That(warnings).IsEmpty();
    }

    [Test]
    public async Task OtherErrorEmitsOneWarning()
    {
        RecordingShell shell = new();
        List<string> warnings = [];
        TaskCompletionSource warned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        DesktopHostState state = new();
        state.MarkDesktopRun(shell, new Uri("http://127.0.0.1:5100/"));
        DetachLauncher launcher = new(new FailingScript(), static _ => Task.CompletedTask, static _ => { },
            new FixedTexts(), state,
            static _ => Task.FromResult<CommandErrorCode?>(CommandErrorCode.Failed), text =>
            {
                warnings.Add(text);
                warned.TrySetResult();
            }, "Sample Application");
        _ = await launcher.OpenAsync(new WidgetId(5), CancellationToken.None);
        shell.Opened.Single().Closed();
        await warned.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0]).Contains("Widget 5");
    }
}

/// <summary>The desktop host state, addresses, and document marker.</summary>
public sealed class DesktopSeamTests
{
    [Test]
    public async Task EmptyUntilMarked() => await Assert.That(new DesktopHostState().TryGet(out _, out _)).IsFalse();

    [Test]
    public async Task MarkedGivesShellAndRoot()
    {
        DesktopHostState state = new();
        RecordingShell shell = new();
        state.MarkDesktopRun(shell, new Uri("http://127.0.0.1:5100/start?key=x"));
        bool found = state.TryGet(out IDesktopShell? got, out Uri? root);

        await Assert.That(found).IsTrue();
        await Assert.That(got).IsSameReferenceAs(shell);
        await Assert.That(root!.AbsoluteUri).IsEqualTo("http://127.0.0.1:5100/");
    }

    [Test]
    public async Task StartAddsHostParameter()
    {
        await Assert.That(DesktopAddresses.Start(new Uri("http://127.0.0.1:5100/")).AbsoluteUri).IsEqualTo("http://127.0.0.1:5100/?host=desktop");
        await Assert.That(DesktopAddresses.Start(new Uri("http://127.0.0.1:5100/start?key=x")).AbsoluteUri)
            .IsEqualTo("http://127.0.0.1:5100/start?key=x&host=desktop");
    }

    [Test]
    public async Task PageRefusesDoubleSlash() =>
        await Assert.That(() => DesktopAddresses.Page(new Uri("http://127.0.0.1:5100/"), "//evil.example/x")).Throws<ArgumentException>();

    [Test]
    public async Task PageRefusesAbsolute()
    {
        await Assert.That(() => DesktopAddresses.Page(new Uri("http://127.0.0.1:5100/"), "https://evil.example/")).Throws<ArgumentException>();
        await Assert.That(() => DesktopAddresses.Page(new Uri("http://127.0.0.1:5100/"), "detached/1")).Throws<ArgumentException>();
    }

    [Test]
    public async Task QuerySetsCookie()
    {
        DefaultHttpContext context = new();
        context.Request.QueryString = new QueryString("?host=desktop");
        await new DesktopHostMarker(static _ => Task.CompletedTask).InvokeAsync(context);
        string cookie = context.Response.Headers.SetCookie.ToString();

        await Assert.That(cookie).Contains("ni-host=desktop");
        await Assert.That(cookie).Contains("httponly", StringComparison.OrdinalIgnoreCase);
        await Assert.That(cookie).Contains("samesite=strict", StringComparison.OrdinalIgnoreCase);
    }

    [Test]
    public async Task NoQueryNoCookie()
    {
        DefaultHttpContext context = new();
        await new DesktopHostMarker(static _ => Task.CompletedTask).InvokeAsync(context);

        await Assert.That(context.Response.Headers.SetCookie.Count).IsEqualTo(0);
        await Assert.That(DesktopHostMarker.IsDesktopDocument(context)).IsFalse();
    }

    [Test]
    public async Task CookieMakesDesktopDocument()
    {
        DefaultHttpContext context = new();
        context.Request.Headers.Cookie = "ni-host=desktop";

        await Assert.That(DesktopHostMarker.IsDesktopDocument(context)).IsTrue();
        await Assert.That(DesktopHostMarker.IsDesktopDocument(null)).IsFalse();
    }
}
