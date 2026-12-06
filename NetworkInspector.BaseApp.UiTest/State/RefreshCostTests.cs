// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.State;

/// <summary>Ten thousand changes per second render at most ten times per second per window, and a blocked window holds
/// back no other.</summary>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and two 3-second bursts.
[NotInParallel] // Measures render counts and one-second bounds.
public sealed class RefreshCostTests : JourneyTest
{
    [Test, Property("Card", "TEST-STATE-REFRESH-COST")]
    public async Task TenThousandChangesPerSecondRenderAtMostTenPerSecond()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();

        // Window A's socket passes through a route that can stop forwarding the server's frames.
        bool blocked = false;
        IPage a = await Context.NewPageAsync();
        await a.RouteWebSocketAsync("**/_blazor**", socket =>
        {
            IWebSocketRoute server = socket.ConnectToServer();
            socket.OnMessage(frame => _Forward(server, frame));
            server.OnMessage(frame =>
            {
                if (!Volatile.Read(ref blocked))
                {
                    _Forward(socket, frame);
                }
            });
        });
        await OpenInteractiveAsync(a, sample.Root.AbsoluteUri);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        ILocator panelA = a.Locator("[data-test=counter-panel]");
        ILocator panelB = Page.Locator("[data-test=counter-panel]");

        // Burst 1, both windows connected: at most 31 renders each (30 deliveries plus one trailing), the final value
        // within 1 s.
        long rendersA = await _RendersAsync(panelA);
        long rendersB = await _RendersAsync(panelB);
        using (JsonDocument done = await sample.PostCommandAsync("sample.counter.burst", "{\"perSecond\":10000,\"seconds\":3}"))
        {
            UiSample.ThrowUnlessOk(done);
            string final = done.RootElement.GetProperty("result").GetProperty("value").GetInt64().ToString(CultureInfo
                .InvariantCulture);
            await Assertions.Expect(a.Locator("[data-counter-value]")).ToHaveTextAsync(final, new() { Timeout = 1000 });
            await Assertions.Expect(Page.Locator("[data-counter-value]")).ToHaveTextAsync(final, new() { Timeout = 1000 });
        }

        long riseA = await _RendersAsync(panelA) - rendersA;
        long riseB = await _RendersAsync(panelB) - rendersB;

        // Burst 2 with window A blocked: window B advances at least once per second and lags the counter by less than
        // one second.
        Volatile.Write(ref blocked, true);
        Task<JsonDocument> burst = sample.PostCommandAsync("sample.counter.burst", "{\"perSecond\":10000,\"seconds\":3}");
        List<(long Shown, long Counter)> samples = [];
        for (int i = 0; i < 5; i++)
        {
            // Real time on purpose: the card samples window B once per 600 ms while the burst runs.
            await Task.Delay(600);
            long shown = long.Parse(await Page.Locator("[data-counter-value]").InnerTextAsync(), CultureInfo.InvariantCulture);
            long counter = await _CounterAsync(sample);
            samples.Add((shown, counter));
        }

        using JsonDocument second = await burst;

        await Assert.That(riseA).IsLessThanOrEqualTo(31).Because(Invariant($"A {riseA}, B {riseB}"));
        await Assert.That(riseB).IsLessThanOrEqualTo(31).Because(Invariant($"A {riseA}, B {riseB}"));
        await Assert.That(riseB).IsGreaterThan(0);
        for (int i = 1; i < samples.Count - 1; i++)
        {
            await Assert.That(samples[i].Shown).IsGreaterThan(samples[i - 1].Shown).Because(Invariant($"sample {i}"));
        }

        foreach ((long shown, long counter) in samples)
        {
            await Assert.That(counter - shown).IsLessThan(10_000).Because(Invariant($"{shown} of {counter}"));
        }
    }

    /// <summary>Forwards one frame as it came: text or binary.</summary>
    /// <param name="target">The other end.</param>
    /// <param name="frame">The frame.</param>
    private static void _Forward(IWebSocketRoute target, IWebSocketFrame frame)
    {
        if (frame.Binary is { } binary)
        {
            target.Send(binary);
            return;
        }

        target.Send(frame.Text ?? string.Empty);
    }

    /// <summary>The render count of a counter page.</summary>
    /// <param name="panel">The page's panel.</param>
    /// <returns>The count.</returns>
    private static async Task<long> _RendersAsync(ILocator panel) =>
        long.Parse((await panel.GetAttributeAsync("data-render-count"))!, CultureInfo.InvariantCulture);

    /// <summary>The counter value.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The value.</returns>
    private static async Task<long> _CounterAsync(UiSample sample)
    {
        using JsonDocument status = JsonDocument.Parse(await Shells.RunAsync(sample, "app.status"));
        return status.RootElement.GetProperty("fields").EnumerateArray().First(static field => field.GetProperty("name")
            .GetString() == "sampleCounter")
            .GetProperty("value").GetInt64();
    }
}
