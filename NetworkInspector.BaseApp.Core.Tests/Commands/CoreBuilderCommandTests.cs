// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The start checks every command declaration once.</summary>
[Category("Slow")] // Slow by design: composes the core with a settings folder and a log file.
internal sealed class CoreBuilderCommandTests
{
    /// <summary>A valid identity.</summary>
    private static readonly ApplicationIdentity _Identity = new("Sample.App", "Sample Application", "SampleApp", "1.4.0");

    [Test, Property("Card", "TEST-CMD-DEFINITION-NO-DRYRUN")]
    public async Task DestructiveWithoutDryRunRefusesStart()
    {
        using TempFolder folder = new();
        CoreBuilder builder = new(new CoreOptions(_Identity, StartMode.NoUi, folder.Path, null, [], null))
        {
            Time = new ManualTimeProvider(),
            ApplicationInventory = TestInventory.Stream,
        };
        builder.Commands.Add(TestCommands.Purge, static (_, _) => ValueTask.FromResult(CommandResult.Ok<Done>(new())),
            "Test Owner");

        CoreStartResult result = await builder.BuildAsync(CancellationToken.None);

        await Assert.That(result.Composition).IsNull();
        await Assert.That(result.ExitCode).IsEqualTo(1);
        await Assert.That(result.Problem).IsEqualTo(
            "The destructive command test.items.purge offers no dry run; declare supportsDryRun and handle CommandContext.DryRun.");
    }

    [Test]
    public async Task ValidCommandsFreezeAndListInTheCatalog()
    {
        using TempFolder folder = new();
        CoreBuilder builder = new(new CoreOptions(_Identity, StartMode.NoUi, folder.Path, null, [], null))
        {
            Time = new ManualTimeProvider(),
            ApplicationInventory = TestInventory.Stream,
        };
        TestCommands commands = new();
        commands.RegisterBase(builder.Commands);

        CoreStartResult result = await builder.BuildAsync(CancellationToken.None);
        await using CoreComposition composition = Expect.NotNull(result.Composition);

        await Assert.That(builder.Commands.Catalog.TryGet("sample.counter.add", out CommandDescriptor? descriptor)).IsTrue();
        await Assert.That(Expect.NotNull(descriptor).Owner).IsEqualTo("Test Owner");
        await Assert.That(() => builder.Commands.Add(TestCommands.Purge, static (_, _) => ValueTask.FromResult(
            CommandResult.Ok<Done>(new())), "Late"))
            .Throws<InvalidOperationException>();
    }
}
