// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Desktop.Tests;

/// <summary>The application's own origin: http on a loopback host and one port.</summary>
public sealed class LoopbackOriginTests
{
    [Test]
    public async Task FromRefusesHttps() =>
        await Assert.That(() => LoopbackOrigin.From(new Uri("https://127.0.0.1:5100/"))).Throws<ArgumentException>();

    [Test]
    public async Task FromRefusesNonLoopback() =>
        await Assert.That(() => LoopbackOrigin.From(new Uri("http://example.com:5100/"))).Throws<ArgumentException>();

    [Test]
    public async Task FromRefusesRelative() =>
        await Assert.That(() => LoopbackOrigin.From(new Uri("/start", UriKind.Relative))).Throws<ArgumentException>();

    [Test]
    public async Task SameOriginAcceptsBothLoopbackNames()
    {
        LoopbackOrigin origin = LoopbackOrigin.From(new Uri("http://127.0.0.1:5100/start?key=x"));

        await Assert.That(origin.IsSameOrigin(new Uri("http://127.0.0.1:5100/dashboard"))).IsTrue();
        await Assert.That(origin.IsSameOrigin(new Uri("http://LOCALHOST:5100/detached/3?host=desktop"))).IsTrue();
    }

    [Test]
    public async Task OtherPortIsForeign() =>
        await Assert.That(LoopbackOrigin.From(new Uri("http://127.0.0.1:5100/")).IsSameOrigin(new Uri("http://127.0.0.1:5101/"))).IsFalse();

    [Test]
    public async Task HttpsIsForeign() =>
        await Assert.That(LoopbackOrigin.From(new Uri("http://127.0.0.1:5100/")).IsSameOrigin(new Uri("https://127.0.0.1:5100/"))).IsFalse();

    [Test]
    public async Task DefaultMatchesNothing() => await Assert.That(default(LoopbackOrigin).IsSameOrigin(new Uri("http://127.0.0.1:0/")))
        .IsFalse();
}

/// <summary>Which addresses may leave the window for the default handler.</summary>
public sealed class ExternalAddressTests
{
    [Test]
    [Arguments("http://example.com/", true)]
    [Arguments("https://github.com/x", true)]
    [Arguments("mailto:someone@example.com", true)]
    [Arguments("file:///C:/Windows/notepad.exe", false)]
    [Arguments("javascript:alert(1)", false)]
    [Arguments("data:text/html,x", false)]
    [Arguments("ftp://example.com/", false)]
    [Arguments("ms-settings:privacy", false)]
    public async Task OnlyWebAndMailLeave(string address, bool allowed) =>
        await Assert.That(ExternalAddress.IsAllowed(new Uri(address))).IsEqualTo(allowed);

    [Test]
    public async Task RelativeIsRefused() => await Assert.That(ExternalAddress.IsAllowed(new Uri("/x", UriKind.Relative)))
        .IsFalse();
}

/// <summary>The strict page messages of the clipboard bridge.</summary>
public sealed class BridgeMessageTests
{
    [Test]
    public async Task ParsesWrite()
    {
        bool ok = BridgeMessage.TryParse("{\"op\":\"clipboard.write\",\"id\":7,\"text\":\"abc\"}", out BridgeMessage? message, out long id);

        await Assert.That(ok).IsTrue();
        await Assert.That(message!.Text).IsEqualTo("abc");
        await Assert.That(id).IsEqualTo(7);
    }

    [Test]
    public async Task ParsesRead()
    {
        bool ok = BridgeMessage.TryParse("{\"op\":\"clipboard.read\",\"id\":8}", out BridgeMessage? message, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(message!.Op).IsEqualTo(BridgeMessage.ReadOp);
    }

    [Test]
    public async Task NullBodyFails()
    {
        bool ok = BridgeMessage.TryParse(null, out _, out long id);

        await Assert.That(ok).IsFalse();
        await Assert.That(id).IsEqualTo(0);
    }

    [Test]
    public async Task MalformedJsonFails() => await Assert.That(BridgeMessage.TryParse("{\"op\":", out _, out _)).IsFalse();

    [Test]
    public async Task UnknownMemberFails() =>
        await Assert.That(BridgeMessage.TryParse("{\"op\":\"clipboard.read\",\"id\":8,\"extra\":1}", out _, out _)).IsFalse();

    [Test]
    public async Task UnknownOpFailsWithId()
    {
        bool ok = BridgeMessage.TryParse("{\"op\":\"file.read\",\"id\":9}", out _, out long id);

        await Assert.That(ok).IsFalse();
        await Assert.That(id).IsEqualTo(9);
    }

    [Test]
    public async Task ZeroIdFails() => await Assert.That(BridgeMessage.TryParse("{\"op\":\"clipboard.read\",\"id\":0}", out _, out _)).IsFalse();

    [Test]
    public async Task WriteWithoutTextFailsWithId()
    {
        bool ok = BridgeMessage.TryParse("{\"op\":\"clipboard.write\",\"id\":5}", out _, out long id);

        await Assert.That(ok).IsFalse();
        await Assert.That(id).IsEqualTo(5);
    }
}

/// <summary>Where the WebView keeps its data.</summary>
public sealed class DesktopDataFolderTests
{
    /// <summary>The identity of the tests.</summary>
    private static readonly ApplicationIdentity _Identity = new("Test.App", "Test Application", "TestApp", "1.0.0");

    [Test]
    public async Task FolderIsBelowDefaultLocation() =>
        await Assert.That(DesktopDataFolder.For(_Identity))
            .IsEqualTo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TestApp", "webview"));

