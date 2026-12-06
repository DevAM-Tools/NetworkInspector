// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Lists;

/// <summary>In-page probes of the timing journeys: every acknowledgement's latency and a per-frame check that the rows
/// cover each
/// list's view without gap or overlap.</summary>
/// <remarks>Installed with <c>AddInitScriptAsync</c> before the page loads, so nothing is missed. The probes read the
/// DOM only.
/// Sync: the <c>ni-list-ack</c> event and the class names of <c>VirtualList.razor.js</c> and
/// <c>VirtualList.razor</c>.
/// </remarks>
internal static class ListProbes
{
    /// <summary>The probe script: <c>window.__niAcks</c> (latency, kind) and <c>window.__niFrames</c> (frames, bad
    /// frames, first bad).</summary>
    internal const string Script = """
        (() => {
          window.__niAcks = [];
          window.__niFrames = { frames: 0, bad: 0, first: '' };
          document.addEventListener('ni-list-ack', (event) => window.__niAcks.push(event.detail), true);
          const frame = () => {
            for (const list of document.querySelectorAll('.ni-list')) {
              const view = list.querySelector('.ni-list-viewport');
              const rows = [...list.querySelectorAll('.ni-list-window > .ni-list-row')];
              if (!view || rows.length === 0) {
                continue;
              }

              const box = view.getBoundingClientRect();
              if (box.height <= 0) {
                continue;
              }

              window.__niFrames.frames++;
              const tops = rows.map((row) => row.getBoundingClientRect());
              let problem = '';
              if (tops[0].top > box.top + 0.5) {
                problem = `top ${tops[0].top} > ${box.top}`;
              }

              const lastRow = rows[rows.length - 1];
              const atEnd = Number(lastRow.dataset.index) === Number(list.dataset.count) - 1;
              if (!problem && !atEnd && tops[tops.length - 1].bottom < box.bottom - 0.5) {
                problem = `bottom ${tops[tops.length - 1].bottom} < ${box.bottom}`;
              }

              for (let i = 1; i < tops.length && !problem; i++) {
                if (Math.abs(tops[i].top - tops[i - 1].bottom) > 0.5) {
                  problem = `gap at ${rows[i].dataset.index}`;
                }
              }

              if (problem) {
                window.__niFrames.bad++;
                window.__niFrames.first ||= problem;
              }
            }

            requestAnimationFrame(frame);
          };
          requestAnimationFrame(frame);
        })();
        """;

    /// <summary>The acknowledgement latencies so far (ms) and the slowest.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The count and the slowest latency.</returns>
    internal static async Task<(int Count, double Slowest)> AcksAsync(IPage page)
    {
        double[] latencies = await page.EvaluateAsync<double[]>("() => window.__niAcks.map((ack) => ack.latency)");
        return (latencies.Length, latencies.Length == 0 ? 0 : latencies.Max());
    }

    /// <summary>The frames checked, the bad frames, and the first problem.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The frame counts.</returns>
    internal static async Task<(int Frames, int Bad, string First)> FramesAsync(IPage page)
    {
        JsonElement frames = await page.EvaluateAsync<JsonElement>("() => window.__niFrames");
        return (frames.GetProperty("frames").GetInt32(), frames.GetProperty("bad").GetInt32(), frames.GetProperty("first").GetString()
            ?? string.Empty);
    }

    /// <summary>Forgets the acknowledgements and frames so far (after the setup).</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    internal static async Task ResetAsync(IPage page) =>
        _ = await page.EvaluateAsync("() => { window.__niAcks.length = 0; window.__niFrames = { frames: 0, bad: 0, first: '' }; }");

    /// <summary>Turns the wheel over a list in 50 ms steps (20 events per second).</summary>
    /// <param name="page">The page.</param>
    /// <param name="list">The list.</param>
    /// <param name="events">The wheel events.</param>
    /// <param name="deltaY">The step of each event.</param>
    /// <returns>A task.</returns>
    internal static async Task WheelAsync(IPage page, ILocator list, int events, float deltaY)
    {
        LocatorBoundingBoxResult box = (await list.BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        for (int i = 0; i < events; i++)
        {
            await page.Mouse.WheelAsync(0, deltaY);

            // Real-time pacing the card demands: 20 wheel events per second.
            await Task.Delay(50);
        }
    }
}
