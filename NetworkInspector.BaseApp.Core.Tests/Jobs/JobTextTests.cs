// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Jobs;

/// <summary>The shared reader-side job text bounding (<see cref="JobText.BoundText"/> and
/// <see cref="JobText.BoundDescription"/>) under <c>jobs.textLength</c>.</summary>
/// <remarks>Host effect: Contained (in-process values).</remarks>
internal sealed class JobTextTests
{
    [Test]
    [Arguments(0)]
    [Arguments(99)]
    [Arguments(100)]
    public async Task CleanTextWithinTheLimitPassesAsTheSameString(int characters)
    {
        string text = new('a', characters);

        BoundedJobText bounded = JobText.BoundText(text, LimitValue.Of(100));

        await Assert.That(ReferenceEquals(bounded.Text, text)).IsTrue();
        await Assert.That(bounded.KeptCount).IsEqualTo(characters);
        await Assert.That(bounded.OriginalCount).IsEqualTo(characters);
        await Assert.That(bounded.Shortened).IsFalse();
        await Assert.That(bounded.Mark).IsNull();
    }

    [Test]
    public async Task OneAboveTheLimitKeepsTheLimitWithMark()
    {
        string text = new string('a', 100) + "b";

        BoundedJobText bounded = JobText.BoundText(text, LimitValue.Of(100));

        await Assert.That(bounded.Text).IsEqualTo(new string('a', 100));
        await Assert.That(bounded.KeptCount).IsEqualTo(100);
        await Assert.That(bounded.OriginalCount).IsEqualTo(101);
        await Assert.That(bounded.Shortened).IsTrue();
        await Assert.That(bounded.Mark).IsEqualTo("shortened · 100 of 101 characters kept · jobs.textLength");
    }

    [Test]
    public async Task ScalarValueCountingKeepsWholeSurrogatePairs()
    {
        string text = new string('a', 99) + "\U0001F600" + "b";

        BoundedJobText bounded = JobText.BoundText(text, LimitValue.Of(100));
        BoundedJobText singleEmoji = JobText.BoundText("\U0001F600", LimitValue.Of(1));

        await Assert.That(bounded.Text).IsEqualTo(new string('a', 99) + "\U0001F600");
        await Assert.That(bounded.KeptCount).IsEqualTo(100);
        await Assert.That(bounded.OriginalCount).IsEqualTo(101);
        await Assert.That(bounded.Shortened).IsTrue();
        await Assert.That(singleEmoji.Text).IsEqualTo("\U0001F600");
        await Assert.That(singleEmoji.Shortened).IsFalse();
    }

    [Test]
    public async Task OffKeepsCleanTextZeroCopy()
    {
        string text = new('a', 1_000_000);

        BoundedJobText bounded = JobText.BoundText(text, LimitValue.Off);

        await Assert.That(ReferenceEquals(bounded.Text, text)).IsTrue();
        await Assert.That(bounded.OriginalCount).IsEqualTo(1_000_000);
        await Assert.That(bounded.Shortened).IsFalse();
    }

    [Test]
    public async Task ZeroFiniteLimitAndNullTextAreRefused()
    {
        await Assert.That(() => JobText.BoundText(null!, LimitValue.Of(100))).Throws<ArgumentNullException>();
        await Assert.That(() => JobText.BoundText("a", LimitValue.Of(0))).Throws<ArgumentOutOfRangeException>();
    }
}
