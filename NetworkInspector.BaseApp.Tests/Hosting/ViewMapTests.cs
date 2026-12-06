// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The view maps a plugin's commit writes: all or none, never over an existing view.</summary>
public sealed class ViewMapTests
{
    [Test]
    public async Task APageMapRefusesATakenIdWithoutAnyChange()
    {
        WebPageMap pages = new();
        pages.Add("settings", typeof(string));

        InvalidOperationException? refused = null;
        try
        {
            pages.AddNew([new("plugin.one", typeof(int)), new("settings", typeof(int))]);
        }
        catch (InvalidOperationException exception)
        {
            refused = exception;
        }

        await Assert.That(refused?.Message).IsEqualTo("The page view settings exists already.");
        await Assert.That(pages.TryGet("settings", out Type? settings) ? settings : null).IsEqualTo(typeof(string));
        await Assert.That(pages.TryGet("plugin.one", out _)).IsFalse();
    }

    [Test]
    public async Task APageMapAddsNewIdsAndWithdrawsThem()
    {
        WebPageMap pages = new();

        pages.AddNew([new("plugin.one", typeof(int)), new("plugin.two", typeof(long))]);
        bool added = pages.TryGet("plugin.two", out _);
        pages.Remove(["plugin.one", "plugin.two"]);

        await Assert.That(added).IsTrue();
        await Assert.That(pages.TryGet("plugin.one", out _)).IsFalse();
        await Assert.That(pages.TryGet("plugin.two", out _)).IsFalse();
    }

    [Test]
    public async Task APopupMapRefusesATakenTypeIdWithoutAnyChange()
    {
        PopupViewMap popups = new();
        popups.AddRange([new("base.confirm", new PopupViewEntry(typeof(string), null))]);

        InvalidOperationException? refused = null;
        try
        {
            popups.AddNew([new("base.confirm", new PopupViewEntry(typeof(int), null))]);
        }
        catch (InvalidOperationException exception)
        {
            refused = exception;
        }

        await Assert.That(refused?.Message).IsEqualTo("The popup view base.confirm exists already.");
        await Assert.That(popups.TryGet("base.confirm", out PopupViewEntry? view)
            ? view.Component
            : null).IsEqualTo(typeof(string));
    }
}
