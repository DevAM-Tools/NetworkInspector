// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Lists;

/// <summary>What an entry declares: the refused programming errors (an undeclared tone or mark tone, an empty state
/// word or main
/// line, a null fact or tool, an empty mark, a mark tip or mark tone without mark, a progress without text or outside 0
/// to 1) and the
/// normalized optional parts.</summary>
public sealed class EntryViewTests
{
    /// <summary>A run that does nothing.</summary>
    private static readonly Func<Task> _Nothing = static () => Task.CompletedTask;

    [Test]
    public async Task ACompleteEntryKeepsEveryPartInOrder()
    {
        Tool restart = new("restart", "Restart", Icons.Rotate, "Restart it", _Nothing);
        Tool remove = new("remove", "Remove", Icons.Delete, "Remove it", _Nothing);

        EntryView view = new(EntryTone.Running, "running", "Entry 1", "Second line", ["7 s", "13 KiB"], [restart, remove]);

        await Assert.That(view.Tone).IsEqualTo(EntryTone.Running);
        await Assert.That(view.StateWord).IsEqualTo("running");
        await Assert.That(view.Title).IsEqualTo("Entry 1");
        await Assert.That(view.Detail).IsEqualTo("Second line");
        await Assert.That(view.Facts).IsEquivalentTo(["7 s", "13 KiB"], CollectionOrdering.Matching);
        await Assert.That(view.Tools.Select(static tool => tool.Id)).IsEquivalentTo(["restart", "remove"], CollectionOrdering
            .Matching);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task AnAbsentOrEmptyDetailIsNoSecondLineAndAbsentListsAreEmpty(string? detail)
    {
        EntryView view = new(EntryTone.Idle, "idle", "Entry", detail);

        await Assert.That(view.Detail).IsNull();
        await Assert.That(view.Facts).IsEmpty();
        await Assert.That(view.Tools).IsEmpty();
    }

    [Test]
    public async Task AWhiteSpaceDetailStaysASecondLine()
    {
        EntryView view = new(EntryTone.Info, "note", "Entry", " ");

        await Assert.That(view.Detail).IsEqualTo(" ");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task AnEntryWithoutAStateWordIsRefused(string? word)
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Done, word!, "Entry"))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("stateWord");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task AnEntryWithoutAMainLineIsRefused(string? title)
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Done, "done", title!))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("title");
    }

    [Test]
    [Arguments((byte)6)]
    [Arguments(byte.MaxValue)]
    public async Task AnUndeclaredToneIsRefused(byte tone)
    {
        ArgumentOutOfRangeException? refused = await Assert.That(() => new EntryView((EntryTone)tone, "done", "Entry"))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.ParamName).IsEqualTo("tone");
    }

    [Test]
    public async Task TheLastDeclaredToneIsAccepted() =>
        await Assert.That(new EntryView(EntryTone.Failed, "failed", "Entry").Tone).IsEqualTo(EntryTone.Failed);

    [Test]
    public async Task ANullFactIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Done, "done", "Entry", facts: ["1 s", null!]))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("facts");
        await Assert.That(refused.Message).StartsWith("The facts of an entry hold a null element.");
    }

    [Test]
    public async Task TheInstanceMarkAndMarkTipAreKept()
    {
        TargetInstanceId counter = new("counter", "1");

        EntryView view = new(EntryTone.Failed, "Error", "Sample failed", instance: counter, mark: "new", markTip: "Arrived again");

        await Assert.That(view.Instance).IsEqualTo(counter);
        await Assert.That(view.Mark).IsEqualTo("new");
        await Assert.That(view.MarkTip).IsEqualTo("Arrived again");
    }

    [Test]
    public async Task WithoutInstanceAndMarkTheyAreNull()
    {
        EntryView view = new(EntryTone.Info, "Info", "Entry");

        await Assert.That(view.Instance).IsNull();
        await Assert.That(view.Mark).IsNull();
        await Assert.That(view.MarkTip).IsNull();
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task AMarkWithoutTipOrWithAnEmptyTipHasNoTip(string? tip)
    {
        EntryView view = new(EntryTone.Info, "Info", "Entry", mark: "new", markTip: tip);

        await Assert.That(view.Mark).IsEqualTo("new");
        await Assert.That(view.MarkTip).IsNull();
    }

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    public async Task AnEmptyMarkIsRefused(string mark)
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Info, "Info", "Entry", mark: mark))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("mark");
        await Assert.That(refused.Message).StartsWith("The mark of an entry is empty.");
    }

    [Test]
    public async Task AMarkTipWithoutAMarkIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Info, "Info", "Entry", markTip: "Arrived again"))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("markTip");
        await Assert.That(refused.Message).StartsWith("The mark tip of an entry needs a mark.");
    }

    [Test]
    public async Task AnEmptyMarkTipWithoutAMarkIsNoTip() =>
        await Assert.That(new EntryView(EntryTone.Info, "Info", "Entry", markTip: string.Empty).MarkTip).IsNull();

    [Test]
    public async Task ANullToolIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Done, "done", "Entry", tools: [null!]))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("tools");
        await Assert.That(refused.Message).StartsWith("The tools of an entry hold a null element.");
    }

    [Test]
    public async Task AMarkToneAndAProgressAreKept()
    {
        EntryProgress progress = new(0.42, "42 %", "Counting 42 of 100");

        EntryView view = new(EntryTone.Info, "ui", "sample.counter.fail", mark: "failed", markTone: EntryTone.Failed, progress: progress);

        await Assert.That(view.MarkTone).IsEqualTo(EntryTone.Failed);
        await Assert.That(view.Progress).IsEqualTo(progress);
    }

    [Test]
    public async Task WithoutMarkToneAndProgressTheyAreNull()
    {
        EntryView view = new(EntryTone.Info, "Info", "Entry", mark: "new");

        await Assert.That(view.MarkTone).IsNull();
        await Assert.That(view.Progress).IsNull();
    }

    [Test]
    public async Task AMarkToneWithoutAMarkIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Info, "ui", "Entry", markTone: EntryTone
            .Done))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("markTone");
        await Assert.That(refused.Message).StartsWith("The mark tone of an entry needs a mark.");
    }

    [Test]
    [Arguments((byte)6)]
    [Arguments(byte.MaxValue)]
    public async Task AnUndeclaredMarkToneIsRefused(byte tone)
    {
        ArgumentOutOfRangeException? refused = await Assert.That(() => new EntryView(EntryTone.Info, "ui", "Entry", mark: "ok",
            markTone: (EntryTone)tone)).Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.ParamName).IsEqualTo("markTone");
    }

    [Test]
    public async Task TheLastDeclaredMarkToneIsAccepted() =>
        await Assert.That(new EntryView(EntryTone.Info, "ui", "Entry", mark: "failed", markTone: EntryTone.Failed).MarkTone)
            .IsEqualTo(EntryTone.Failed);

    [Test]
    public async Task TheDefaultProgressWithoutTextIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Running, "running", "Entry",
            progress: default(EntryProgress)))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("progress");
        await Assert.That(refused.Message).StartsWith("The progress of an entry has no text.");
    }

    [Test]
    [Arguments(0.0)]
    [Arguments(0.5)]
    [Arguments(1.0)]
    public async Task AProgressFractionFromZeroToOneIsKept(double fraction) =>
        await Assert.That(new EntryProgress(fraction, "x").Fraction).IsEqualTo(fraction);

    [Test]
    public async Task AProgressWithoutTotalHasNoFraction()
    {
        EntryProgress progress = new(null, "no total", "The job does not know how much is left");

        await Assert.That(progress.Fraction).IsNull();
        await Assert.That(progress.Text).IsEqualTo("no total");
        await Assert.That(progress.Tip).IsEqualTo("The job does not know how much is left");
    }

    [Test]
    [Arguments(-0.0001)]
    [Arguments(1.0001)]
    [Arguments(double.NaN)]
    [Arguments(double.PositiveInfinity)]
    [Arguments(double.NegativeInfinity)]
    public async Task AProgressFractionOutsideZeroToOneIsRefused(double fraction)
    {
        ArgumentOutOfRangeException? refused = await Assert.That(() => new EntryProgress(fraction, "x"))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.ParamName).IsEqualTo("Fraction");
        await Assert.That(refused.Message).StartsWith("The progress fraction of an entry is outside 0 to 1.");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task AProgressWithoutTextIsRefused(string? text)
    {
        ArgumentException? refused = await Assert.That(() => new EntryProgress(0.5, text!)).Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("Text");
        await Assert.That(refused.Message).StartsWith("The progress text of an entry is empty.");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task AProgressWithoutTipOrWithAnEmptyTipHasNoTip(string? tip) =>
        await Assert.That(new EntryProgress(0.5, "50 %", tip).Tip).IsNull();

    [Test]
    public async Task ADetailTipAndANoteAreKept()
    {
        EntryNote note = new("missing setting x", "plugin-reason");

        EntryView view = new(EntryTone.Failed, "failed", "Plugin 1.0.0", @"C:\plugins\Plugin.dll", detailTip: @"C:\plugins\Plugin.dll", note: note);

        await Assert.That(view.DetailTip).IsEqualTo(@"C:\plugins\Plugin.dll");
        await Assert.That(view.Note).IsEqualTo(note);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    public async Task WithoutDetailTipAndNoteTheyAreNull(string? tip)
    {
        EntryView view = new(EntryTone.Info, "Info", "Entry", "second line", detailTip: tip);

        await Assert.That(view.DetailTip).IsNull();
        await Assert.That(view.Note).IsNull();
    }

    [Test]
    public async Task ADetailTipWithoutADetailIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Info, "Info", "Entry", detailTip: "full"))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("detailTip");
        await Assert.That(refused.Message).StartsWith("The detail tip of an entry needs a detail.");
    }

    [Test]
    public async Task AnEmptyDetailTipWithoutADetailIsNoTip() =>
        await Assert.That(new EntryView(EntryTone.Info, "Info", "Entry", detailTip: string.Empty).DetailTip).IsNull();

    [Test]
    public async Task TheDefaultNoteWithoutTextIsRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Failed, "failed", "Entry",
            note: default(EntryNote)))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("note");
        await Assert.That(refused.Message).StartsWith("The note of an entry has no text.");
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments(" ")]
    public async Task ANoteWithoutTextIsRefused(string? text)
    {
        ArgumentException? refused = await Assert.That(() => new EntryNote(text!)).Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("Text");
        await Assert.That(refused.Message).StartsWith("The note of an entry is empty.");
    }

    [Test]
    [Arguments(null)]
    [Arguments("plugin-reason")]
    [Arguments("a")]
    [Arguments("Reason-2")]
    public async Task ANoteKeepsAPlainHookWordOrNone(string? test) =>
        await Assert.That(new EntryNote("why", test).Test).IsEqualTo(test);

    [Test]
    [Arguments("")]
    [Arguments("plugin reason")]
    [Arguments("x\"]")]
    [Arguments("ü")]
    [Arguments("a_b")]
    public async Task ANoteRefusesAHookThatIsNoPlainWord(string test)
    {
        ArgumentException? refused = await Assert.That(() => new EntryNote("why", test)).Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("Test");
        await Assert.That(refused.Message).StartsWith("The data-test value of an entry note is no plain hook word.");
    }

    [Test]
    public async Task FactColorsAreKeptByPositionWithTheFirstAndLastPaletteColor()
    {
        EntryView view = new(EntryTone.Done, "ok", "sample.counter.add", facts: ["10:00:00", "rest", "3 ms"], factColors: [1, null, 10]);

        int?[] colors = [.. view.FactColors];

        await Assert.That(colors).IsEquivalentTo(new int?[] { 1, null, 10 }, CollectionOrdering.Matching);
    }

    [Test]
    public async Task WithoutFactColorsOrWithAnEmptyListNoFactIsColored()
    {
        EntryView absent = new(EntryTone.Done, "ok", "Entry", facts: ["a", "b"]);
        EntryView empty = new(EntryTone.Done, "ok", "Entry", facts: ["a", "b"], factColors: []);

        await Assert.That(absent.FactColors).IsEmpty();
        await Assert.That(empty.FactColors).IsEmpty();
    }

    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task FactColorsOfAnotherCountThanTheFactsAreRefused(int count)
    {
        int?[] colors = new int?[count];

        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Done, "ok", "Entry", facts: ["a", "b"],
            factColors: colors))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo("factColors");
        await Assert.That(refused.Message).StartsWith(Invariant($"The entry has {count} fact colors but 2 facts."));
    }

    [Test]
    public async Task FactColorsWithoutFactsAreRefused()
    {
        ArgumentException? refused = await Assert.That(() => new EntryView(EntryTone.Done, "ok", "Entry", factColors: [2]))
            .Throws<ArgumentException>();

        await Assert.That(refused!.Message).StartsWith("The entry has 1 fact colors but 0 facts.");
    }

    [Test]
    [Arguments(0)]
    [Arguments(11)]
    [Arguments(-1)]
    public async Task AFactColorOutsideThePaletteIsRefused(int color)
    {
        ArgumentOutOfRangeException? refused = await Assert.That(() => new EntryView(EntryTone.Done, "ok", "Entry", facts: [
            "a"],
            factColors: [color])).Throws<ArgumentOutOfRangeException>();

        await Assert.That(refused!.ParamName).IsEqualTo("factColors");
        await Assert.That(refused.Message).StartsWith("A fact color of an entry is no data palette color.");
    }

    [Test]
    [Arguments(1, "1")]
    [Arguments(6, "6")]
    [Arguments(10, "10")]
    public async Task APaletteColorIsItsNumberAsAttributeValue(int color, string value) =>
        await Assert.That(EntryView.PaletteValue(color)).IsEqualTo(value);

    [Test]
    [Arguments(null)]
    [Arguments(0)]
    [Arguments(11)]
    [Arguments(int.MinValue)]
    public async Task NoColorOrANumberOutsideThePaletteHasNoAttributeValue(int? color) =>
        await Assert.That(EntryView.PaletteValue(color)).IsNull();
}
