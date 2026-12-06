// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The slot hash of a message key.</summary>
internal sealed class MessageKeyHashTests
{
    [Test]
    public async Task SplitPointChangesHash()
    {
        ulong first = MessageKeyHash.Compute(MessageType.Info, "ab", null, "c", null, null, MessageKeyHash.SlotSeed);
        ulong second = MessageKeyHash.Compute(MessageType.Info, "a", null, "bc", null, null, MessageKeyHash.SlotSeed);

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task NoExceptionDiffersFromEmptyException()
    {
        ulong none = MessageKeyHash.Compute(MessageType.Error, "s", null, "t", null, null, MessageKeyHash.SlotSeed);
        ulong empty = MessageKeyHash.Compute(MessageType.Error, "s", null, "t", string.Empty, string.Empty, MessageKeyHash
            .SlotSeed);

        await Assert.That(none).IsNotEqualTo(empty);
    }

    [Test]
    public async Task NoInstanceEmptyInstanceAndTwoInstancesHashApart()
    {
        ulong none = MessageKeyHash.Compute(MessageType.Info, "s", null, "t", null, null, MessageKeyHash.SlotSeed);
        ulong empty = MessageKeyHash.Compute(MessageType.Info, "s", string.Empty, "t", null, null, MessageKeyHash
            .SlotSeed);
        ulong one = MessageKeyHash.Compute(MessageType.Info, "s", "counter:1", "t", null, null, MessageKeyHash.SlotSeed);
        ulong two = MessageKeyHash.Compute(MessageType.Info, "s", "counter:2", "t", null, null, MessageKeyHash.SlotSeed);
        ulong oneAgain = MessageKeyHash.Compute(MessageType.Info, "s", "counter:1", "t", null, null, MessageKeyHash.SlotSeed);

        await Assert.That(new[] { none, empty, one, two }.Distinct().Count()).IsEqualTo(4);
        await Assert.That(oneAgain).IsEqualTo(one);
    }

    [Test]
    public async Task EqualKeysHashEquallyAndSeedsDiffer()
    {
        string text = new('x', 13);
        ulong first = MessageKeyHash.Compute(MessageType.Warning, "s", null, text, "T", "m", MessageKeyHash.SlotSeed);
        ulong second = MessageKeyHash.Compute(MessageType.Warning, "s", null, new string('x', 13), "T", "m", MessageKeyHash
            .SlotSeed);
        ulong seeded = MessageKeyHash.Compute(MessageType.Warning, "s", null, text, "T", "m", MessageKeyHash.SecondSeed);
        ulong typed = MessageKeyHash.Compute(MessageType.Error, "s", null, text, "T", "m", MessageKeyHash.SlotSeed);

        await Assert.That(first).IsEqualTo(second);
        await Assert.That(seeded).IsNotEqualTo(first);
        await Assert.That(typed).IsNotEqualTo(first);
    }

    [Test]
    public async Task IdentityHoldsTheSlotHashHighAndTheSecondHashLow()
    {
        UInt128 identity = MessageKeyHash.Identity(0x0123456789ABCDEF, 0xFEDCBA9876543210);
        UInt128 swapped = MessageKeyHash.Identity(0xFEDCBA9876543210, 0x0123456789ABCDEF);

        await Assert.That((ulong)(identity >> 64)).IsEqualTo(0x0123456789ABCDEFUL);
        await Assert.That((ulong)identity).IsEqualTo(0xFEDCBA9876543210UL);
        await Assert.That(swapped).IsNotEqualTo(identity);
    }
}
