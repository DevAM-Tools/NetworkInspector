// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Pages;

/// <summary>The Welcome agent card lists the connected agent clients with surface, name, connected since, and last
/// request; it
/// follows connects and closes and says when no agent is connected.</summary>
/// <remarks>
/// Sync: the data-test hooks of NetworkInspector.BaseApp/Components/Pages/WelcomePage.razor (agent-card, agent-empty,
/// agent-row, agent-surface, agent-name, agent-since, agent-last).</remarks>
[Category("Slow")] // Slow by design: a browser, an in-process sample, and HTTP clients.
public sealed class AgentClientsWelcomeTests : JourneyTest
{
    [Test, Property("Card", "TEST-AGENT-CLIENTS-UI")]
    [NotInParallel] // Measures a one-second bound: tests beside it would stretch the measured time.
    public async Task CardListsConnectsAndClosesWithTheirFields()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.OpenFromRailAsync(Page, "welcome");
        ILocator card = Page.Locator("[data-test=agent-card]");
        ILocator rows = card.Locator("[data-test=agent-row]");
        ILocator empty = card.Locator("[data-test=agent-empty]");

        // The harness's own REST connection (start, license accept) is an agent too: closed, the card says no agent is
        // connected.
        sample.CloseConnections();
        await Assertions.Expect(empty).ToHaveTextAsync("No agent is connected.");
        await Assertions.Expect(rows).ToHaveCountAsync(0);

        // Two REST clients call app.status; the second states a name of 200 characters.
        string longName = "long-agent-" + new string('n', 189);
        HttpClient first = new(new SocketsHttpHandler()) { BaseAddress = sample.Root };
        HttpClient second = new(new SocketsHttpHandler()) { BaseAddress = sample.Root };
        try
        {
            first.DefaultRequestHeaders.UserAgent.ParseAdd("first-agent/1.0");
            _ = second.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", longName);
            _ = await first.GetStringAsync("api/status");
            _ = await second.GetStringAsync("api/status");
            await Assertions.Expect(rows).ToHaveCountAsync(2, new() { Timeout = 1_000 });
            string[] surfaces = [.. await rows.Locator("[data-test=agent-surface]").AllInnerTextsAsync()];
            string[] names = [.. await rows.Locator("[data-test=agent-name]").AllInnerTextsAsync()];
            string[] since = [.. await rows.Locator("[data-test=agent-since]").AllInnerTextsAsync()];
            string[] last = [.. await rows.Locator("[data-test=agent-last]").AllInnerTextsAsync()];
            bool emptyShown = await empty.IsVisibleAsync();

            // The long name is cut with an ellipsis; its tooltip shows the name the client list keeps.
            ILocator cut = rows.Nth(1).Locator("[data-test=agent-name]");
            bool isCut = await cut.EvaluateAsync<bool>(
                "e => e.scrollWidth > e.clientWidth && getComputedStyle(e).textOverflow === 'ellipsis'");
            await cut.HoverAsync();
            ILocator tip = Page.Locator("#ni-tip");
            await Assertions.Expect(tip).ToBeVisibleAsync();
            string tipText = await tip.InnerTextAsync();
            await Page.Mouse.MoveAsync(1, 1);

            // One closes: one row within one second; the other closes: the empty sentence again.
            first.Dispose();
            await Assertions.Expect(rows).ToHaveCountAsync(1, new() { Timeout = 1_000 });
            string remaining = await rows.Locator("[data-test=agent-name]").InnerTextAsync();
            second.Dispose();
            await Assertions.Expect(rows).ToHaveCountAsync(0, new() { Timeout = 1_000 });
            await Assertions.Expect(empty).ToBeVisibleAsync(new() { Timeout = 1_000 });

            await Assert.That(surfaces).IsEquivalentTo(["REST", "REST"]);
            await Assert.That(names[0]).IsEqualTo("first-agent/1.0");
            await Assert.That(longName).StartsWith(names[1]);
            await Assert.That(since.All(static text => Regex.IsMatch(text, @"\d{2}:\d{2}:\d{2}"))).IsTrue().Because(string.Join(" | ",
                since));
            await Assert.That(last.All(static text => Regex.IsMatch(text, @"\d{2}:\d{2}:\d{2}"))).IsTrue().Because(string.Join(" | ",
                last));
            await Assert.That(emptyShown).IsFalse();
            await Assert.That(isCut).IsTrue();
            await Assert.That(tipText).IsEqualTo(names[1]);
            await Assert.That(remaining).IsEqualTo(names[1]);
        }
        finally
        {
            first.Dispose();
            second.Dispose();
        }
    }

    [Test]
    public async Task CardShowsTwentyRowsThenNamesTheMoreAndTheUnlistedClients()
    {
        // 21 rows may be listed; 22 clients connect: 20 rows show, one line names the 21st, one line the unlisted 22nd.
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "agent.clientsListed=21");
        await Page.SetViewportSizeAsync(1280, 900);
        await OpenInteractiveAsync(Page, sample.Root.AbsoluteUri);
        await Shells.OpenFromRailAsync(Page, "welcome");
        sample.CloseConnections();
        ILocator card = Page.Locator("[data-test=agent-card]");
        await Assertions.Expect(card.Locator("[data-test=agent-empty]")).ToBeVisibleAsync();
        List<HttpClient> clients = [];
        try
        {
            for (int index = 0; index < 22; index++)
            {
                HttpClient client = new(new SocketsHttpHandler()) { BaseAddress = sample.Root };
                clients.Add(client);
                client.DefaultRequestHeaders.UserAgent.ParseAdd(Invariant($"client-{index:D2}/1.0"));
                _ = await client.GetStringAsync("api/status");
            }

            await Assertions.Expect(card.Locator("[data-test=agent-unlisted]")).ToHaveTextAsync(
                "1 more connected agent is not listed (agent.clientsListed)");
            await Assertions.Expect(card.Locator("[data-test=agent-more]")).ToHaveTextAsync("and 1 more; agents.list lists all");
            int rows = await card.Locator("[data-test=agent-row]").CountAsync();
            string firstName = await card.Locator("[data-test=agent-name]").First.InnerTextAsync();
            string firstRequests = await card.Locator("[data-test=agent-requests]").First.InnerTextAsync();
            int empty = await card.Locator("[data-test=agent-empty]").CountAsync();

            await Assert.That(rows).IsEqualTo(20);
            await Assert.That(firstName).IsEqualTo("client-00/1.0");
            await Assert.That(firstRequests).IsEqualTo("1 request");
            await Assert.That(empty).IsEqualTo(0);
        }
        finally
        {
            foreach (HttpClient client in clients)
            {
                client.Dispose();
            }
        }
    }
}
