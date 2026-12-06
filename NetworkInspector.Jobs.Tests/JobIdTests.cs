// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Jobs.Tests;

/// <summary>The job id: order by number, comparison operators, and the invariant text.</summary>
internal sealed class JobIdTests
{
    #region Order

    [Test]
    [Arguments(1L, 2L, -1)]
    [Arguments(2L, 2L, 0)]
    [Arguments(3L, 2L, 1)]
    public async Task CompareToOrdersByTheNumber(long left, long right, int sign)
    {
        int result = new JobId(left).CompareTo(new JobId(right));

        await Assert.That(Math.Sign(result)).IsEqualTo(sign);
    }

    [Test]
    public async Task TheOperatorsFollowTheNumber()
    {
        JobId one = new(1);
        JobId two = new(2);

        await Assert.That(one < two).IsTrue();
        await Assert.That(two < one).IsFalse();
        await Assert.That(one <= new JobId(1)).IsTrue();
        await Assert.That(two <= one).IsFalse();
        await Assert.That(two > one).IsTrue();
        await Assert.That(one > two).IsFalse();
        await Assert.That(two >= new JobId(2)).IsTrue();
        await Assert.That(one >= two).IsFalse();
    }

    #endregion

    #region Text

    [Test]
    public async Task ToStringIsTheNumberInInvariantDigits()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
        try
        {
            string text = new JobId(1234567).ToString();

            await Assert.That(text).IsEqualTo("1234567");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    #endregion
}
