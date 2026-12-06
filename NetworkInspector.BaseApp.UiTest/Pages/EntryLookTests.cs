// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The entries of Plugins, Commands, Jobs, and Messages look like the mockup's cards at 1280 px and at 390 px:
/// each entry
/// has a rounded frame whose left edge is the stripe in its state's color, two entries stand a small gap apart, the
/// state words of
/// Jobs and Messages take one width, and the Jobs bar takes its width beside the main line. Saves a screenshot per page
/// and width
/// under <c>artifacts/ui-shots/</c> for a person's look.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process and headless Edge draws it; the screenshots go
/// to the
/// git-ignored artifacts folder.
/// Sync: Styles/lists.css § Entry list (the card: frame, --stripe, --radius-5, the row's --space-4 gap,
/// the state word widths --entry-state-jobs and --entry-state-messages, the Jobs bar width of the table's progress
/// column, 9.5rem in JobsPage), the hooks of
/// Lists/EntryList.razor (ni-entry, ni-entry-stripe, ni-entry-state, ni-entry-progress), and the page hooks
/// (*-page).</remarks>
[Category("Slow")] // Slow by design: a browser and an in-process sample.
public sealed class EntryLookTests : JourneyTest
{
    /// <summary>The look of the first two rendered entries as JSON: per entry the stripe's width, whether the stripe
    /// has the entry's
    /// tone color, the frame's top width and corner radius, the state word's width in rem; the gap between the two
    /// cards in px; the
    /// width of the first progress area in rem, or 0 for none.</summary>
    private const string _LookScript = """
        () => {
          const rem = parseFloat(getComputedStyle(document.documentElement).fontSize);
          const entries = [...document.querySelectorAll('.ni-list-row[data-state=ready] .ni-entry')].slice(0, 2);
          const look = entries.map((entry) => {
            const style = getComputedStyle(entry);
            const stripe = getComputedStyle(entry.querySelector('.ni-entry-stripe'));
            return {
              stripe: parseFloat(stripe.borderLeftWidth),
              toned: stripe.borderLeftColor === getComputedStyle(entry).getPropertyValue('--ni-entry-tone').trim()
                || stripe.borderLeftColor !== style.borderTopColor,
              frame: parseFloat(style.borderTopWidth),
              radius: parseFloat(style.borderTopRightRadius),
              state: entry.querySelector('.ni-entry-state').getBoundingClientRect().width / rem,
            };
          });
          const gap = entries.length === 2
            ? entries[1].getBoundingClientRect().top - entries[0].getBoundingClientRect().bottom
            : -1;
          const progress = document.querySelector('.ni-list-row[data-state=ready] .ni-entry-progress');
          return JSON.stringify({ look, gap, progress: progress ? progress.getBoundingClientRect().width / rem : 0 });
        }
        """;

    /// <summary>The JSON options of the script's answer (camel-case names).</summary>
    private static readonly JsonSerializerOptions _Json = new(JsonSerializerDefaults.Web);

    /// <summary>The look of one entry.</summary>
    /// <param name="Stripe">The stripe's width in px.</param>
    /// <param name="Toned">Whether the stripe's color differs from the frame's (the state's color).</param>
    /// <param name="Frame">The frame's top width in px.</param>
    /// <param name="Radius">The frame's top right radius in px.</param>
    /// <param name="State">The state word's width in rem.</param>
    private sealed record EntryLook(double Stripe, bool Toned, double Frame, double Radius, double State);

    /// <summary>The look of a page's first entries.</summary>
    /// <param name="Look">The first two entries.</param>
    /// <param name="Gap">The gap between them in px.</param>
    /// <param name="Progress">The first progress area's width in rem, or 0.</param>
    private sealed record PageLook(EntryLook[] Look, double Gap, double Progress);

    [Test]
    public async Task EntriesAreFramedCardsWithAToneEdgeAGapAndAlignedStateWords()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("AgentTestPlugin");
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", plugins.Set);
        await Shells.WaitSamplePluginStartedAsync(sample);
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Look warning\",\"type\":\"warning\",\"count\":3}");
        _ = await Shells.RunAsync(sample, "test.messages.raise", "{\"text\":\"Look error\"}");
        _ = await Shells.RunAsync(sample, "test.job.make", "{\"name\":\"Look running\",\"state\":\"percent:40\"}");
        _ = await Shells.RunAsync(sample, "test.job.make", "{\"name\":\"Look failed\",\"state\":\"failed:disk full\"}");
        using JsonDocument refused = await sample.PostCommandAsync("sample.counter.add", "{\"amount\":\"x\"}");

        List<string> problems = [];
        Dictionary<string, PageLook> wide = [];
        foreach ((int width, int height) in new[] { (1280, 900), (390, 844) })
        {
            await Page.SetViewportSizeAsync(width, height);
            foreach (string id in new[] { "plugins", "commands", "jobs", "messages" })
            {
                await ListPageJourneys.OpenAsync(Page, sample, id);
                await Assertions.Expect(Page.Locator(".ni-list-row[data-state=ready] .ni-entry").Nth(1)).ToBeVisibleAsync();
                PageLook look = JsonSerializer.Deserialize<PageLook>(await Page.EvaluateAsync<string>(_LookScript),
                    _Json)!; // Non-null: an object.
                await ShotAsync(Page, Invariant($"entries-{id}-{width}"));
                string where = Invariant($"{id} at {width} px");
                foreach (EntryLook entry in look.Look)
                {
                    if (Math.Abs(entry.Stripe - 3) > 0.5 || !entry.Toned || entry.Frame < 1 || entry.Radius < 4)
                    {
                        problems.Add(Invariant($"{where}: stripe {entry.Stripe}, toned {entry.Toned}, frame {entry.Frame}, radius {entry.Radius}"));
                    }
                }

                if (look.Look.Length != 2 || Math.Abs(look.Gap - 4) > 0.5)
                {
                    problems.Add(Invariant($"{where}: {look.Look.Length} entries, gap {look.Gap}"));
                }

                if (width == 1280)
                {
                    wide[id] = look;
                }
            }
        }

        await Assert.That(problems).IsEmpty().Because(string.Join('\n', problems));
        await Assert.That(wide["jobs"].Look.All(static entry => entry.State >= 5.5 - 0.01)).IsTrue().Because("Jobs state words take 5.5rem");
        await Assert.That(wide["jobs"].Look[0].State).IsEqualTo(wide["jobs"].Look[1].State).Within(0.01);
        await Assert.That(wide["messages"].Look.All(static entry => entry.State >= 4.5 - 0.01)).IsTrue().Because("Messages types take 4.5rem");
        await Assert.That(wide["messages"].Look[0].State).IsEqualTo(wide["messages"].Look[1].State).Within(0.01);
        await Assert.That(wide["jobs"].Progress).IsEqualTo(9.5).Within(0.01).Because("the Jobs bar takes 9.5rem beside the main line");
    }
}
