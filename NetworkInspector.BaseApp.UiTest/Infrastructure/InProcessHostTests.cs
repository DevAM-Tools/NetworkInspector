// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Infrastructure;

/// <summary>The sample hosted in the test process serves the same UI as its process: the shell, the framework script,
/// the sample's
/// scoped styles, and a restart on the same port.</summary>
public sealed class InProcessHostTests : JourneyTest
{
    [Test]
    public async Task ShellBecomesInteractive()
    {
        await using UiSample sample = await UiSample.StartAsync();
        await sample.AcceptLicensesAsync();

        await OpenInteractiveAsync(Page, sample.Address.AbsoluteUri);

        await Assertions.Expect(Page.Locator(InteractiveShell)).ToBeVisibleAsync();
    }

    [Test]
    public async Task FrameworkScriptIsServed()
    {
        await using UiSample sample = await UiSample.StartAsync();

        using HttpResponseMessage response = await sample.Http.GetAsync(new Uri("_framework/blazor.web.js", UriKind.Relative));

        await Assert.That((int)response.StatusCode).IsEqualTo(200);
    }

    [Test]
    public async Task SampleScopedStylesApply()
    {
        await using UiSample sample = await UiSample.StartAsync();
        await sample.AcceptLicensesAsync();
        await OpenInteractiveAsync(Page, sample.Address.AbsoluteUri);

        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri + "lists");

        // ListsPage.razor.css lays the page out as a flex column; without the sample's scoped bundle it stays a block.
        await Assertions.Expect(Page.Locator("[data-test=lists-page]")).ToHaveCSSAsync("display", "flex");
    }

    [Test]
    public async Task RestartKeepsThePort()
    {
        UiSample first = await UiSample.StartAsync();
        await first.AcceptLicensesAsync();
        Uri root = first.Root;

        await using UiSample second = await first.RestartAsync();
        await first.DisposeAsync();

        await Assert.That(second.Root).IsEqualTo(root);
        await Assert.That(await first.Run).IsEqualTo(0);
    }

    [Test]
    public async Task AWindowConnectedAtTheEndClosesBeforeTheRunEnds()
    {
        // A window still connected when the run ends must end while the host's services exist: kept for a reconnect,
        // its end would
        // run minutes later against disposed services and fail on a task nothing awaits, an Error in every run of this
        // process.
        EndedCircuits ended = new();
        UiSample sample = await UiSample.StartAsync(builder =>
            builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler>(_ => ended));
        int beforeTheEnd;
        await using (sample)
        {
            await sample.AcceptLicensesAsync();
            await OpenInteractiveAsync(Page, sample.Address.AbsoluteUri);
            beforeTheEnd = ended.Count;
        }

        await Assert.That(beforeTheEnd).IsEqualTo(0);
        await Assert.That(ended.Count).IsEqualTo(1);
    }

    /// <summary>Counts the circuits of one run that ended (closed). Thread-safe: one interlocked counter; one instance
    /// serves every
    /// circuit of the run.</summary>
    private sealed class EndedCircuits : Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler
    {
        /// <summary>The count.</summary>
        private int _Count;

        /// <summary>The circuits that ended so far.</summary>
        public int Count => Volatile.Read(ref _Count);

        /// <inheritdoc/>
        public override Task OnCircuitClosedAsync(Microsoft.AspNetCore.Components.Server.Circuits.Circuit circuit,
            CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _Count);
            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task WebModeAsksTheBrowserForThePrintedAddress()
    {
        await using UiSample sample = await UiSample.StartAsync();

        await Assert.That(sample.BrowserAddress).IsEqualTo(sample.Address);
    }
}
