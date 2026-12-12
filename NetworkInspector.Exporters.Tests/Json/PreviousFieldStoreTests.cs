// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Json;

/// <summary>
/// <see cref="PreviousFieldValueStore"/>: same-as-previous flags for typed values and texts, the dictionary
/// representation above the dense threshold, string-backed storage, and the guard of its constructor.
/// </summary>
internal sealed class PreviousFieldStoreTests
{
    private const int _FieldId = 4;

    [Test]
    [Arguments(8)]
    [Arguments(5000)]
    public async Task StoredTextsAreStringBacked(int fieldCount)
    {
        PreviousFieldValueStore store = new(fieldCount);
        FieldValueData value = FieldValueData.NewU64(1);

        _ = store.CompareAndUpdate(_FieldId, true, in value, "repr", "text");
        _ = store.CompareAndUpdate(_FieldId, true, in value, "repr", "text");
        bool found = store.TryGetStoredTexts(_FieldId, out string? representation, out string? text);

        await Assert.That(found).IsTrue();
        await Assert.That(representation).IsEqualTo("repr");
        await Assert.That(text).IsEqualTo("text");
    }

    [Test]
    public async Task OutOfRangeFieldIdsStoreStringBackedTexts()
    {
        PreviousFieldValueStore store = new(2);
        FieldValueData value = FieldValueData.NewU64(1);

        _ = store.CompareAndUpdate(99, true, in value, "repr", "text");
        bool found = store.TryGetStoredTexts(99, out string? representation, out string? text);

        await Assert.That(found).IsTrue();
        await Assert.That(representation).IsEqualTo("repr");
        await Assert.That(text).IsEqualTo("text");
    }

    [Test]
    [Arguments(8)]
    [Arguments(5000)]
    public async Task FlagsFollowTheTextsWhetherTheyAreRepeatedOrChanged(int fieldCount)
    {
        PreviousFieldValueStore store = new(fieldCount);
        FieldValueData value = FieldValueData.NewU64(1);

        uint first = store.CompareAndUpdate(_FieldId, true, in value, "repr", "text");
        uint same = store.CompareAndUpdate(_FieldId, true, in value, "repr", "text");
        uint changed = store.CompareAndUpdate(_FieldId, true, in value, "other", null);

        await Assert.That(first).IsEqualTo(0u);
        await Assert.That(same).IsEqualTo(SameFlags.FieldSameValue | SameFlags.FieldSameCustomRepresentation | SameFlags
            .FieldSameCustomText);
        await Assert.That(changed).IsEqualTo(SameFlags.FieldSameValue);
    }

    /// <summary>
    /// A <c>fieldCount</c> above the dense threshold (2048) selects the dictionary representation, which must still
    /// detect same-as-previous values.
    /// </summary>
    [Test]
    public async Task SparseModeDetectsSameAsPrevious()
    {
        PreviousFieldValueStore store = new(4096);
        int fieldId = 3000;
        FieldValueData hello = FieldValueData.NewString("hello");

        // First call: nothing stored yet, no same flags. Second call with the same value: the value is flagged.
        uint first = store.CompareAndUpdate(fieldId, true, in hello, null, null);
        uint second = store.CompareAndUpdate(fieldId, true, in hello, null, null);

        await Assert.That((first & SameFlags.FieldSameValue) != 0).IsFalse();
        await Assert.That((second & SameFlags.FieldSameValue) != 0).IsTrue();
    }

    [Test]
    public async Task SparseModeDetectsValueChange()
    {
        PreviousFieldValueStore store = new(4096);
        int fieldId = 3000;
        FieldValueData hello = FieldValueData.NewString("hello");
        FieldValueData world = FieldValueData.NewString("world");

        _ = store.CompareAndUpdate(fieldId, true, in hello, null, null);
        uint flags = store.CompareAndUpdate(fieldId, true, in world, null, null);

        await Assert.That((flags & SameFlags.FieldSameValue) != 0).IsFalse();
    }

    [Test]
    public async Task SparseModeResetClearsPreviousValues()
    {
        PreviousFieldValueStore store = new(4096);
        int fieldId = 3000;
        FieldValueData hello = FieldValueData.NewString("hello");
        _ = store.CompareAndUpdate(fieldId, true, in hello, null, null);

        store.Reset();

        // After the reset the value appears new again.
        uint flags = store.CompareAndUpdate(fieldId, true, in hello, null, null);
        await Assert.That((flags & SameFlags.FieldSameValue) != 0).IsFalse();
    }

    [Test]
    [Arguments(-1)]
    [Arguments(int.MinValue)]
    public async Task ANegativeFieldCountIsRefusedAndNamed(int fieldCount)
    {
        await Assert.That(() => new PreviousFieldValueStore(fieldCount))
            .Throws<ArgumentOutOfRangeException>()
            .WithMessageContaining("fieldCount");
    }
}
