// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>
/// Regression coverage for <see cref="PduTransportMultiLayer"/> concatenated slot framing.
/// </summary>
internal sealed class PduTransportMultiLayerTests
{
    #region Slot framing

    /// <summary>
    /// Two slots (one and two payload bytes) are written back to back, each as a 4-byte big-endian PDU id, a 4-byte
    /// big-endian length and the payload; the header size is the sum of both tuples.
    /// </summary>
    [Test]
    public async Task WriteHeaderEncodesConcatenatedBigEndianTuples()
    {
        PduTransportConfigFb fb = new(
            ImmutableArray.Create(
                new PduEntry
                {
                    PduId = 0x301,
                    Name = "Alpha",
                },
                new PduEntry
                {
                    PduId = 0x302,
                    Name = "Beta",
                }));

        PduTransportMultiLayer multi = PduTransportMultiLayer.Create(
            fb,
            new PduTransportSlot
            {
                PduId = 0x0301,
                Payload = new byte[] { 0x11 },
            },
            new PduTransportSlot
            {
                PduId = 0x0302,
                Payload = new byte[] { 0x22, 0x33 },
            });

        await Assert.That(multi.HeaderSize).IsEqualTo((4 + 4 + 1) + (4 + 4 + 2))
            .Because("Concatenated header + payload sizing.");

        /*
         Heap buffer avoids CS4007: Span<byte> cannot cross await boundaries when asserting per byte.
        */
        byte[] buffer = new byte[multi.HeaderSize];
        multi.WriteHeader(buffer);

        int offset = 0;
        /*
         Slot 1: BE id 4B, BE len 4B, payload
        */
        uint id1 = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(offset, 4));
        await Assert.That((int)id1).IsEqualTo(0x0301);

        offset += 4;

        uint len1 = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(offset, 4));
        await Assert.That((int)len1).IsEqualTo(1);

        offset += 4;
        byte payload1 = buffer[offset];
        offset += 1;
        await Assert.That(payload1).IsEqualTo((byte)0x11);

        uint id2 = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(offset, 4));
        await Assert.That((int)id2).IsEqualTo(0x0302);

        offset += 4;

        uint len2 = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(offset, 4));
        await Assert.That((int)len2).IsEqualTo(2);

        offset += 4;

        byte payload2a = buffer[offset];
        byte payload2b = buffer[offset + 1];
        await Assert.That(payload2a).IsEqualTo((byte)0x22);
        await Assert.That(payload2b).IsEqualTo((byte)0x33);
    }

    #endregion

    #region Field-width validation

    /// <summary>
    /// Asserts that <see cref="PduTransportMultiLayer.Create"/> rejects <paramref name="slots"/> for parameter
    /// <c>slots</c>.
    /// </summary>
    /// <param name="config">Configuration with the field widths.</param>
    /// <param name="slots">Slots under test.</param>
    /// <returns>A task that completes when the assertion ran.</returns>
    private static async Task _AssertSlotsRejected(PduTransportConfigFb config, params PduTransportSlot[] slots)
    {
        ArgumentOutOfRangeException? error = await Assert.That(() => PduTransportMultiLayer.Create(config, slots))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(error?.ParamName).IsEqualTo("slots");
    }

    /// <summary>The largest 1-byte id and the largest 1-byte payload length are written exactly.</summary>
    [Test]
    public async Task CreateMaximumOneByteIdAndLengthBuild()
    {
        PduTransportMultiLayer multi = PduTransportMultiLayer.Create(
            new PduTransportConfigFb(1, 1, []),
            new PduTransportSlot(0xFF, new byte[255]));
        byte[] buffer = new byte[multi.HeaderSize];

        multi.WriteHeader(buffer);

        await Assert.That(multi.HeaderSize).IsEqualTo(1 + 1 + 255);
        await Assert.That(Convert.ToHexString(buffer, 0, 2)).IsEqualTo("FFFF");
    }

    /// <summary>A slot id one above the 1-byte and 2-byte maxima is rejected instead of truncated.</summary>
    [Test]
    public async Task CreateSlotIdAboveWidthThrows()
    {
        await _AssertSlotsRejected(new PduTransportConfigFb(1, 4, []), new PduTransportSlot(0x100, new byte[1]));
        await _AssertSlotsRejected(new PduTransportConfigFb(2, 4, []), new PduTransportSlot(0x1_0000, new byte[1]));
    }

    /// <summary>The second slot is validated too: its oversize payload is rejected.</summary>
    [Test]
    public async Task CreateSecondSlotPayloadAboveLengthWidthThrows()
    {
        await _AssertSlotsRejected(
            new PduTransportConfigFb(4, 1, []),
            new PduTransportSlot(1, new byte[1]),
            new PduTransportSlot(2, new byte[256]));
    }

    /// <summary>A total size above <see cref="int.MaxValue"/> throws instead of wrapping negative.</summary>
    [Test]
    public async Task CreateTotalAboveIntMaxValueThrowsOverflow()
    {
        // Two 1.1 GB views of a manager that never allocates: Create reads only the lengths.
        ReadOnlyMemory<byte> large = new LengthOnlyMemoryManager().CreateMemoryOfLength(1_100_000_000);
        PduTransportConfigFb config = new(4, 4, []);

        await Assert.That(
                () => PduTransportMultiLayer.Create(
                    config, new PduTransportSlot(1, large), new PduTransportSlot(2, large)))
            .Throws<OverflowException>();
    }

    /// <summary>
    /// Memory manager that hands out views of any length without backing storage, so a test can pass
    /// huge payload lengths to code that reads only <see cref="ReadOnlyMemory{T}.Length"/>.  Any access to
    /// the bytes throws.
    /// </summary>
    private sealed class LengthOnlyMemoryManager : MemoryManager<byte>
    {
        /// <summary>Creates a view that reports <paramref name="length"/> bytes.</summary>
        /// <param name="length">Reported length in bytes.</param>
        /// <returns>The view; its bytes are inaccessible.</returns>
        public ReadOnlyMemory<byte> CreateMemoryOfLength(int length) => CreateMemory(length);

        /// <inheritdoc />
        /// <exception cref="NotSupportedException">Always: the manager has no storage.</exception>
        public override Span<byte> GetSpan() => throw new NotSupportedException("Length-only memory has no bytes.");

        /// <inheritdoc />
        /// <exception cref="NotSupportedException">Always: the manager has no storage.</exception>
        public override MemoryHandle Pin(int elementIndex = 0)
            => throw new NotSupportedException("Length-only memory has no bytes.");

        /// <inheritdoc />
        public override void Unpin()
        {
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
        }
    }

    #endregion
}
