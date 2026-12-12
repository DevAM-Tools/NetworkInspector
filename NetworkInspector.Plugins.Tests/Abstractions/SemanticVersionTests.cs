// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Parsing and precedence of semantic versions: the accepted text, the refusals, and the SemVer 2.0.0
/// ordering.</summary>
internal sealed class SemanticVersionTests
{
    #region Helpers

    /// <summary>Parses text that must be a semantic version.</summary>
    private static SemanticVersion _V(string text) => SemanticVersion.TryParse(text, out SemanticVersion version)
        ? version
        : throw new ArgumentException("not a semantic version: " + text, nameof(text));

    /// <summary>Whether the text parses.</summary>
    private static bool _Parses(string? text) => SemanticVersion.TryParse(text, out _);

    #endregion

    #region Parsing

    [Test]
    public async Task ParsesThreePartsAndPreRelease()
    {
        SemanticVersion version = _V("1.22.333-beta.1");

        await Assert.That(version.Major).IsEqualTo(1);
        await Assert.That(version.Minor).IsEqualTo(22);
        await Assert.That(version.Patch).IsEqualTo(333);
        await Assert.That(version.PreRelease).IsEqualTo("beta.1");
    }

    [Test]
    public async Task DropsBuildMetadata()
    {
        await Assert.That(_V("1.0.0-beta.1+abc.def").ToString()).IsEqualTo("1.0.0-beta.1");
        await Assert.That(_V("1.0.0+abc").ToString()).IsEqualTo("1.0.0");
    }

    [Test]
    public async Task RefusesTwoParts() => await Assert.That(_Parses("1.0")).IsFalse();

    [Test]
    public async Task RefusesFourParts() => await Assert.That(_Parses("1.0.0.0")).IsFalse();

    [Test]
    public async Task RefusesLeadingZeros()
    {
        await Assert.That(_Parses("01.2.3")).IsFalse();
        await Assert.That(_Parses("1.02.3")).IsFalse();
        await Assert.That(_Parses("1.2.03")).IsFalse();
        await Assert.That(_Parses("1.2.3-01")).IsFalse();
        await Assert.That(_Parses("0.0.0")).IsTrue();
        await Assert.That(_Parses("1.2.3-0")).IsTrue();
    }

    [Test]
    public async Task AcceptsLeadingZerosInBuildMetadata() => await Assert.That(_Parses("1.2.3+001")).IsTrue();