    [Test]
    public async Task StoreIdIsStable() => await Assert.That(DesktopDataFolder.StoreIdFor(_Identity)).IsEqualTo(
        DesktopDataFolder.StoreIdFor(_Identity));

    [Test]
    public async Task StoreIdDiffersPerIdentity() =>
        await Assert.That(DesktopDataFolder.StoreIdFor(_Identity))
            .IsNotEqualTo(DesktopDataFolder.StoreIdFor(new ApplicationIdentity("Other.App", "Other", "OtherApp", "1.0.0")));
}

/// <summary>The start layout of the windows.</summary>
public sealed class ShellWindowLayoutTests
{
    [Test, Property("Card", "TEST-APP-DESKTOP-MAXIMIZED")]
    public async Task MainIsMaximizedFurtherIsNormal()
    {
        await Assert.That(ShellWindowLayout.For(true)).IsEqualTo(new ShellWindowLayout(WindowState.Maximized, 1280,
            720));
        await Assert.That(ShellWindowLayout.For(false)).IsEqualTo(new ShellWindowLayout(WindowState.Normal, 480, 640));
    }
}

/// <summary>The registration of the shell.</summary>
public sealed class DesktopExtensionsTests
{
    /// <summary>A builder of a throwaway application.</summary>
    /// <returns>The builder.</returns>
    private static BaseApplicationBuilder _Builder() =>
        BaseApplication.CreateBuilder(["--no-browser"], new ApplicationIdentity("Test.App", "Test Application", "TestApp", "1.0.0"));

    [Test]
    public async Task UseDesktopRegistersOneShell()
    {
        BaseApplicationBuilder builder = _Builder().UseDesktop();

        await Assert.That(builder.Services.Count(static descriptor => descriptor.ServiceType == typeof(IDesktopShell)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task SecondCallKeepsOneShell()
    {
        BaseApplicationBuilder builder = _Builder().UseDesktop().UseDesktop();

        await Assert.That(builder.Services.Count(static descriptor => descriptor.ServiceType == typeof(IDesktopShell)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task NullBuilderThrows() => await Assert.That(() => DesktopExtensions.UseDesktop(null!))
        .Throws<ArgumentNullException>();
}

/// <summary>The guards of the shell that need no window.</summary>
public sealed class DesktopShellGuardTests
{
    /// <summary>A shell of a throwaway identity.</summary>
    /// <returns>The shell.</returns>
    private static DesktopShell _Shell() => new(new ApplicationIdentity("Test.App", "Test Application", "TestApp", "1.0.0"),
        Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, null, new HeadlessDesktopPlatform());

    [Test]
    public async Task NullPlatformThrows() =>
        await Assert.That(() => new DesktopShell(new ApplicationIdentity("Test.App", "Test Application", "TestApp", "1.0.0"),
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, null, null!))
                .Throws<ArgumentNullException>();

    [Test]
    public async Task OpenWindowBeforeRunThrows() =>
        await Assert.That(() => _Shell().OpenWindow(new Uri("http://127.0.0.1:5100/"), "x", static () => { }))
            .Throws<InvalidOperationException>();

    [Test]
    public async Task OpenWindowNullArgumentsThrow()
    {
        DesktopShell shell = _Shell();

        await Assert.That(() => shell.OpenWindow(null!, "x", static () => { })).Throws<ArgumentNullException>();
        await Assert.That(() => shell.OpenWindow(new Uri("http://127.0.0.1:5100/"), "x", null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task TryCheckWebViewNamesRuntimeWhenMissing()
    {
        bool found = _Shell().TryCheckWebView(out string? missing);

        await Assert.That(found
            ? missing is null
            : missing is WebViewRuntime.WindowsRuntime or WebViewRuntime.MacRuntime or WebViewRuntime.LinuxRuntime)
            .IsTrue();
    }
}

/// <summary>An application's opener receives the external addresses the window allows, and never a refused
/// one.</summary>
public sealed class ExternalOpenerTests
{
    /// <summary>A shell of a throwaway identity with the opener.</summary>
    /// <param name="opener">The opener.</param>
    /// <returns>The shell.</returns>
    private static DesktopShell _Shell(IExternalOpener opener) => new(new ApplicationIdentity("Test.App", "Test Application", "TestApp", "1.0.0"),
        Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, opener, new HeadlessDesktopPlatform());

    [Test]
    public async Task AllowedAddressGoesToTheOpener()
    {
        RecordingOpener opener = new();
        _Shell(opener).OpenExternal(new Uri("https://example.org/page"));

        await Assert.That(opener.Opened.Select(static address => address.AbsoluteUri)).IsEquivalentTo(["https://example.org/page"]);
    }

    [Test]
    public async Task RefusedAddressNeverReachesTheOpener()
    {
        RecordingOpener opener = new();
        _Shell(opener).OpenExternal(new Uri("file:///C:/Windows/notepad.exe"));

        await Assert.That(opener.Opened).IsEmpty();
    }

    [Test]
    public async Task UseDesktopPassesTheRegisteredOpener()
    {
        RecordingOpener opener = new();
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["--no-browser"], new ApplicationIdentity("Test.App", "Test Application", "TestApp", "1.0.0"));
        builder.Services.AddSingleton<IExternalOpener>(opener);
        builder.UseDesktop();
        using ServiceProvider services = builder.Services.AddLogging().BuildServiceProvider();
        DesktopShell shell = (DesktopShell)services.GetRequiredService<IDesktopShell>();
        shell.OpenExternal(new Uri("mailto:someone@example.org"));

        await Assert.That(opener.Opened.Count).IsEqualTo(1);
    }
}
