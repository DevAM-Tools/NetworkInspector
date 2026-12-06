// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The alias <c>licenses</c> on the web side: the address the page host reads, the first HTML of
/// <c>/licenses</c>, and
/// <c>ui.navigate</c> over REST, each landing on About at its licenses part.</summary>
public sealed class PageAliasCodeTests
{
    [Test]
    public async Task TheLicensesAddressReadsAsAboutAtItsLicensesPart()
    {
        bool ok = PageHost.TryResolveAddress("licenses", string.Empty, out string? address, out string query,
            out string? problem);
        bool json = PageQuery.TryToJson("about", typeof(AboutPageParameters), query, out string? parameters, out _);
        _ = PageRegistry.TryResolveAlias(BasePages.LicensesId, out PageRef? alias);

        await Assert.That(ok).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(address).IsEqualTo("about");
        await Assert.That(query).IsEqualTo("?part=licenses");
        await Assert.That(json).IsTrue();
        await Assert.That(parameters).IsEqualTo(alias?.ParametersJson).Because("the address and ui.navigate resolve the alias to the same part");
    }

    [Test]
    public async Task TheLicensesAddressWithAQueryIsRefusedAsAPageWithoutParameters()
    {
        bool ok = PageHost.TryResolveAddress("licenses", "?part=licenses", out string? address, out string query, out string? problem);

        await Assert.That(ok).IsFalse();
        await Assert.That(problem).IsEqualTo("Page licenses: query parameter part=licenses is not valid.");
        await Assert.That(address).IsEqualTo("licenses");
        await Assert.That(query).IsEqualTo("?part=licenses");
    }

    [Test]
    [Arguments(null, "")]
    [Arguments("counter", "?instance=2")]
    [Arguments("about", "?part=licenses")]
    [Arguments("Licenses", "")]
    public async Task EveryOtherAddressStaysAsItIs(string? given, string givenQuery)
    {
        bool ok = PageHost.TryResolveAddress(given, givenQuery, out string? address, out string query,
            out string? problem);

        await Assert.That(ok).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(address).IsEqualTo(given);
        await Assert.That(query).IsEqualTo(givenQuery);
    }

    [Test]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task TheFirstHtmlOfLicensesShowsAboutWithItsLicensesPartAndRestNavigateLandsThere()
    {
        // Accepted first: before acceptance the shell renders no page, only the license popup.
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        PageRef before = sample.Composition.Pages.OpenPage.Value;

        // The first HTML of the address already shows About with the licenses part.
        string html = await sample.Http.GetStringAsync(new Uri("/licenses", UriKind.Relative));
        PageRef afterHtml = sample.Composition.Pages.OpenPage.Value;
        (int status, JsonDocument body) = await sample.PostCommandAsync("ui.navigate", "{\"page\":\"licenses\"}");
        using JsonDocument answer = body;

        await Assert.That(html).Contains("data-page=\"about\"");
        await Assert.That(html).Contains("id=\"licenses\"");
        await Assert.That(html).Contains("data-test=\"license-entry\"");
        await Assert.That(afterHtml).IsEqualTo(before).Because("the first HTML changes no shared state; the interactive start navigates");
        await Assert.That(status).IsEqualTo(200);
        await Assert.That(answer.RootElement.GetProperty("result").GetProperty("id").GetString()).IsEqualTo("about");
        await Assert.That(sample.Composition.Pages.OpenPage.Value).IsEqualTo(new PageRef("about", "{\"part\":\"licenses\"}"));
    }
}
