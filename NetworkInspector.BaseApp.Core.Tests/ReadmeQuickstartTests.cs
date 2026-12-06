// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests;

/// <summary>The quickstart of the package README, run as a test so that the documented code cannot go stale.</summary>
/// <remarks>Sync: NetworkInspector.BaseApp.Core/README.md § Quickstart shows the lines between the two markers of
/// <see cref="ComposeTheCoreAndRunACommand"/> and the two records; the README writes to the console and returns the
/// exit code,
/// the test writes to a <see cref="StringWriter"/>, and it passes the license inventory that an application embeds at
/// build
/// (<c>ApplicationInventory</c>). A change is made in both.</remarks>
[Category("Slow")] // Slow by design: composes the core with a settings folder and a log file.
internal sealed class ReadmeQuickstartTests
{
    [Test, Property("Card", "TEST-DOC-README")]
    public async Task ComposeTheCoreAndRunACommand()
    {
        using TempFolder folder = new();
        string settingsPath = folder.Path;
        StringWriter output = new();

        // README quickstart begins
        ApplicationIdentity identity = new("Sample.App", "Sample Application", "SampleApp", "1.0.0");
        CoreBuilder builder = new(new CoreOptions(identity, StartMode.NoUi, settingsPath, Profile: null,
            RunOverrides: [],
            AcceptLicensesHash: null)) { ApplicationInventory = TestInventory.Stream };
        CommandDefinition<GreetParameters, GreetResult> greet = new("sample.greet", "Greets someone.", CommandKind.Read,
            reachableBeforeAcceptance: true);
        builder.Commands.Add(greet, static (parameters, _) =>
            ValueTask.FromResult(CommandResult.Ok(new GreetResult(Invariant($"Hello, {parameters.Name}")))), "Sample Application");

        CoreStartResult start = await builder.BuildAsync(CancellationToken.None);
        if (start.Composition is null)
        {
            output.WriteLine(start
                .Problem);   // the README returns start.ExitCode here: 1 invalid identity or folder, 2 a refused --set
        }
        else
        {
            await using CoreComposition core = start.Composition;
            CommandResult<GreetResult> answer = await core.Commands.RunAsync(greet, new GreetParameters("Ada"),
                CommandOrigin.Cli, new(),
                CancellationToken.None);
            output.WriteLine(answer.IsOk ? answer.Value!.Text : answer.Error.Message);
        }

        // README quickstart ends
        await Assert.That(output.ToString()).IsEqualTo("Hello, Ada" + Environment.NewLine);
    }

    /// <summary>The parameters of <c>sample.greet</c>.</summary>
    /// <param name="Name">Whom to greet.</param>
    public sealed record GreetParameters(string Name);

    /// <summary>The answer of <c>sample.greet</c>.</summary>
    /// <param name="Text">The greeting.</param>
    public sealed record GreetResult(string Text);
}
