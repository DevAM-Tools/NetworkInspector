// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>Tooltip texts computed when shown: registration, lookup, dispose, the guarded owner function, the clip, and
/// the
/// window's callback that the browser calls.</summary>
public sealed class TipSourcesTests
{
    [Test]
    public async Task RegisterHandsOutKeysAndResolveComputesTheTextNow()
    {
        TipSources tips = new(new RecordingSink());
        long value = 3;
        TipSource counter = tips.Register(() => Invariant($"Counter {value}"), "Sample");
        TipSource other = tips.Register(static () => "Other", "Sample");

        string? atThree = tips.Resolve(counter.Key);
        value = 4;
        string? atFour = tips.Resolve(counter.Key);

        await Assert.That(counter.Key).IsEqualTo("t1");
        await Assert.That(other.Key).IsEqualTo("t2");
        await Assert.That(atThree).IsEqualTo("Counter 3");
        await Assert.That(atFour).IsEqualTo("Counter 4");
        await Assert.That(tips.Resolve(other.Key)).IsEqualTo("Other");
    }

    [Test]
    public async Task UnknownDisposedAndEmptyAnswerNothing()
    {
        TipSources tips = new(new RecordingSink());
        TipSource gone = tips.Register(static () => "Gone", "Sample");
        TipSource empty = tips.Register(static () => string.Empty, "Sample");
        TipSource none = tips.Register(static () => null, "Sample");

        gone.Dispose();
        gone.Dispose();
        TipSource next = tips.Register(static () => "Next", "Sample");

        await Assert.That(tips.Resolve("t99")).IsNull();
        await Assert.That(tips.Resolve(gone.Key)).IsNull();
        await Assert.That(tips.Resolve(empty.Key)).IsNull();
        await Assert.That(tips.Resolve(none.Key)).IsNull();
        await Assert.That(next.Key).IsEqualTo("t4");
    }

    [Test]
    public async Task RegisterRefusesAMissingFunctionOrOwner()
    {
        TipSources tips = new(new RecordingSink());

        await Assert.That(() => tips.Register(null!, "Sample")).Throws<ArgumentNullException>();
        await Assert.That(() => tips.Register(static () => "x", null!)).Throws<ArgumentNullException>();
        await Assert.That(() => tips.Register(static () => "x", string.Empty)).Throws<ArgumentException>();
        await Assert.That(() => tips.Register(static () => "x", " ")).Throws<ArgumentException>();
        await Assert.That(() => new TipSources(null!)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AThrowingFunctionAnswersNothingAndWritesOneErrorPerRegistration()
    {
        RecordingSink messages = new();
        TipSources tips = new(messages);
        TipSource first = tips.Register(static () => throw new InvalidOperationException("boom"), "Plugin A");
        TipSource second = tips.Register(static () => throw new FormatException("bad"), "Plugin B");

        string? once = tips.Resolve(first.Key);
        string? twice = tips.Resolve(first.Key);
        string? other = tips.Resolve(second.Key);

        await Assert.That(once).IsNull();
        await Assert.That(twice).IsNull();
        await Assert.That(other).IsNull();
        await Assert.That(messages.Entries.Select(static entry => entry.Type + " " + entry.Source + ": " + entry.Text))
            .IsEquivalentTo(
            ["Error Shell: Tooltip of Plugin A failed: boom", "Error Shell: Tooltip of Plugin B failed: bad"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(0, 0)]
    [Arguments(600, 600)]
    [Arguments(601, 601)]
    [Arguments(602, 601)]
    [Arguments(5000, 601)]
    public async Task ClipKeepsOneCharacterPastTheBound(int length, int expected)
    {
        string? clipped = TipSources.Clip(new string('a', length));

        await Assert.That(clipped?.Length ?? 0).IsEqualTo(expected);
        await Assert.That(TipSources.Clip(null)).IsNull();
    }

    [Test]
    public async Task ClipPreservesSurrogatePairAcrossBoundForJsonInterop()
    {
        string input = new string('a', TooltipBound.Characters) + "\U0001F600" + "tail";

        string? clipped = TipSources.Clip(input);

        await Assert.That(clipped).IsEqualTo(new string('a', TooltipBound.Characters) + "\U0001F600");
        await Assert.That(JsonSerializer.SerializeToUtf8Bytes(clipped).Length).IsGreaterThan(0);
    }

    [Test]
    public async Task TipTextRefusesEmptyAndLongKeysAndLooksUpTheRest()
    {
        TipSources tips = new(new RecordingSink());
        TipSource source = tips.Register(static () => "Shown", "Sample");
        ShellSession session = new();
        ShellCallbacks callbacks = new(session, new ContextMenuService(), new PopoverService(session), tips);

        await Assert.That(callbacks.TipText(string.Empty)).IsNull();
        await Assert.That(callbacks.TipText(null!)).IsNull();
        await Assert.That(callbacks.TipText(new string('t', 129))).IsNull();
        await Assert.That(callbacks.TipText(new string('t', 128))).IsNull();
        await Assert.That(callbacks.TipText(source.Key)).IsEqualTo("Shown");
    }
}
