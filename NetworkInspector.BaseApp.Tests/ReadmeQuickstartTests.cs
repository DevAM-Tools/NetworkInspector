// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests;

/// <summary>The web package README quickstart, run in process.</summary>
/// <remarks>Sync: NetworkInspector.BaseApp/README.md § Quickstart shows the lines between the two markers below in its
/// <c>Program.Main</c>, with <c>args</c> in place of <c>arguments</c>; the README's last line runs the application with
/// <c>RunAsync()</c>, the test runs it with the in-process seams (free port, start notification) and passes the license
/// inventory
/// the build embeds in a real application. A change is made in both places together.</remarks>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class ReadmeQuickstartTests
{
    [Test, Property("Card", "TEST-DOC-README")]
    public async Task QuickstartServesTheShell()
    {
        using TempFolder folder = new();
        string[] arguments = ["--no-browser", "--settings-path", folder.Combine("settings")];

        // README quickstart begins
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(arguments,
            ApplicationIdentity.FromEntryAssembly("Empty.Application", "Empty Application", "EmptyApplication"));
        builder.Pages.Add<HelloPage>(new PageDeclaration("hello", LocalText.Fixed("Hello"), Icons.Home, MenuPlace.Application, 10,
            ReachableBeforeAcceptance: false, ParametersType: null, Owner: "Empty Application"));
        // README quickstart ends

        builder.Core.ApplicationInventory = static () =>
            typeof(SampleApplication).Assembly.GetManifestResourceStream(LicenseInventory.ResourceName);
        await using BaseApp app = builder.Build();
        TaskCompletionSource<RunningApp> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        HostSeams seams = new(TextWriter.Null, TextWriter.Null, TextReader.Null, new NoBrowser(), TimeProvider.System,
            OwnsProcess: false,
            PortOverride: 0, IPAddress.Loopback, running => started.TrySetResult(running));
        Task<int> run = Task.Run(() => app.RunAsync(seams, CancellationToken.None));
        RunningApp running = await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        string html;
        using (HttpClient client = new())
        {
            html = await client.GetStringAsync(running.IssueEntryAddress());
        }

        running.Stop.Request();
        int code = await run.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(html).Contains("ni-shell");
        await Assert.That(html).Contains("Empty Application");
        await Assert.That(code).IsEqualTo(ExitCodes.Done);
    }
}
