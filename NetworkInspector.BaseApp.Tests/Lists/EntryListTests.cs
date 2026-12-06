// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>The code of the entry list without a browser: the tone names of the stylesheet and of a toned mark, the bar
/// value of a
/// progress, the guarded call of the owner's entry function (one Error per list), the expansion per item, the start
/// over on a new
/// source, the fact tooltips written once on the list root, and the table form: its track list, its threshold, its
/// generated rule,
/// and the checks of a table against the fact names.</summary>
/// <remarks>The rendered parts of an entry (badge, mark, <c>data-fact-index</c>) need the list's browser module to
/// place rows; the
/// UI tests of the Messages page show them (MessagesPageTests).</remarks>
public sealed class EntryListTests
{
    [Test]
    [Arguments(EntryTone.Info, "info")]
    [Arguments(EntryTone.Idle, "idle")]
    [Arguments(EntryTone.Running, "running")]
    [Arguments(EntryTone.Done, "done")]
    [Arguments(EntryTone.Warning, "warning")]
    [Arguments(EntryTone.Failed, "failed")]
    public async Task EachToneHasItsStylesheetName(EntryTone tone, string name) =>
        await Assert.That(EntryList<string>.ToneName(tone)).IsEqualTo(name);

    [Test]
    public async Task AnUndeclaredToneHasNoName() =>
        await Assert.That(static () => EntryList<string>.ToneName((EntryTone)6)).Throws<ArgumentOutOfRangeException>();

    [Test]
    [Arguments(EntryTone.Info, "info")]
    [Arguments(EntryTone.Failed, "failed")]
    public async Task ATonedMarkCarriesItsToneName(EntryTone tone, string name) =>
        await Assert.That(EntryList<string>.MarkToneName(new EntryView(EntryTone.Idle, "ui", "Entry", mark: "x",
            markTone: tone)))
            .IsEqualTo(name);

    [Test]
    public async Task APlainMarkAndAnEntryWithoutMarkCarryNoToneName()
    {
        string? plain = EntryList<string>.MarkToneName(new EntryView(EntryTone.Failed, "failed", "Entry", mark: "new"));
        string? none = EntryList<string>.MarkToneName(new EntryView(EntryTone.Failed, "failed", "Entry"));

        await Assert.That(plain).IsNull();
        await Assert.That(none).IsNull();
    }

    [Test]
    [Arguments(0.0, 0)]
    [Arguments(0.004, 0)]
    [Arguments(0.006, 1)]
    [Arguments(0.426, 43)]
    [Arguments(0.995, 100)]
    [Arguments(1.0, 100)]
    public async Task TheBarValueIsTheWholePercent(double fraction, int value) =>
        await Assert.That(EntryList<string>.ProgressValue(fraction)).IsEqualTo(value);

