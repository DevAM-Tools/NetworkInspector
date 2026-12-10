// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>Exercises the common capacity limit and the lifetime of both kinds of lazy registration.</summary>
internal sealed class LazyPopulatorRegistryTests
{
    [Test]
    [Property("Card", "TEST-FIELD-STORAGE-LAZY-CAP")]
    public async Task CapacityIsCheckedBeforeACompleteEntryIsPublished()
    {
        LazyPopulatorRegistry registry = default;
        LazyPopulator callback = static (in LazyContext _) => 0;
        object shared = new();
        bool matched = true;
        for (int i = 1; i <= LazyPopulatorRegistry.MaxEntries; i++)
        {
            bool useContainer = (i & 1) != 0;
            FieldValue value = FieldValue.NewU64((ulong)i);
            registry.EnsureCapacityForOne(useContainer);
            ushort index = registry.Add(callback, in value, useContainer ? null : shared, useContainer);
            FieldValue container = useContainer ? value : FieldValue.None;
            LazyEntry entry = registry.Take(index, in container);
            matched &= ReferenceEquals(entry.Populator, callback) && ReferenceEquals(entry.Shared, useContainer
                ? null
                : shared)
                && entry.Input.Data.TryGetAsU64(out ulong input) && input == (ulong)i;
            matched &= registry.Take(index, in container).Populator is null;
        }
        await Assert.That(matched).IsTrue();
        await Assert.ThrowsAsync<FieldAppendException>(() => Task.Run(() => registry.EnsureCapacityForOne(false)));
        await Assert.ThrowsAsync<FieldAppendException>(() => Task.Run(() => registry.EnsureCapacityForOne(true)));
    }

    [Test]
    public async Task RecycleClearsAllInputsAndRestartsBothTables()
    {
        LazyPopulatorRegistry registry = default;
        LazyPopulator callback = static (in LazyContext _) => 0;
        object shared = new();
        ushort[] slots = new ushort[18];
        for (int i = 0; i < slots.Length; i++)
        {
            bool useContainer = (i & 1) == 0;
            registry.EnsureCapacityForOne(useContainer);
            slots[i] = registry.Add(callback, FieldValue.NewString("retained"), useContainer ? null : shared, useContainer);
        }
        registry.Reset();
        bool cleared = true;
        foreach (ushort slot in slots)
        {
            LazyEntry entry = registry.Take(slot, default);
            cleared &= entry.Populator is null && entry.Shared is null && entry.Input.Equals(default(FieldValue));
        }
        registry.EnsureCapacityForOne(true);
        ushort firstShort = registry.Add(callback, FieldValue.None, null, true);
        registry.EnsureCapacityForOne(false);
        ushort firstExplicit = registry.Add(callback, FieldValue.None, shared, false);
        await Assert.That(cleared).IsTrue();
        await Assert.That(firstShort).IsEqualTo(slots[0]);
        await Assert.That(firstExplicit).IsEqualTo(slots[1]);
    }
}
