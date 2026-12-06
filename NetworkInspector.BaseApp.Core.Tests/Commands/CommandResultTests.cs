// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The command answer and its factories.</summary>
internal sealed class CommandResultTests
{
    [Test]
    public async Task OkNeedsValue()
    {
        CommandResult<Done> ok = CommandResult.Ok<Done>(new());

        await Assert.That(ok.IsOk).IsTrue();
        await Assert.That(ok.Value).IsNotNull();
        await Assert.That(ok.Error.Message).IsNull();
        await Assert.That(() => CommandResult.Ok<Done>(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DefaultIsNotOk()
    {
        CommandResult<Done> none = default;
        CommandResult<Done> failed = CommandResult.Fail<Done>(new CommandError(CommandErrorCode.NotFound, "Gone.", "id"));

        await Assert.That(none.IsOk).IsFalse();
        await Assert.That(none.Error.Message).IsNull();
        await Assert.That(failed.IsOk).IsFalse();
        await Assert.That(failed.Error).IsEqualTo(new CommandError(CommandErrorCode.NotFound, "Gone.", "id"));
        await Assert.That(() => CommandResult.Fail<Done>(default)).Throws<ArgumentException>();
    }
}