    [Test]
    public async Task AColoredFactCarriesItsPaletteNumberAndAPlainOneNone()
    {
        EntryView view = new(EntryTone.Done, "ok", "Entry", facts: ["10:00:00", "rest", "3 ms"], factColors: [null, 2, null]);

        string?[] values = [EntryList<string>.FactColorValue(view, 0), EntryList<string>.FactColorValue(view, 1),
            EntryList<string>.FactColorValue(view, 2)];

        await Assert.That(values).IsEquivalentTo([null, "2", null], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AnEntryWithoutFactColorsColorsNoFact() =>
        await Assert.That(EntryList<string>.FactColorValue(new EntryView(EntryTone.Done, "ok", "Entry", facts: ["a"]), 0))
            .IsNull();

    [Test]
    public async Task AnEntryFunctionThatAnswersIsCalledOnceAndReportsNothing()
    {
        RecordingSink messages = new();
        bool reported = false;
        int calls = 0;

        EntryView? view = EntryList<string>.ViewOf(item =>
        {
            calls++;
            return new EntryView(EntryTone.Done, "done", item);
        }, "Entry 1", ref reported, messages, "Jobs");

        await Assert.That(view!.Title).IsEqualTo("Entry 1");
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(reported).IsFalse();
        await Assert.That(messages.Entries).IsEmpty();
    }

    [Test]
    public async Task AThrowingEntryFunctionShowsNoEntryAndWritesOneErrorPerList()
    {
        RecordingSink messages = new();
        bool reported = false;
        static EntryView Broken(string item) => throw new InvalidOperationException("boom " + item);

        EntryView? first = EntryList<string>.ViewOf(Broken, "1", ref reported, messages, "Jobs");
        EntryView? second = EntryList<string>.ViewOf(Broken, "2", ref reported, messages, "Jobs");

        await Assert.That(first).IsNull();
        await Assert.That(second).IsNull();
        await Assert.That(reported).IsTrue();
        await Assert.That(messages.Entries).IsEquivalentTo([(MessageType.Error, "ui", "Entry list Jobs: boom 1")]);
    }

    [Test]
    public async Task AnEntryFunctionThatAnswersNullShowsNoEntryWithOneError()
    {
        RecordingSink messages = new();
        bool reported = false;

        EntryView? view = EntryList<string>.ViewOf(static _ => null!, "1", ref reported, messages, "Jobs");

        await Assert.That(view).IsNull();
        await Assert.That(messages.Entries).IsEquivalentTo([(MessageType.Error, "ui", "Entry list Jobs: the entry function answered null.")]);
    }

    [Test]
    public async Task AListThatReportedAlreadyWritesNoSecondError()
    {
        RecordingSink messages = new();
        bool reported = true;

        EntryView? view = EntryList<string>.ViewOf(static _ => throw new InvalidOperationException("boom"), "1",
            ref reported, messages, "Jobs");

        await Assert.That(view).IsNull();
        await Assert.That(messages.Entries).IsEmpty();
    }

    [Test]
    public async Task ToggleExpandsThenCollapsesOneItemByEquality()
    {
        await using EntryList<string> list = new();
        string item = "entry";
        string equal = new([.. item]);

        bool expanded = list.ToggleExpanded(item);
        bool equalShowsExpanded = list.IsExpanded(equal);
        bool otherShowsExpanded = list.IsExpanded("other");
        bool collapsed = !list.ToggleExpanded(equal);

        await Assert.That(expanded).IsTrue();
        await Assert.That(equalShowsExpanded).IsTrue();
        await Assert.That(otherShowsExpanded).IsFalse();
        await Assert.That(collapsed).IsTrue();
        await Assert.That(list.IsExpanded(item)).IsFalse();
    }

    [Test]
    public async Task TwoItemsExpandIndependently()
    {
        await using EntryList<string> list = new();

        _ = list.ToggleExpanded("a");
        _ = list.ToggleExpanded("b");
        _ = list.ToggleExpanded("a");

        await Assert.That(list.IsExpanded("a")).IsFalse();
        await Assert.That(list.IsExpanded("b")).IsTrue();
    }

    [Test]
    public async Task ANewSourceCollapsesEverythingAndTheSameSourceKeepsIt()
    {
        await using EntryList<string> list = new();
        Texts first = new();
        Texts second = new();

        bool adoptedFirst = list.AdoptSource(first);
        _ = list.ToggleExpanded("a");
        bool adoptedAgain = list.AdoptSource(first);
        bool keptOnSame = list.IsExpanded("a");
        bool adoptedSecond = list.AdoptSource(second);

        await Assert.That(adoptedFirst).IsTrue();
        await Assert.That(adoptedAgain).IsFalse();
        await Assert.That(keptOnSame).IsTrue();
        await Assert.That(adoptedSecond).IsTrue();
        await Assert.That(list.IsExpanded("a")).IsFalse();
    }

    [Test]
    [Arguments("Source")]
    [Arguments("Entry")]
    [Arguments("AccessibleName")]
    public async Task AMissingRequiredParameterIsRefusedNamingIt(string missing)
    {
        await using EntryList<string> list = new();
        Dictionary<string, object?> parameters = new(StringComparer.Ordinal)
        {
            ["Source"] = new Texts(),
            ["Entry"] = (Func<string, EntryView>)(static item => new EntryView(EntryTone.Done, "done", item)),
            ["AccessibleName"] = "Jobs",
        };
        parameters[missing] = null;
        if (missing == "AccessibleName")
        {
            parameters[missing] = " ";
        }

        // The checks run before the first render, so the component needs no renderer to refuse.
        ArgumentException? refused = await Assert.That(() => list.SetParametersAsync(ParameterView.FromDictionary(
            parameters)))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo(missing);
    }

    [Test]
    public async Task FactTipsBecomeOneJsonArrayWithNullWhereAPositionHasNone() =>
        await Assert.That(EntryList<string>.FactTipsJsonOf([null, "First · latest arrival"], null)).IsEqualTo("[null,\"First \\u00B7 latest arrival\"]");

    [Test]
    public async Task OneFactTipIsAnArrayOfOne() =>
        await Assert.That(EntryList<string>.FactTipsJsonOf(["Duration"], null)).IsEqualTo("[\"Duration\"]");

    [Test]
    public async Task MarkupInAFactTipIsEscapedInTheJson()
    {
        string? json = EntryList<string>.FactTipsJsonOf(["<b>\"x\"</b>"], null);

        await Assert.That(json).IsEqualTo("[\"\\u003Cb\\u003E\\u0022x\\u0022\\u003C/b\\u003E\"]");
        await Assert.That(JsonSerializer.Deserialize<string[]>(json!)![0]).IsEqualTo(
            "<b>\"x\"</b>"); // Non-null: the JSON is an array.
    }

    [Test]
    public async Task NoFactTipsGiveNoAttribute()
    {
        string? absent = EntryList<string>.FactTipsJsonOf(null, null);
        string? empty = EntryList<string>.FactTipsJsonOf([], null);
        string? onlyNulls = EntryList<string>.FactTipsJsonOf([null, null], null);

        await Assert.That(absent).IsNull();
        await Assert.That(empty).IsNull();
        await Assert.That(onlyNulls).IsNull();
    }

    [Test]
    public async Task FactTipsAreSerializedOncePerListInstance()
    {
        await using EntryList<string> list = new();
        string?[] first = [null, "Arrival"];
        string?[] equalButNew = [null, "Arrival"];

        bool builtFirst = list.AdoptFactTips(first, null);
        string? json = list.FactTipsJson;
        bool builtAgain = list.AdoptFactTips(first, null);
        bool builtForNew = list.AdoptFactTips(equalButNew, null);
        bool builtForNone = list.AdoptFactTips(null, null);

        await Assert.That(builtFirst).IsTrue();
        await Assert.That(json).IsEqualTo("[null,\"Arrival\"]");
        await Assert.That(builtAgain).IsFalse();
        await Assert.That(builtForNew).IsTrue();
        await Assert.That(builtForNone).IsTrue();
        await Assert.That(list.FactTipsJson).IsNull();
    }

    [Test]
    public async Task ANewListStartsWithoutFactTipsAndKeepsNullForNull()
    {
        await using EntryList<string> list = new();

        bool built = list.AdoptFactTips(null, null);

        await Assert.That(built).IsFalse();
        await Assert.That(list.FactTipsJson).IsNull();
    }

    [Test]
    public async Task ANameIsTheTooltipOfAPositionWithoutOneAndAnOwnTooltipWins() =>
        await Assert.That(EntryList<string>.FactTipsJsonOf([null, "First · latest arrival"], ["Count", "First · latest"]))
            .IsEqualTo("[\"Count\",\"First \\u00B7 latest arrival\"]");

    [Test]
    public async Task NamesAloneBecomeTheTooltips() =>
        await Assert.That(EntryList<string>.FactTipsJsonOf(null, ["Time", "Origin", "Duration"])).IsEqualTo("[\"Time\",\"Origin\",\"Duration\"]");

    [Test]
    public async Task TheLongerListSetsTheLengthAndAMissingPositionIsNull()
    {
        string? namesLonger = EntryList<string>.FactTipsJsonOf(["Tip"], ["A", "B"]);
        string? tipsLonger = EntryList<string>.FactTipsJsonOf([null, null, "Tip"], ["A"]);

        await Assert.That(namesLonger).IsEqualTo("[\"Tip\",\"B\"]");
        await Assert.That(tipsLonger).IsEqualTo("[\"A\",null,\"Tip\"]");
    }

    [Test]
    public async Task EmptyNamesAndNoTipsGiveNoAttribute() =>
        await Assert.That(EntryList<string>.FactTipsJsonOf([null], [])).IsNull();

    [Test]
    public async Task ANewNamesInstanceBuildsAgainAndTheSameInstancesKeep()
    {
        await using EntryList<string> list = new();
        string?[] tips = [null];
        string[] names = ["Count"];
        string[] equalButNew = ["Count"];

        bool builtFirst = list.AdoptFactTips(tips, names);
        string? json = list.FactTipsJson;
        bool builtAgain = list.AdoptFactTips(tips, names);
        bool builtForNew = list.AdoptFactTips(tips, equalButNew);
        bool builtForNone = list.AdoptFactTips(tips, null);

        await Assert.That(builtFirst).IsTrue();
        await Assert.That(json).IsEqualTo("[\"Count\"]");
        await Assert.That(builtAgain).IsFalse();
        await Assert.That(builtForNew).IsTrue();
        await Assert.That(builtForNone).IsTrue();
        await Assert.That(list.FactTipsJson).IsNull();
    }

    /// <summary>The table of the Commands page: State, Command, three facts.</summary>
    private static readonly EntryTable _Commands = new("State", "Command", [7, 6, 6]);

    /// <summary>The fact names of <see cref="_Commands"/>.</summary>
    private static readonly string[] _CommandNames = ["Time", "Origin", "Duration"];

    [Test]
    public async Task TheTrackListHasStripeStateMainFactsAndMore() =>
        await Assert.That(EntryList<string>.TableColumnsOf(_Commands, expand: false))
            .IsEqualTo("var(--stripe) 6.00rem minmax(14.00rem, 1fr) 7.00rem 6.00rem 6.00rem var(--target)");

    [Test]
    public async Task TheTrackListAddsTheExpandAndProgressColumns() =>
        await Assert.That(EntryList<string>.TableColumnsOf(new EntryTable("State", "Job", [7], 5.5, 12, "Progress", 9.5), expand: true))
            .IsEqualTo("var(--stripe) var(--target) 5.50rem minmax(12.00rem, 1fr) 7.00rem 9.50rem var(--target)");

    [Test]
    public async Task ATableWithoutFactsHasStateMainAndMoreOnly() =>
        await Assert.That(EntryList<string>.TableColumnsOf(new EntryTable("State", "Name", []), expand: false))
            .IsEqualTo("var(--stripe) 6.00rem minmax(14.00rem, 1fr) var(--target)");

    [Test]
    public async Task TheThresholdSumsColumnsGapsAndFrameInRemAndPixels()
    {
        // Commands: 6 + 14 + 7 + 6 + 6 rem, six gaps of 0.5, 2 rem of frame; 6 px of borders and stripe and one 40 px
        // target.
        string commands = EntryList<string>.TableMinimum(_Commands, expand: false);
        // Jobs with expand: 6 + 14 + 7 + 10 rem, six gaps, 2 rem frame; two targets.
        string jobs = EntryList<string>.TableMinimum(new EntryTable("State", "Job", [7], ProgressTitle: "Progress"), expand: true);

        await Assert.That(commands).IsEqualTo("calc(44.00rem + 46px)");
        await Assert.That(jobs).IsEqualTo("calc(42.00rem + 86px)");
    }

    [Test]
    public async Task TheRulePlacesEveryPartInItsColumnAndKeepsSecondLineAndNoteUnderTheTitle()
    {
        string rule = EntryList<string>.TableRuleOf("ni-list-9", _Commands, expand: false);

        await Assert.That(rule).StartsWith("@container ni-entry-table (min-width: calc(44.00rem + 46px)) { #ni-list-9 .ni-entry-headrow { display: grid; }");
        await Assert.That(rule).Contains("grid-template-areas: \"stripe state title f0 f1 f2 tools\" \"stripe . detail . . . .\" "
            + "\"stripe . note . . . .\" \"stripe . progress . . . .\" \"stripe more more more more more more\";");
        await Assert.That(rule).Contains("#ni-list-9 .ni-entry-fact[data-fact-index=\"0\"] { grid-area: f0; }");
        await Assert.That(rule).Contains("#ni-list-9 .ni-entry-fact[data-fact-index=\"2\"] { grid-area: f2; }");
        await Assert.That(rule).DoesNotContain("data-fact-index=\"3\"");
        await Assert.That(rule).Contains("#ni-list-9 .ni-entry-progress { justify-self: start; } }");
    }

    [Test]
    public async Task WithAProgressColumnAndExpandTheRuleHasTheirColumnsAndNoProgressRow()
    {
        string rule = EntryList<string>.TableRuleOf("ni-list-3", new EntryTable("State", "Job", [7], ProgressTitle: "Progress"), expand: true);

        await Assert.That(rule).Contains("grid-template-areas: \"stripe expand state title f0 progress tools\" \"stripe . . detail . . .\" "
            + "\"stripe . . note . . .\" \"stripe more more more more more more\";");
        await Assert.That(rule).Contains("#ni-list-3 .ni-entry-progress { justify-self: stretch; } }");
    }

    [Test]
    public async Task NoTitleEntersTheRule()
    {
        string rule = EntryList<string>.TableRuleOf("ni-list-1", new EntryTable("} body { display: none", "</style>", [5]), expand: false);

        await Assert.That(rule).DoesNotContain("body");
        await Assert.That(rule).DoesNotContain("</style>");
    }

    [Test]
    public async Task AFactHeadingNamesItsColumnByPosition()
    {
        await Assert.That(EntryList<string>.FactColumn(0)).IsEqualTo("fact-0");
        await Assert.That(EntryList<string>.FactColumn(3)).IsEqualTo("fact-3");
    }

    [Test]
    public async Task AMatchingTableIsAccepted() =>
        await Assert.That(() => EntryList<string>.CheckTable(new EntryTable("S", "M", [0.01]), ["Count"])).ThrowsNothing();

    [Test]
    public async Task ATableWhoseFactsDoNotMatchTheNamesIsRefusedNamingBothCounts()
    {
        ArgumentException? refused = await Assert.That(() => EntryList<string>.CheckTable(_Commands, ["Time", "Origin"]))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The table has 3 fact widths but the list has 2 fact names; give one width per name.");
        await Assert.That(refused.ParamName).IsEqualTo("table");
    }

    [Test]
    public async Task ATableWithoutFactNamesIsRefused()
    {
        ArgumentNullException? refused = await Assert.That(() => EntryList<string>.CheckTable(_Commands, null))
            .Throws<ArgumentNullException>();

        await Assert.That(refused!.ParamName).IsEqualTo("FactNames");
    }

    [Test]
    [Arguments("StateTitle")]
    [Arguments("MainTitle")]
    [Arguments("FactWidthsRem")]
    public async Task ATableWithANullPartIsRefusedNamingIt(string part)
    {
        EntryTable table = part switch
        {
            "StateTitle" => _Commands with { StateTitle = null! },
            "MainTitle" => _Commands with { MainTitle = null! },
            _ => _Commands with { FactWidthsRem = null! },
        };

        ArgumentNullException? refused = await Assert.That(() => EntryList<string>.CheckTable(table, _CommandNames))
            .Throws<ArgumentNullException>();

        await Assert.That(refused!.ParamName).IsEqualTo(part);
    }

    [Test]
    [Arguments("StateWidthRem", 0d)]
    [Arguments("MainMinRem", -1d)]
    [Arguments("ProgressWidthRem", double.NaN)]
    [Arguments("FactWidthsRem", double.PositiveInfinity)]
    public async Task AWidthThatIsNoFiniteNumberAboveZeroIsRefusedNamingIt(string part, double width)
    {
        EntryTable table = part switch
        {
            "StateWidthRem" => _Commands with { StateWidthRem = width },
            "MainMinRem" => _Commands with { MainMinRem = width },
            "ProgressWidthRem" => _Commands with { ProgressWidthRem = width },
            _ => _Commands with { FactWidthsRem = [7, width, 6] },
        };

        ArgumentOutOfRangeException? refused = await Assert.That(() => EntryList<string>.CheckTable(table,
            _CommandNames))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.ParamName).IsEqualTo(part);
    }

    [Test]
    public async Task TheTableStyleIsBuiltOncePerTableNamesAndExpandState()
    {
        await using EntryList<string> list = new();
        string[] otherNames = ["Time", "Origin", "Duration"];

        bool builtFirst = list.AdoptTable(_Commands, _CommandNames, expand: false);
        string? columns = list.TableColumns;
        string? rule = list.TableRule;
        bool builtAgain = list.AdoptTable(_Commands, _CommandNames, expand: false);
        bool builtForNames = list.AdoptTable(_Commands, otherNames, expand: false);
        bool builtForExpand = list.AdoptTable(_Commands, otherNames, expand: true);
        bool builtForNone = list.AdoptTable(null, otherNames, expand: true);

        await Assert.That(builtFirst).IsTrue();
        await Assert.That(columns).IsEqualTo("--ni-entry-cols: var(--stripe) 6.00rem minmax(14.00rem, 1fr) 7.00rem 6.00rem 6.00rem var(--target)");
        await Assert.That(rule).StartsWith("@container ni-entry-table");
        await Assert.That(builtAgain).IsFalse();
        await Assert.That(builtForNames).IsTrue();
        await Assert.That(builtForExpand).IsTrue();
        await Assert.That(builtForNone).IsTrue();
        await Assert.That(list.TableColumns).IsNull();
        await Assert.That(list.TableRule).IsNull();
    }

    [Test]
    public async Task ANewListWithoutTableBuildsNothing()
    {
        await using EntryList<string> list = new();

        bool built = list.AdoptTable(null, null, expand: false);

        await Assert.That(built).IsFalse();
        await Assert.That(list.TableColumns).IsNull();
    }

    [Test]
    public async Task ATableThatDoesNotMatchTheNamesIsRefusedAtParameterSet()
    {
        await using EntryList<string> list = new();
        Dictionary<string, object?> parameters = new(StringComparer.Ordinal)
        {
            ["Source"] = new Texts(),
            ["Entry"] = (Func<string, EntryView>)(static item => new EntryView(EntryTone.Done, "done", item)),
            ["AccessibleName"] = "Commands",
            ["FactNames"] = (IReadOnlyList<string>)["Time"],
            ["Table"] = _Commands,
        };

        ArgumentException? refused = await Assert.That(() => list.SetParametersAsync(ParameterView.FromDictionary(
            parameters)))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).Contains("3 fact widths but the list has 1 fact names");
    }

    [Test]
    public async Task DisposeDropsTheExpandedItems()
    {
        EntryList<string> list = new();
        _ = list.ToggleExpanded("a");

        await list.DisposeAsync();

        await Assert.That(list.IsExpanded("a")).IsFalse();
    }

    /// <summary>An empty source of texts; the tests only compare its identity.</summary>
    private sealed class Texts() : RowSource<string>(new RecordingSink())
    {
        /// <inheritdoc/>
        public override long Count => 0;

        /// <inheritdoc/>
        public override long Generation => 1;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(long first, Memory<string> buffer,
            CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
