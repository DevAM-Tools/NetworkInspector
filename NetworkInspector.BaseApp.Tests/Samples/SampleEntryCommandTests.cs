// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Samples;

/// <summary>The commands behind the tools of the Gallery's entry list: they run only on an entry target that exists,
/// answer done,
/// and the command log names the entry.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class SampleEntryCommandTests
{
    [Test]
    [Arguments("sample.entry.restart")]
    [Arguments("sample.entry.remove")]
    public async Task AnEntryCommandRunsOnAnExistingEntryAndTheLogNamesIt(string name)
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        CommandDefinition<NoParameters, Done> command = name == "sample.entry.restart"
            ? SampleEntryCommands.Restart
            : SampleEntryCommands.Remove;
        bool added = sample.Composition.Targets.TryAdd(new TargetInstanceId(SampleEntryCommands.Kind, "100000"),
            out string? problem);

        CommandResult<Done> result = await sample.Composition.Commands.RunAsync(command, new(), CommandOrigin.Ui,
            new CommandCallOptions("entry:100000"),
            CancellationToken.None);
        CommandLogEntry logged = sample.Composition.Commands.Log.Read().Last(entry => entry.Name == name);

        await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(result.IsOk).IsTrue();
        await Assert.That(logged.Target).IsEqualTo("entry:100000");
        await Assert.That(logged.Outcome).IsEqualTo(CommandOutcome.Ok);
    }

    [Test]
    public async Task AnEntryCommandOnAMissingEntryIsRefusedNamingTheTarget()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        CommandResult<Done> result = await sample.Composition.Commands.RunAsync(SampleEntryCommands.Restart, new(),
            CommandOrigin.Ui,
            new CommandCallOptions("entry:5"), CancellationToken.None);

        await Assert.That(result.IsOk).IsFalse();
        await Assert.That(result.Error.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(result.Error.Message).IsEqualTo("Target entry:5 does not exist.");
    }

    [Test]
    public async Task AnEntryCommandWithoutATargetIsRefused()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();

        CommandResult<Done> result = await sample.Composition.Commands.RunAsync(SampleEntryCommands.Remove, new(),
            CommandOrigin.Ui, new(),
            CancellationToken.None);

        await Assert.That(result.IsOk).IsFalse();
        await Assert.That(result.Error.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(result.Error.Message).IsEqualTo("sample.entry.remove needs a target of kind entry.");
        await Assert.That(result.Error.Parameter).IsEqualTo("target");
    }
}
