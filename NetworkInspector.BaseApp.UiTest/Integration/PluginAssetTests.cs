// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.UiTest.Integration;

/// <summary>A plugin's static files are refused before acceptance and served after it.</summary>
[Category("Slow")] // Slow by design: an in-process sample with a plugin.
public sealed class PluginAssetTests
{
    [Test, Property("Card", "TEST-PLUGIN-NO-EARLY-FILES")]
    public async Task MarkerScriptRefusedBeforeAccept()
    {
        TestPluginCopy plugins = UiSample.CopyTestPlugins("Marker");
        byte[] file = await File.ReadAllBytesAsync(Path.Combine(plugins.Folders["Marker"], "wwwroot", "marker.js"));
        await using UiSample sample = await UiSample.StartAsync("--set", plugins.Set);
        Uri asset = new("/_plugins/testplugins.marker/marker.js", UriKind.Relative);

        using HttpResponseMessage before = await sample.Http.GetAsync(asset);
        using JsonDocument body = JsonDocument.Parse(await before.Content.ReadAsStringAsync());
        await sample.AcceptLicensesAsync();
        await Shells.WaitSettledAsync(sample);
        using HttpResponseMessage after = await sample.Http.GetAsync(asset);
        byte[] served = await after.Content.ReadAsByteArrayAsync();
        using HttpResponseMessage traversal = await sample.Http.GetAsync(new Uri("/_plugins/testplugins.marker/..%2F..%2Fsample.dll", UriKind.Relative));
        using HttpResponseMessage unknown = await sample.Http.GetAsync(new Uri("/_plugins/nope/marker.js", UriKind.Relative));

        await Assert.That(before.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
        await Assert.That(body.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(body.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("LicenseNotAccepted");
        await Assert.That(after.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(served).IsEquivalentTo(file);
        await Assert.That(traversal.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }
}
