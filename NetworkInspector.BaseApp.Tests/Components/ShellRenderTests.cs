// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The server-rendered document: one owner of <c>&lt;title&gt;</c>.</summary>
public sealed class ShellRenderTests
{
    [Test]
    [Category("Slow")] // Slow by design: starts the web host in process.
    public async Task TitleIsTheDisplayName()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        string html = await sample.Http.GetStringAsync(new Uri("/", UriKind.Relative));

        await Assert.That(html.Split("<title").Length - 1).IsEqualTo(1);
        await Assert.That(html).Contains("<title>Sample Application</title>");
    }
}
