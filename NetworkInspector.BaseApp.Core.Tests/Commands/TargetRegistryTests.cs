// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The target instances: add, remove, events, faces (name, color, uniqueness within a kind), the snapshot, and
/// concurrent
/// use.</summary>
internal sealed class TargetRegistryTests
{
    #region Helpers

    /// <summary>Records every message. Thread-safe: one lock around the list.</summary>
    private sealed class ListSink : IMessageSink
    {
        /// <summary>Guards <see cref="_Texts"/>.</summary>
        private readonly Lock _Gate = new();

        /// <summary>The texts so far.</summary>
        private readonly List<string> _Texts = [];

        /// <summary>A copy of the texts so far.</summary>
        internal string[] Texts
        {
            get
            {
                lock (_Gate)
                {
                    return [.. _Texts];
                }
            }
        }

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, Exception? exception = null)
        {
            lock (_Gate)
            {
                _Texts.Add(Invariant($"{type}/{source}: {text}"));
            }
        }

        /// <inheritdoc/>
        public void Emit(MessageType type, string source, string text, string? instance, Exception? exception = null) =>
            Emit(type, source, text, exception);
    }

    /// <summary>A registry of the kinds, each with its name capitalized as UI name.</summary>
    /// <param name="sink">Where handler failures go, or null for a fresh sink.</param>
    /// <param name="kinds">The kinds.</param>
    /// <returns>The registry.</returns>
    private static TargetRegistry _Registry(ListSink? sink, params string[] kinds) =>
        new(kinds.ToDictionary(static kind => kind, static kind => LocalText.Fixed(char.ToUpperInvariant(kind[0])
            + kind[1..]), StringComparer.Ordinal),
            new Dictionary<string, string>(), sink ?? new ListSink());

    /// <summary>A registry of the kind <c>counter</c>.</summary>
    /// <returns>The registry.</returns>
    private static TargetRegistry _Counters() => _Registry(null, "counter");

    /// <summary>Counter 1.</summary>
    private static readonly TargetInstanceId _One = new("counter", "1");

    /// <summary>Counter 2.</summary>
    private static readonly TargetInstanceId _Two = new("counter", "2");

    /// <summary>The name of a face, or null when the instance does not exist.</summary>
    /// <param name="targets">The registry.</param>
    /// <param name="id">The instance.</param>
    /// <returns>The name.</returns>
    private static string? _NameOf(TargetRegistry targets, TargetInstanceId id) => targets.TryGetFace(id,
        out InstanceFace? face)
        ? face.Name
        : null;

    #endregion

    #region Add and remove

    [Test]
    public async Task UnknownKindRefused()
    {
        TargetRegistry targets = _Counters();

        bool added = targets.TryAdd(new TargetInstanceId("bus", "1"), out string? problem);

        await Assert.That(added).IsFalse();
        await Assert.That(problem).IsEqualTo("The target kind bus is not registered.");
    }

    [Test]
    public async Task DuplicateRefused()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, out _);

        bool again = targets.TryAdd(_One, new InstanceFace("Other", null), out string? problem);

        await Assert.That(again).IsFalse();
        await Assert.That(problem).IsEqualTo("Target counter:1 exists already.");
        await Assert.That(_NameOf(targets, _One)).IsEqualTo("1");
    }

    [Test]
    public async Task RemoveRaisesRemoved()
    {
        TargetRegistry targets = _Counters();
        List<TargetInstanceId> added = [];
        List<TargetInstanceId> removed = [];
        targets.Added += added.Add;
        targets.Removed += removed.Add;
        _ = targets.TryAdd(_One, out _);

        bool first = targets.Remove(_One);
        bool second = targets.Remove(_One);
        bool unknownKind = targets.Remove(new TargetInstanceId("bus", "1"));

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsFalse();
        await Assert.That(unknownKind).IsFalse();
        await Assert.That(added).IsEquivalentTo([_One]);
        await Assert.That(removed).IsEquivalentTo([_One]);
        await Assert.That(targets.Exists(_One)).IsFalse();
        await Assert.That(targets.TryGetFace(_One, out _)).IsFalse();
    }

    [Test]
    public async Task AddWithoutFaceTakesTheInstanceTextAndNoColor()
    {
        TargetRegistry targets = _Counters();

        bool added = targets.TryAdd(new TargetInstanceId("counter", "s1"), out string? problem);
        bool found = targets.TryGetFace(new TargetInstanceId("counter", "s1"), out InstanceFace? face);

        await Assert.That(added).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(found).IsTrue();
        await Assert.That(face).IsEqualTo(new InstanceFace("s1", null));
    }

    [Test]
    public async Task AddWithoutFaceClipsAnInstanceTextAboveSixtyFourCharacters()
    {
        TargetRegistry targets = _Counters();
        TargetInstanceId longId = new("counter", new string('a', 65));

        bool added = targets.TryAdd(longId, out string? problem);

        await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(_NameOf(targets, longId)).IsEqualTo(new string('a', 64));
    }

    [Test]
    public async Task AddWithoutFaceOfATextTakenIgnoringCaseGetsTheNextNumber()
    {
        TargetRegistry targets = _Counters();
        TargetInstanceId lower = new("counter", "a");
        TargetInstanceId upper = new("counter", "A");

        bool first = targets.TryAdd(lower, out _);
        bool second = targets.TryAdd(upper, out string? problem);

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(_NameOf(targets, lower)).IsEqualTo("a");
        await Assert.That(_NameOf(targets, upper)).IsEqualTo("A (2)");
    }

    [Test]
    public async Task AddWithoutFaceAfterThreeCollisionsClipsTheTextToKeepSixtyFourCharacters()
    {
        TargetRegistry targets = _Counters();
        string text = new('b', 70);
        _ = targets.TryAdd(new TargetInstanceId("counter", "x1"), new InstanceFace(new string('b', 64), null), out _);
        _ = targets.TryAdd(new TargetInstanceId("counter", "x2"), new InstanceFace(new string('b', 60) + " (2)", null), out _);
        _ = targets.TryAdd(new TargetInstanceId("counter", "x3"), new InstanceFace(new string('b', 60) + " (3)", null), out _);
        TargetInstanceId id = new("counter", text);

        bool added = targets.TryAdd(id, out string? problem);
        string? name = _NameOf(targets, id);

        await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(name).IsEqualTo(new string('b', 60) + " (4)");
        await Assert.That(name!.Length).IsEqualTo(InstanceName.MaxLength); // True above: the instance was added.
    }

    [Test]
    public async Task AddWithoutFaceOfAnIdBuiltAroundTheIdRuleIsRefusedWithTheNameRule()
    {
        TargetRegistry targets = _Counters();

        bool empty = targets.TryAdd(new TargetInstanceId("counter", string.Empty), out string? emptyProblem);
        bool markup = targets.TryAdd(new TargetInstanceId("counter", "a<b"), out string? markupProblem);

        await Assert.That(empty).IsFalse();
        await Assert.That(emptyProblem).IsEqualTo("An instance name needs 1 to 64 characters.");
        await Assert.That(markup).IsFalse();
        await Assert.That(markupProblem).IsEqualTo("An instance name may hold letters, digits, spaces, and . _ - ( ) # only.");
    }

    [Test]
    public async Task EveryWriteMovesTheVersionAndARefusedOneDoesNot()
    {
        TargetRegistry targets = _Counters();
        long start = targets.Version;

        _ = targets.TryAdd(_One, out _);
        long added = targets.Version;
        _ = targets.TrySetName(_One, "Front door", out _);
        long renamed = targets.Version;
        _ = targets.TrySetColor(_One, 3, out _);
        long colored = targets.Version;
        _ = targets.TryAdd(_One, out _);
        long refused = targets.Version;
        _ = targets.Remove(_One);

        await Assert.That(new[] { start, added, renamed, colored, refused, targets.Version })
            .IsEquivalentTo([0L, 1L, 2L, 3L, 3L, 4L], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AddWithFaceStoresNameAndColor()
    {
        TargetRegistry targets = _Counters();

        bool added = targets.TryAdd(_One, new InstanceFace("Front door", 4), out string? problem);
        _ = targets.TryGetFace(_One, out InstanceFace? face);

        await Assert.That(added).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(face).IsEqualTo(new InstanceFace("Front door", 4));
    }

    [Test]
    [Arguments("a<b", 1, "An instance name may hold letters, digits, spaces, and . _ - ( ) # only.")]
    [Arguments(" x", 1, "An instance name may not start or end with a space.")]
    [Arguments("", 1, "An instance name needs 1 to 64 characters.")]
    [Arguments("Fine", 0, "The color 0 is not in the palette; use 1 to 10, or null for none.")]
    [Arguments("Fine", 11, "The color 11 is not in the palette; use 1 to 10, or null for none.")]
    public async Task AddWithABrokenFaceIsRefusedAndAddsNothing(string name, int color, string sentence)
    {
        TargetRegistry targets = _Counters();
        List<TargetInstanceId> added = [];
        targets.Added += added.Add;

        bool stored = targets.TryAdd(_One, new InstanceFace(name, color), out string? problem);

        await Assert.That(stored).IsFalse();
        await Assert.That(problem).IsEqualTo(sentence);
        await Assert.That(targets.Exists(_One)).IsFalse();
        await Assert.That(added).IsEmpty();
    }

    [Test]
    public async Task AddWithANameTakenInTheKindIgnoringCaseIsRefused()
    {
        TargetRegistry targets = _Registry(null, "counter", "bus");
        _ = targets.TryAdd(_One, new InstanceFace("Front door", null), out _);

        bool same = targets.TryAdd(_Two, new InstanceFace("FRONT DOOR", null), out string? problem);
        bool otherKind = targets.TryAdd(new TargetInstanceId("bus", "1"), new InstanceFace("Front door", null),
            out string? otherProblem);

        await Assert.That(same).IsFalse();
        await Assert.That(problem).IsEqualTo("An instance name must be unique within its kind; counter:1 has the name Front door.");
        await Assert.That(targets.Exists(_Two)).IsFalse();
        await Assert.That(otherKind).IsTrue().Because(otherProblem ?? string.Empty);
    }

    [Test]
    public async Task AddWithANullFaceThrows()
    {
        TargetRegistry targets = _Counters();

        await Assert.That(() => targets.TryAdd(_One, null!, out _)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RemoveFreesTheName()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Front door", null), out _);
        _ = targets.Remove(_One);

        bool added = targets.TryAdd(_Two, new InstanceFace("Front door", null), out string? problem);

        await Assert.That(added).IsTrue().Because(problem ?? string.Empty);
    }

    [Test]
    public async Task ConcurrentAddRemove()
    {
        TargetRegistry targets = _Counters();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(() =>
        {
            for (int index = 0; index < 200; index++)
            {
                TargetInstanceId id = new("counter", Invariant($"{thread}-{index}"));
                _ = targets.TryAdd(id, out _);
                if (index % 2 == 0)
                {
                    _ = targets.Remove(id);
                }
            }
        })));

        int exists = Enumerable.Range(0, 8).Sum(thread => Enumerable.Range(0, 200)
            .Count(index => targets.Exists(new TargetInstanceId("counter", Invariant($"{thread}-{index}")))));
        await Assert.That(exists).IsEqualTo(800);
    }

    #endregion

    #region Names and colors

    [Test]
    public async Task RenameRaisesChangedAndFreesTheOldName()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Front door", 4), out _);
        List<TargetInstanceId> changed = [];
        targets.Changed += (_, id) => changed.Add(id);

        bool renamed = targets.TrySetName(_One, "Back door", out string? problem);
        bool oldNameFree = targets.TryAdd(_Two, new InstanceFace("Front door", null), out _);
        _ = targets.TryGetFace(_One, out InstanceFace? face);

        await Assert.That(renamed).IsTrue();
        await Assert.That(problem).IsNull();
        await Assert.That(face).IsEqualTo(new InstanceFace("Back door", 4));
        await Assert.That(changed).IsEquivalentTo([_One]);
        await Assert.That(oldNameFree).IsTrue();
    }

    [Test]
    public async Task RenameToItsOwnNameInAnotherCaseIsAllowedAndTheSameNameRaisesNothing()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Front door", null), out _);
        int changed = 0;
        targets.Changed += (_, _) => changed++;

        bool same = targets.TrySetName(_One, "Front door", out _);
        bool otherCase = targets.TrySetName(_One, "FRONT DOOR", out string? problem);
        bool otherTakesOld = targets.TryAdd(_Two, new InstanceFace("front door", null), out string? taken);

        await Assert.That(same).IsTrue();
        await Assert.That(otherCase).IsTrue().Because(problem ?? string.Empty);
        await Assert.That(_NameOf(targets, _One)).IsEqualTo("FRONT DOOR");
        await Assert.That(changed).IsEqualTo(1);
        await Assert.That(otherTakesOld).IsFalse();
        await Assert.That(taken).IsEqualTo("An instance name must be unique within its kind; counter:1 has the name FRONT DOOR.");
    }

    [Test]
    public async Task RenameToANameTakenIgnoringCaseIsRefusedAndChangesNothing()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Front door", null), out _);
        _ = targets.TryAdd(_Two, new InstanceFace("Workshop", null), out _);
        int changed = 0;
        targets.Changed += (_, _) => changed++;

        bool renamed = targets.TrySetName(_One, "workshop", out string? problem);

        await Assert.That(renamed).IsFalse();
        await Assert.That(problem).IsEqualTo("An instance name must be unique within its kind; counter:2 has the name Workshop.");
        await Assert.That(_NameOf(targets, _One)).IsEqualTo("Front door");
        await Assert.That(changed).IsEqualTo(0);
    }

    [Test]
    [Arguments("", "An instance name needs 1 to 64 characters.")]
    [Arguments("x ", "An instance name may not start or end with a space.")]
    [Arguments("a\nb", "An instance name may hold letters, digits, spaces, and . _ - ( ) # only.")]
    public async Task RenameBreakingTheRuleIsRefusedWithItsSentence(string name, string sentence)
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Front door", null), out _);

        bool renamed = targets.TrySetName(_One, name, out string? problem);

        await Assert.That(renamed).IsFalse();
        await Assert.That(problem).IsEqualTo(sentence);
        await Assert.That(_NameOf(targets, _One)).IsEqualTo("Front door");
    }

    [Test]
    public async Task RenameOrColorOfAnInstanceThatDoesNotExistIsRefused()
    {
        TargetRegistry targets = _Counters();

        bool renamed = targets.TrySetName(_One, "Front door", out string? renameProblem);
        bool colored = targets.TrySetColor(_One, 2, out string? colorProblem);
        bool otherKind = targets.TrySetName(new TargetInstanceId("bus", "1"), "Front door", out string? kindProblem);

        await Assert.That(renamed).IsFalse();
        await Assert.That(renameProblem).IsEqualTo("There is no instance counter:1.");
        await Assert.That(colored).IsFalse();
        await Assert.That(colorProblem).IsEqualTo("There is no instance counter:1.");
        await Assert.That(otherKind).IsFalse();
        await Assert.That(kindProblem).IsEqualTo("There is no instance bus:1.");
    }

    [Test]
    public async Task ColorTakesOneToTenAndNone()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Front door", 4), out _);
        List<TargetInstanceId> changed = [];
        targets.Changed += (_, id) => changed.Add(id);

        bool zero = targets.TrySetColor(_One, 0, out string? zeroProblem);
        bool eleven = targets.TrySetColor(_One, 11, out string? elevenProblem);
        bool ten = targets.TrySetColor(_One, 10, out _);
        bool none = targets.TrySetColor(_One, null, out _);
        bool noneAgain = targets.TrySetColor(_One, null, out _);
        _ = targets.TryGetFace(_One, out InstanceFace? face);

        await Assert.That(zero).IsFalse();
        await Assert.That(zeroProblem).IsEqualTo("The color 0 is not in the palette; use 1 to 10, or null for none.");
        await Assert.That(eleven).IsFalse();
        await Assert.That(elevenProblem).IsEqualTo("The color 11 is not in the palette; use 1 to 10, or null for none.");
        await Assert.That(ten).IsTrue();
        await Assert.That(none).IsTrue();
        await Assert.That(noneAgain).IsTrue();
        await Assert.That(face).IsEqualTo(new InstanceFace("Front door", null));
        await Assert.That(changed).IsEquivalentTo([_One, _One]);
    }

    [Test]
    public async Task AThrowingChangedHandlerIsOneErrorAndTheOthersStillRun()
    {
        ListSink sink = new();
        TargetRegistry targets = _Registry(sink, "counter");
        _ = targets.TryAdd(_One, new InstanceFace("Front door", null), out _);
        int second = 0;
        targets.Changed += static (_, _) => throw new InvalidOperationException("handler broke");
        targets.Changed += (_, _) => second++;

        bool renamed = targets.TrySetName(_One, "Back door", out _);

        await Assert.That(renamed).IsTrue();
        await Assert.That(second).IsEqualTo(1);
        await Assert.That(_NameOf(targets, _One)).IsEqualTo("Back door");
        await Assert.That(sink.Texts).IsEquivalentTo(["Error/targets: A handler of TargetRegistry.Changed failed: handler broke"]);
    }

    [Test]
    public async Task RacingRenamesToOneNameLetExactlyOneWin()
    {
        TargetRegistry targets = _Counters();
        TargetInstanceId[] ids = [.. Enumerable.Range(1, 8).Select(static index => new TargetInstanceId("counter", Invariant(
            $"{index}")))];
        foreach (TargetInstanceId id in ids)
        {
            _ = targets.TryAdd(id, out _);
        }

        // Many rounds, each with all eight instances racing to one new name.
        List<int> winners = [];
        for (int round = 0; round < 50; round++)
        {
            string name = Invariant($"Shared {round}");
            using Barrier start = new(ids.Length);
            bool[] won = await Task.WhenAll(ids.Select(id => Task.Run(() =>
            {
                start.SignalAndWait();
                return targets.TrySetName(id, name, out _);
            })));
            winners.Add(won.Count(static ok => ok));
        }

        await Assert.That(winners.All(static count => count == 1)).IsTrue().Because(string.Join(",", winners));
    }

    [Test]
    public async Task ConcurrentRenameAndColorOfOneInstanceLoseNoChange()
    {
        TargetRegistry targets = _Counters();
        _ = targets.TryAdd(_One, new InstanceFace("Start", null), out _);

        await Task.WhenAll(
            Task.Run(() =>
            {
                for (int index = 0; index < 500; index++)
                {
                    _ = targets.TrySetName(_One, Invariant($"Name {index}"), out _);
                }
            }),
            Task.Run(() =>
            {
                for (int index = 0; index < 500; index++)
                {
                    _ = targets.TrySetColor(_One, (index % DataPalette.Count) + 1, out _);
                }
            }));
        _ = targets.TryGetFace(_One, out InstanceFace? face);

        await Assert.That(face).IsEqualTo(new InstanceFace("Name 499", (499 % DataPalette.Count) + 1));
    }

    #endregion

    #region Snapshot and kind names

    [Test]
    public async Task SnapshotOrdersByKindThenInstanceAndFiltersByKind()
    {
        TargetRegistry targets = _Registry(null, "counter", "bus");
        TargetInstanceId bus = new("bus", "9");
        _ = targets.TryAdd(_Two, out _);
        _ = targets.TryAdd(bus, out _);
        _ = targets.TryAdd(_One, new InstanceFace("Front door", 4), out _);

        TargetInstanceId[] all = [.. targets.Snapshot().Select(static row => row.Key)];
        IReadOnlyList<KeyValuePair<TargetInstanceId, InstanceFace>> counters = targets.Snapshot("counter");
        IReadOnlyList<KeyValuePair<TargetInstanceId, InstanceFace>> unknown = targets.Snapshot("nope");

        await Assert.That(all).IsEquivalentTo([bus, _One, _Two], CollectionOrdering.Matching);
        await Assert.That(counters.Select(static row => row.Key).ToArray()).IsEquivalentTo([_One, _Two],
            CollectionOrdering.Matching);
        await Assert.That(counters[0].Value).IsEqualTo(new InstanceFace("Front door", 4));
        await Assert.That(unknown).IsEmpty();
    }

    [Test]
    public async Task SnapshotOfAnEmptyRegistryIsEmpty()
    {
        TargetRegistry targets = _Counters();

        await Assert.That(targets.Snapshot()).IsEmpty();
    }

    [Test]
    public async Task KindNameOfARegisteredKindOnly()
    {
        TargetRegistry targets = _Counters();
        TextRegistry texts = new();

        bool known = targets.TryGetKindName("counter", out LocalText? name);
        bool unknown = targets.TryGetKindName("bus", out LocalText? none);

        await Assert.That(known).IsTrue();
        await Assert.That(name!.Resolve(texts, "en")).IsEqualTo("Counter"); // True above: the kind is registered.
        await Assert.That(unknown).IsFalse();
        await Assert.That(none).IsNull();
    }

    #endregion

    #region Kind resets

    /// <summary>A registry of <c>counter</c> (reset <c>test.counter.reset</c>) and <c>bus</c> (no reset); the reset of
    /// a kind
    /// nobody registered is ignored.</summary>
    /// <param name="sink">Where handler failures go.</param>
    /// <returns>The registry.</returns>
    private static TargetRegistry _WithReset(ListSink sink) => new(
        new Dictionary<string, LocalText>(StringComparer.Ordinal) { ["counter"] = LocalText.Fixed("Counter"), ["bus"] = LocalText.Fixed(
            "Bus") },
        new Dictionary<string, string>(StringComparer.Ordinal) { ["counter"] = "test.counter.reset", ["ghost"] = "test.ghost.reset" }, sink);

    [Test]
    public async Task ResetOfAKindThatDeclaresOneOnly()
    {
        TargetRegistry targets = _WithReset(new());

        bool counter = targets.TryGetReset("counter", out string? reset);
        bool bus = targets.TryGetReset("bus", out string? none);
        bool ghost = targets.TryGetReset("ghost", out string? unregistered);

        await Assert.That(counter).IsTrue();
        await Assert.That(reset).IsEqualTo("test.counter.reset");
        await Assert.That(bus).IsFalse();
        await Assert.That(none).IsNull();
        await Assert.That(ghost).IsFalse().Because("a reset of a kind nobody registered is ignored");
        await Assert.That(unregistered).IsNull();
        await Assert.That(() => targets.TryGetReset(null!, out _)).Throws<ArgumentNullException>();
        await Assert.That(() => new TargetRegistry(new Dictionary<string, LocalText>(), null!, new ListSink()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task RaiseResetReachesEveryHandlerAndReportsAThrowingOne()
    {
        ListSink sink = new();
        TargetRegistry targets = _WithReset(sink);
        List<TargetInstanceId> seen = [];
        targets.ResetDone += static (_, _) => throw new InvalidOperationException("handler boom");
        targets.ResetDone += (_, id) => seen.Add(id);

        targets.RaiseReset(_One);

        await Assert.That(seen).IsEquivalentTo([_One]);
        await Assert.That(sink.Texts).IsEquivalentTo(["Error/targets: A handler of TargetRegistry.ResetDone failed: handler boom"]);
    }

    #endregion
}
