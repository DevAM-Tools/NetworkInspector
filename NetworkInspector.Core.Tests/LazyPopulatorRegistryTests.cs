// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core.Tests;

/// <summary>One writer fills the registry. Once published, claim owners take distinct slots in parallel.</summary>
internal sealed class LazyPopulatorRegistryTests
{
    [Test]
    public async Task ParseWriterRegistersUpToTheSlotLimitAndReadersTakeDistinctDelegates()
    {
        LazyPopulatorRegistry registry = default;
        LazyPopulator[] delegates = new LazyPopulator[FieldBody.LazyIndexMaterializingBit - 1];
        bool ordered = true;
        for (int i = 0; i < delegates.Length; i++)
        {
            int value = i;
            delegates[i] = (in MutField _) => value;
            ordered &= registry.TryAdd(delegates[i], out ushort index) && index == i + 1;
        }

        bool overflow = registry.TryAdd(delegates[0], out ushort refused);
        bool[] matched = new bool[delegates.Length];
        Parallel.For(0, matched.Length, i =>
        {
            matched[i] = ReferenceEquals(registry.Take((ushort)(i + 1)), delegates[i]);
        });

        await Assert.That(ordered).IsTrue();
        await Assert.That(overflow).IsFalse();
        await Assert.That(refused).IsEqualTo((ushort)0);
        await Assert.That(matched.All(static match => match)).IsTrue();
    }

    [Test]
    public async Task GrowthAndRecycleReleaseCapturedStateAndReuseTheTable()
    {
        LazyPopulatorRegistry registry = default;
        LazyPopulator populator = static (in MutField _) => 0;
        _ = registry.TryAdd(populator, out _);
        LazyPopulator[] table = _Table(registry);
        int offset = (int)typeof(LazyPopulatorRegistry).GetField("_Offset", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!;
        for (int i = 1; i <= 8; i++)
        {
            _ = registry.TryAdd(populator, out _);
        }

        bool releasedSlab = table.AsSpan(offset, 8).ToArray().All(static entry => entry is null);
        LazyPopulator[] grown = _Table(registry);
        registry.Reset();
        bool cleared = grown.All(static entry => entry is null);
        _ = registry.TryAdd(populator, out ushort first);

        await Assert.That(releasedSlab).IsTrue();
        await Assert.That(cleared).IsTrue();
        await Assert.That(ReferenceEquals(grown, _Table(registry))).IsTrue();
        await Assert.That(first).IsEqualTo((ushort)1);
    }

    private static LazyPopulator[] _Table(LazyPopulatorRegistry registry) =>
        (LazyPopulator[])typeof(LazyPopulatorRegistry).GetField("_Table", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!;
}
