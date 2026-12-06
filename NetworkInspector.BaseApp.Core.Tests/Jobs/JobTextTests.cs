// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Jobs;

/// <summary>The cut of a job text to <c>jobs.textLength</c> (<see cref="JobText.Cut"/>).</summary>
/// <remarks>Host effect: Contained (in-process values).</remarks>
internal sealed class JobTextTests
{
    [Test]
    public async Task NullPassesAsNullWithLengthZero()
    {
        string? cut = JobText.Cut(null, 100, out int length, out bool shortened);

        await Assert.That(cut).IsNull();
        await Assert.That(length).IsEqualTo(0);
        await Assert.That(shortened).IsFalse();
    }

    [Test]
    [Arguments(0)]
    [Arguments(99)]
    [Arguments(100)]
    public async Task ATextWithinTheLimitPassesAsTheSameString(int characters)
    {
        string text = new('a', characters);

        string? cut = JobText.Cut(text, 100, out int length, out bool shortened);

        await Assert.That(ReferenceEquals(cut, text)).IsTrue();
        await Assert.That(length).IsEqualTo(characters);
        await Assert.That(shortened).IsFalse();
    }

    [Test]
    public async Task OneAboveTheLimitKeepsTheLimit()
    {
        string text = new string('a', 100) + "b";

        string? cut = JobText.Cut(text, 100, out int length, out bool shortened);

        await Assert.That(cut).IsEqualTo(new string('a', 100));
        await Assert.That(length).IsEqualTo(101);
        await Assert.That(shortened).IsTrue();
    }

    [Test]
    public async Task ACutAfterAHighSurrogateKeepsOneLess()
    {
        string text = new string('a', 99) + "\U0001F600" + "b";

        string? cut = JobText.Cut(text, 100, out int length, out bool shortened);

        await Assert.That(cut).IsEqualTo(new string('a', 99));
        await Assert.That(length).IsEqualTo(102);
        await Assert.That(shortened).IsTrue();
    }

    [Test]
    public async Task ACutAfterAWholePairKeepsThePair()
    {
        string text = new string('a', 98) + "\U0001F600" + "b";

        string? cut = JobText.Cut(text, 100, out _, out bool shortened);

        await Assert.That(cut).IsEqualTo(new string('a', 98) + "\U0001F600");
        await Assert.That(shortened).IsTrue();
    }

    [Test]
    public async Task AFirstCharacterThatIsHalfAPairAtLimitOneKeepsNothing()
    {
        string? cut = JobText.Cut("\U0001F600", 1, out int length, out bool shortened);

        await Assert.That(cut).IsEqualTo(string.Empty);
        await Assert.That(length).IsEqualTo(2);
        await Assert.That(shortened).IsTrue();
    }

    [Test]
    public async Task OffKeepsEveryText()
    {
        string text = new('a', 1_000_000);

        string? cut = JobText.Cut(text, long.MaxValue, out int length, out bool shortened);

        await Assert.That(ReferenceEquals(cut, text)).IsTrue();
        await Assert.That(length).IsEqualTo(1_000_000);
        await Assert.That(shortened).IsFalse();
    }

    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    public async Task ALimitBelowOneIsRefused(long limit) =>
        await Assert.That(() => JobText.Cut("a", limit, out _, out _)).Throws<ArgumentOutOfRangeException>();
}
