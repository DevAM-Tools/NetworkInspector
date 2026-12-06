// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.TestRun;

/// <summary>Which command lines of the test helpers start the sample: a start gets <c>--no-browser</c>, a verb does
/// not.</summary>
public sealed class RunningSampleStartTests
{
    [Test]
    public async Task NoArgumentsAndAnOptionFirstAreStarts()
    {
        await Assert.That(RunningSample.IsStart([])).IsTrue();
        await Assert.That(RunningSample.IsStart(["--set", "ui.theme=blue"])).IsTrue();
    }

    [Test]
    [Arguments("run")]
    [Arguments("help")]
    [Arguments("license")]
    public async Task AVerbFirstIsNoStart(string verb) => await Assert.That(RunningSample.IsStart([verb, "x"]))
        .IsFalse();

    [Test]
    public async Task NullArgumentsAreRefused() => await Assert.That(() => RunningSample.IsStart(null!))
        .Throws<ArgumentNullException>();
}