    [Test, Property("Card", "TEST-PLUGIN-HOST-VERSION")]
    public async Task RefusesEmptyNullAndOverlongText()
    {
        string atBound = "1.0.0-" + new string('a', SemanticVersion.MaxTextLength - 6);

        await Assert.That(_Parses(null)).IsFalse();
        await Assert.That(_Parses(string.Empty)).IsFalse();
        await Assert.That(atBound.Length).IsEqualTo(256);
        await Assert.That(_Parses(atBound)).IsTrue();
        await Assert.That(_Parses(atBound + "a")).IsFalse();

        // Public constructor enforces the same 256-character ceiling so ToString always round-trips through TryParse.
        SemanticVersion maxValid = new(1, 0, 0, new string('a', SemanticVersion.MaxTextLength - 6));
        await Assert.That(maxValid.ToString().Length).IsEqualTo(SemanticVersion.MaxTextLength);
        await Assert.That(SemanticVersion.TryParse(maxValid.ToString(), out SemanticVersion roundTripped)).IsTrue();
        await Assert.That(roundTripped).IsEqualTo(maxValid);

        await Assert.That(() => new SemanticVersion(1, 0, 0, new string('a', SemanticVersion.MaxTextLength - 5)))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task RefusesNumbersAboveInt32()
    {
        await Assert.That(_Parses("2147483647.0.0")).IsTrue();
        await Assert.That(_Parses("2147483648.0.0")).IsFalse();
        await Assert.That(_Parses("1.99999999999.0")).IsFalse();
    }

    [Test]
    public async Task RefusesEmptyAndInvalidIdentifiers()
    {
        await Assert.That(_Parses("1.2.3-")).IsFalse();
        await Assert.That(_Parses("1.2.3-a..b")).IsFalse();
        await Assert.That(_Parses("1.2.3-a_b")).IsFalse();
        await Assert.That(_Parses("1.2.3+")).IsFalse();
        await Assert.That(_Parses("1.2.3+a..b")).IsFalse();
        await Assert.That(_Parses("v1.2.3")).IsFalse();
        await Assert.That(_Parses(" 1.2.3")).IsFalse();
        await Assert.That(_Parses("1.2.3-a-b")).IsTrue();
    }

    #endregion

    #region Precedence

    [Test]
    public async Task OrdersNumbersNumerically()
    {
        await Assert.That(_V("1.9.0") < _V("1.10.0")).IsTrue();
        await Assert.That(_V("2.0.0") < _V("10.0.0")).IsTrue();
        await Assert.That(_V("1.0.9") < _V("1.0.10")).IsTrue();
        await Assert.That(_V("2.0.0") >= _V("2.0.0")).IsTrue();
        await Assert.That(_V("2.0.0") > _V("1.99.99")).IsTrue();
    }

    [Test]
    public async Task PreReleaseRanksBelowItsRelease()
    {
        await Assert.That(_V("2.0.0-beta.1") < _V("2.0.0")).IsTrue();
        await Assert.That(_V("2.0.0-beta.1") > _V("1.99.0")).IsTrue();
    }

    [Test]
    public async Task OrdersTheSemVerExampleChain()
    {
        string[] chain = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2", "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0"];

        for (int index = 1; index < chain.Length; index++)
        {
            await Assert.That(_V(chain[index - 1]).CompareTo(_V(chain[index]))).IsLessThan(0);
            await Assert.That(_V(chain[index]).CompareTo(_V(chain[index - 1]))).IsGreaterThan(0);
        }
    }

    [Test]
    public async Task NumericIdentifiersBelowAlphanumeric()
    {
        await Assert.That(_V("1.0.0-999") < _V("1.0.0-a")).IsTrue();
        await Assert.That(_V("1.0.0-1a") > _V("1.0.0-99")).IsTrue();
    }

    [Test]
    public async Task LongNumericIdentifiersCompareWithoutOverflow()
    {
        await Assert.That(_V("1.0.0-99999999999999999999") < _V("1.0.0-100000000000000000000")).IsTrue();
        await Assert.That(_V("1.0.0-100000000000000000000").CompareTo(_V("1.0.0-100000000000000000000"))).IsEqualTo(0);
    }

    [Test]
    public async Task BuildMetadataDoesNotChangeEquality()
    {
        await Assert.That(_V("1.0.0+a")).IsEqualTo(_V("1.0.0+b"));
        await Assert.That(_V("1.0.0+a").CompareTo(_V("1.0.0+b"))).IsEqualTo(0);
    }

    [Test]
    public async Task DefaultIsZero()
    {
        await Assert.That(default(SemanticVersion)).IsEqualTo(new SemanticVersion(0, 0, 0));
        await Assert.That(default(SemanticVersion).ToString()).IsEqualTo("0.0.0");
    }

    [Test]
    public async Task ToStringRoundTrips()
    {
        foreach (string text in new[] { "0.0.0", "1.2.3", "1.2.3-alpha.1", "10.20.30-rc.1-x" })
        {
            await Assert.That(_V(text).ToString()).IsEqualTo(text);
        }

        await Assert.That(new SemanticVersion(1, 2, 3, "beta").ToString()).IsEqualTo("1.2.3-beta");
    }

    [Test]
    public async Task ConstructorRefusesNegativeAndInvalidPreRelease()
    {
        await Assert.That(() => new SemanticVersion(-1, 0, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new SemanticVersion(0, -1, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new SemanticVersion(0, 0, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new SemanticVersion(1, 0, 0, "01")).Throws<ArgumentException>();
        await Assert.That(() => new SemanticVersion(1, 0, 0, "a..b")).Throws<ArgumentException>();
        await Assert.That(() => new SemanticVersion(1, 0, 0, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Category("Slow")]
    public async Task CompareToAllocatesNothing()
    {
        // Slow by design: the start-up tier of the JIT allocates in this loop on its own (zero with tiered compilation
        // off), so
        // the test runs batches of 1,000 compares until the optimized code is installed (about 0.2 s) and asserts that
        // a batch
        // then allocates nothing. The deadline keeps a regression from looping without end; it is generous because the
        // test process
        // runs below normal priority beside other test projects, and the JIT's background tier-up then waits for
        // processor time.
        SemanticVersion left = _V("1.0.0-alpha.12345678901234567890.beta");
        SemanticVersion right = _V("1.0.0-alpha.12345678901234567891.beta");
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        long allocated;
        int sum = 0;
        do
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1_000; index++)
            {
                sum += left.CompareTo(right);
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }
        while (allocated != 0 && watch.Elapsed < TimeSpan.FromSeconds(60));

        await Assert.That(allocated).IsEqualTo(0L);
        await Assert.That(sum % 1_000).IsEqualTo(0);
        await Assert.That(sum).IsLessThan(0);
    }

    #endregion
}
