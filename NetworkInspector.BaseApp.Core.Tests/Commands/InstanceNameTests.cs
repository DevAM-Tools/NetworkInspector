// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>Code tests of the display name rule: length, edge space, the allowed characters, and the order of the
/// checks.</summary>
internal sealed class InstanceNameTests
{
    /// <summary>The sentence of the length rule.</summary>
    private const string _Length = "An instance name needs 1 to 64 characters.";

    /// <summary>The sentence of the edge rule.</summary>
    private const string _Edge = "An instance name may not start or end with a space.";

    /// <summary>The sentence of the character rule.</summary>
    private const string _Characters = "An instance name may hold letters, digits, spaces, and . _ - ( ) # only.";

    [Test]
    [Arguments("a")]
    [Arguments("7")]
    [Arguments("Tür 1 (Süd) #2")]
    [Arguments("a.b_c-d(e)#f")]
    [Arguments("Zähler Ω ٣")]
    [Arguments("a b")]
    public async Task AllowedNamesPass(string name)
    {
        bool passed = InstanceName.TryCheck(name, out string? problem);

        await Assert.That(passed).IsTrue();
        await Assert.That(problem).IsNull();
    }

    [Test]
    public async Task SixtyFourCharactersPassSixtyFiveFail()
    {
        bool at = InstanceName.TryCheck(new string('m', InstanceName.MaxLength), out string? atProblem);
        bool above = InstanceName.TryCheck(new string('m', InstanceName.MaxLength + 1), out string? aboveProblem);

        await Assert.That(at).IsTrue();
        await Assert.That(atProblem).IsNull();
        await Assert.That(above).IsFalse();
        await Assert.That(aboveProblem).IsEqualTo(_Length);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task AbsentOrEmptyNameFailsTheLengthRule(string? name)
    {
        bool passed = InstanceName.TryCheck(name, out string? problem);

        await Assert.That(passed).IsFalse();
        await Assert.That(problem).IsEqualTo(_Length);
    }

    [Test]
    [Arguments(" x")]
    [Arguments("x ")]
    [Arguments(" ")]
    [Arguments(" x<")]
    public async Task SpaceAtEitherEndFailsTheEdgeRuleBeforeTheCharacters(string name)
    {
        bool passed = InstanceName.TryCheck(name, out string? problem);

        await Assert.That(passed).IsFalse();
        await Assert.That(problem).IsEqualTo(_Edge);
    }

    [Test]
    [Arguments("a<b")]
    [Arguments("a>b")]
    [Arguments("a/b")]
    [Arguments("a\nb")]
    [Arguments("a\tb")]
    [Arguments("a\u0007b")]
    [Arguments("a‮b")]
    [Arguments("a​b")]
    [Arguments("a\U0001F600")]
    [Arguments("é")]
    [Arguments("a b")]
    public async Task CharacterOutsideTheSetFailsTheCharacterRule(string name)
    {
        bool passed = InstanceName.TryCheck(name, out string? problem);

        await Assert.That(passed).IsFalse();
        await Assert.That(problem).IsEqualTo(_Characters);
    }

    [Test]
    public async Task OverlongNameFailsTheLengthRuleBeforeTheOthers()
    {
        bool passed = InstanceName.TryCheck(" " + new string('<', InstanceName.MaxLength), out string? problem);

        await Assert.That(passed).IsFalse();
        await Assert.That(problem).IsEqualTo(_Length);
    }
}
