// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The grammar of source kinds and export format names.</summary>
internal sealed class RegistrationNamesTests
{
    #region Registration names

    [Test]
    [Arguments("BLF", true)]
    [Arguments("a_b.c-d", true)]
    [Arguments("a b", false)]
    [Arguments("1x", false)]
    [Arguments("", false)]
    [Arguments(null, false)]
    public async Task RegistrationNamesStartWithALetterAndHaveNoSpaces(string? name, bool expected)
    {
        await Assert.That(RegistrationNames.IsValid(name)).IsEqualTo(expected);
    }

    [Test]
    public async Task RegistrationNamesAcceptTwoHundredFiftySixCharactersAndRefuseMore()
    {
        await Assert.That(RegistrationNames.IsValid("k" + new string('x', 255))).IsTrue();
        await Assert.That(RegistrationNames.IsValid("k" + new string('x', 256))).IsFalse();
    }

    #endregion
}
