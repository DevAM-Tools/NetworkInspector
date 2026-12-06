// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>Raising events so that one failing handler neither stops the others nor reaches the raiser.</summary>
internal sealed class SafeEventsTests
{
    /// <summary>A hub that collects the reports.</summary>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub() =>
        new(new ManualTimeProvider(), TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(BaseAppLimits
            .MessagesTextSize), null);

    [Test]
    public async Task SecondHandlerRunsAfterFirstThrows()
    {
        MessageHub hub = _Hub();
        int second = 0;
        object sender = new();
        EventHandler handlers = static (_, _) => throw new InvalidOperationException("first broke");
        handlers += (_, _) => second++;
        EventHandler<string> typed = static (_, _) => throw new InvalidOperationException("typed broke");
        typed += (_, _) => second++;

        SafeEvents.Raise(handlers, sender, hub, "test", "Test.Event");
        SafeEvents.Raise(typed, sender, "args", hub, "test", "Test.Typed");
        SafeEvents.Raise(null, sender, hub, "test", "Test.None");
        SafeEvents.Raise<string>(null, sender, "args", hub, "test", "Test.None");

        await Assert.That(second).IsEqualTo(2);
        string[] texts = [.. hub.Read().Select(static entry => entry.Text).Order(StringComparer.Ordinal)];
        await Assert.That(texts).IsEquivalentTo(["A handler of Test.Event failed: first broke", "A handler of Test.Typed failed: typed broke"],
            CollectionOrdering.Matching);
    }

    [Test]
    [Category("Slow")] // Slow by design: builds and throws twenty exceptions and reads a stack trace.
    public async Task DescribeWalksAtMostSixteenLevelsAndAddsStackTraces()
    {
        Exception chain = new InvalidOperationException("level 0");
        for (int level = 1; level < 20; level++)
        {
            chain = new InvalidOperationException(Invariant($"level {level}"), chain);
        }

        string text = SafeExceptionText.Describe(chain);
        string traced;
        try
        {
            throw new IOException("thrown");
        }
        catch (IOException exception)
        {
            traced = SafeExceptionText.Describe(exception, withStackTrace: true);
        }

        await Assert.That(text.Split(" ---> ").Length).IsEqualTo(16);
        await Assert.That(text).StartsWith("System.InvalidOperationException: level 19 ---> ");
        await Assert.That(traced).StartsWith("System.IO.IOException: thrown\n");
        await Assert.That(traced).Contains(nameof(DescribeWalksAtMostSixteenLevelsAndAddsStackTraces));
    }
}
