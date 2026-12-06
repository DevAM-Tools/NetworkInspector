// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Whether a host version fits a plugin's requirement, and the texts of the requirement and of a
/// misfit.</summary>
internal sealed class HostRequirementTests
{
    #region Helpers

    /// <summary>Parses text that must be a semantic version.</summary>
    private static SemanticVersion _V(string text) => SemanticVersion.TryParse(text, out SemanticVersion version)
        ? version
        : throw new ArgumentException("not a semantic version: " + text, nameof(text));

    /// <summary>The requirement 2.0.0 up to (not including) 3.0.0.</summary>
    private static HostRequirement _Bounded() => new(_V("2.0.0"), _V("3.0.0"));

    /// <summary>The requirement 2.0.0 or newer.</summary>
    private static HostRequirement _Open() => new(_V("2.0.0"), null);

    #endregion

    #region Fits

    [Test]
    public async Task FitsAtTheMinimum() => await Assert.That(_Bounded().Fits(_V("2.0.0"))).IsTrue();

    [Test]
    public async Task DoesNotFitBelowTheMinimum() => await Assert.That(_Bounded().Fits(_V("1.99.99"))).IsFalse();

    [Test]
    public async Task DoesNotFitAtTheMaximum() => await Assert.That(_Bounded().Fits(_V("3.0.0"))).IsFalse();

    [Test]
    public async Task FitsBelowTheMaximum()
    {
        await Assert.That(_Bounded().Fits(_V("2.99.99"))).IsTrue();
        await Assert.That(_Bounded().Fits(_V("3.0.0-rc.1"))).IsTrue();
    }

    [Test]
    public async Task NoMaximumFitsEveryNewerHost() => await Assert.That(_Open().Fits(_V("2147483647.0.0"))).IsTrue();

    [Test]
    public async Task PreReleaseHostIsBelowItsRelease() => await Assert.That(_Open().Fits(_V("2.0.0-beta.1"))).IsFalse();

    #endregion

    #region Texts

    [Test]
    public async Task ToStringBothBounds() => await Assert.That(_Bounded().ToString()).IsEqualTo("2.0.0 ≤ host < 3.0.0");

    [Test]
    public async Task ToStringMinimumOnly() => await Assert.That(_Open().ToString()).IsEqualTo("2.0.0 ≤ host");

    [Test]
    public async Task DescribeBelowMinimum() =>
        await Assert.That(_Open().Describe("Test Application", _V("1.0.0"))).IsEqualTo("needs Test Application 2.0.0 or newer, this is 1.0.0");

    [Test]
    public async Task DescribeBelowMinimumWithMaximum() =>
        await Assert.That(_Bounded().Describe("Test Application", _V("1.0.0")))
            .IsEqualTo("needs Test Application 2.0.0 or newer and older than 3.0.0, this is 1.0.0");

    [Test]
    public async Task DescribeAtOrAboveMaximum() =>
        await Assert.That(_Bounded().Describe("Test Application", _V("3.1.0"))).IsEqualTo("needs Test Application older than 3.0.0, this is 3.1.0");

    #endregion
}
