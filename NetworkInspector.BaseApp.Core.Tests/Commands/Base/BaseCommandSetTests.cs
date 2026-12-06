// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands.Base;

/// <summary>The list name of a narrowed read: the key of the filter values and the name it gives a cursor.</summary>
internal sealed class BaseCommandSetTests
{
    [Test]
    public async Task ListKeyIsNullWithoutAnySetPart()
    {
        string? none = BaseCommandSet.ListKey();
        string? unset = BaseCommandSet.ListKey(null, string.Empty, null);

        await Assert.That(none).IsNull();
        await Assert.That(unset).IsNull();
    }

    [Test]
    public async Task ListKeyJoinsEveryPartInItsPlace()
    {
        string? one = BaseCommandSet.ListKey("counter:1", null, null);
        string? other = BaseCommandSet.ListKey(null, "counter:1", null);
        string? two = BaseCommandSet.ListKey("counter:1", "running", "disk");

        await Assert.That(one).IsEqualTo("counter:1\u001f\u001f");
        await Assert.That(other).IsEqualTo("\u001fcounter:1\u001f");
        await Assert.That(two).IsEqualTo("counter:1\u001frunning\u001fdisk");
    }

    [Test]
    public async Task KeyOfJoinsTheNamesOfAnEnumList()
    {
        string? absent = BaseCommandSet.KeyOf<JobState>(null);
        string? empty = BaseCommandSet.KeyOf<JobState>([]);
        string? one = BaseCommandSet.KeyOf<JobState>([JobState.Running]);
        string? two = BaseCommandSet.KeyOf<JobState>([JobState.Running, JobState.Failed]);

        await Assert.That(absent).IsNull();
        await Assert.That(empty).IsNull();
        await Assert.That(one).IsEqualTo("Running");
        await Assert.That(two).IsEqualTo("Running,Failed");
    }

    [Test]
    public async Task ListNameKeepsTheListWithoutAKeyAndHashesAKey()
    {
        string plain = BaseCommandSet.ListName("jobs", null);
        string narrowed = BaseCommandSet.ListName("jobs", "counter:1\u001f\u001f");
        string other = BaseCommandSet.ListName("jobs", "\u001fcounter:1\u001f");

        await Assert.That(plain).IsEqualTo("jobs");
        await Assert.That(narrowed).StartsWith("jobs.");
        await Assert.That(narrowed.Length).IsEqualTo("jobs.".Length + 8);
        await Assert.That(narrowed).IsNotEqualTo(other);
    }

    [Test]
    public async Task CheckFilterRefusesAnUnknownModeAndBoundsOnlyTheLiteralModes()
    {
        string longText = new('a', 1_001);

        CommandError? unknown = BaseCommandSet.CheckFilter("a", "regex");
        CommandError? empty = BaseCommandSet.CheckFilter("a", string.Empty);
        CommandError? literal = BaseCommandSet.CheckFilter(longText, "startsWith");
        CommandError? pattern = BaseCommandSet.CheckFilter(longText, "pattern");
        CommandError? none = BaseCommandSet.CheckFilter(null, null);

        await Assert.That(unknown).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "Parameter 'match' expects one of: contains, startsWith, endsWith, pattern.", "match"));
        await Assert.That(empty!.Value.Parameter).IsEqualTo("match");
        await Assert.That(literal).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters,
            "The parameter text holds 1001 characters; the most is 1000.", "text"));
        await Assert.That(pattern).IsNull();
        await Assert.That(none).IsNull();
    }

    [Test]
    public async Task TryFilterSkipsAnEmptyTextAndNamesTheRefusedParameter()
    {
        Limit limit = TestLimits.Live(BaseAppLimits.UiFilterPatternSize);

        bool noText = BaseCommandSet.TryFilter(string.Empty, "pattern", limit, out TextMatcher? noMatcher,
            out CommandError? noError);
        bool unknown = BaseCommandSet.TryFilter("a", "regex", limit, out _, out CommandError? unknownError);
        bool invalid = BaseCommandSet.TryFilter("(", "pattern", limit, out _, out CommandError? invalidError);
        bool valid = BaseCommandSet.TryFilter("port", "STARTSWITH", limit, out TextMatcher? matcher, out _);

        await Assert.That(noText).IsTrue();
        await Assert.That(noMatcher).IsNull();
        await Assert.That(noError).IsNull();
        await Assert.That(unknown).IsFalse();
        await Assert.That(unknownError!.Value.Parameter).IsEqualTo("match");
        await Assert.That(invalid).IsFalse();
        await Assert.That(invalidError!.Value.Parameter).IsEqualTo("text");
        await Assert.That(valid).IsTrue();
        await Assert.That(matcher!.Mode).IsEqualTo(TextMatchMode.StartsWith);
    }

    [Test]
    public async Task MatchKeyNamesEveryModeButContains()
    {
        Limit limit = TestLimits.Live(BaseAppLimits.UiFilterPatternSize);
        _ = TextMatcher.TryCreate("a", TextMatchMode.Contains, limit, out TextMatcher? contains, out _);
        _ = TextMatcher.TryCreate("a", TextMatchMode.EndsWith, limit, out TextMatcher? ends, out _);
        _ = TextMatcher.TryCreate("a", TextMatchMode.Pattern, limit, out TextMatcher? pattern, out _);

        await Assert.That(BaseCommandSet.MatchKey(null)).IsNull();
        await Assert.That(BaseCommandSet.MatchKey(contains)).IsNull();
        await Assert.That(BaseCommandSet.MatchKey(ends)).IsEqualTo("endsWith");
        await Assert.That(BaseCommandSet.MatchKey(pattern)).IsEqualTo("pattern");
    }
}
