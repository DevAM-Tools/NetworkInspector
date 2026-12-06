// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The one-line description of plugin exceptions that every plugin reason and log line uses.</summary>
internal sealed class PluginFailuresTests
{
    #region Describe

    [Test]
    public async Task DescribeGivesTheShortTypeNameAndTheMessage()
    {
        string text = PluginFailures.Describe(new InvalidOperationException("boom"));

        await Assert.That(text).IsEqualTo("InvalidOperationException: boom");
    }

    [Test]
    public async Task DescribeFallsBackToTheTypeNameWhenTheMessageGetterThrows()
    {
        string text = PluginFailures.Describe(new HostileException());

        await Assert.That(text).IsEqualTo("HostileException: (the message could not be read)");
    }

    [Test]
    public async Task DescribeRefusesNull()
    {
        await Assert.That(() => PluginFailures.Describe(null!))
            .Throws<ArgumentNullException>(); // deliberate null: proves the guard
    }

    /// <summary>Control characters of a foreign message are escaped, so the description stays one line: a break between
    /// two
    /// words, a control character first, and a carriage return with a tab at the end. Catches a plugin that forges log
    /// lines.</summary>
    [Test]
    [Arguments("a\nb", "InvalidOperationException: a\\u000Ab")]
    [Arguments("\u0007bell", "InvalidOperationException: \\u0007bell")]
    [Arguments("end\r\t", "InvalidOperationException: end\\u000D\\u0009")]
    public async Task DescribeEscapesControlCharactersOfTheMessage(string message, string expected)
    {
        string text = PluginFailures.Describe(new InvalidOperationException(message));

        await Assert.That(text).IsEqualTo(expected);
    }

    /// <summary>A message getter that answers null describes as an empty message instead of failing.</summary>
    [Test]
    public async Task DescribeTreatsANullMessageAsEmpty()
    {
        string text = PluginFailures.Describe(new NullMessageException());

        await Assert.That(text).IsEqualTo("NullMessageException: ");
    }

    #endregion

    #region Exceptions of the tests

    /// <summary>An exception whose message getter answers null, as foreign code may.</summary>
    private sealed class NullMessageException : Exception
    {
        /// <summary>Always null.</summary>
        public override string Message => null!; // deliberate null: the foreign case the description must survive
    }

    #endregion
}
