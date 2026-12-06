// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The text form of a target instance.</summary>
internal sealed class TargetInstanceIdTests
{
    [Test]
    [Arguments("counter:1", "counter", "1")]
    [Arguments("can2:bus_A.x-1", "can2", "bus_A.x-1")]
    public async Task ValidTextParses(string text, string kind, string instance)
    {
        bool parsed = TargetInstanceId.TryParse(text, out TargetInstanceId id, out string? problem);

        await Assert.That(parsed).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(id).IsEqualTo(new TargetInstanceId(kind, instance));
        await Assert.That(id.ToString()).IsEqualTo(text);
    }

    [Test]
    [Arguments("counter")]
    [Arguments(":1")]
    [Arguments("counter:")]
    [Arguments("a:b:c")]
    [Arguments("Counter:1")]
    [Arguments("1counter:1")]
    [Arguments("counter:1 2")]
    [Arguments("counter:é")]
    public async Task EachBrokenFormIsRefused(string text)
    {
        bool parsed = TargetInstanceId.TryParse(text, out _, out string? problem);

        await Assert.That(parsed).IsFalse();
        await Assert.That(problem).IsEqualTo(Invariant($"Target '{text}' is not of the form kind:instance."));
    }

    [Test]
    public async Task LongTextIsClippedInTheProblem()
    {
        string text = "counter:" + new string('x', 200);

        bool parsed = TargetInstanceId.TryParse(text, out _, out string? problem);

        await Assert.That(parsed).IsFalse();
        await Assert.That(problem).IsEqualTo(Invariant($"Target '{text[..64]}' is not of the form kind:instance."));
    }
}
