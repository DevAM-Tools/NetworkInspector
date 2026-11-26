// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>Wire boundaries, constant signals and ownership of reusable Signal Message layers.</summary>
internal sealed class SignalMessageEncodingTests
{
    [Test, Property("Card", "TEST-SIGNAL-ENCODE")]
    [Arguments(9223372036854775808d, 0x8000000000000000UL)]
    [Arguments(9223372036854777856d, 0x8000000000000800UL)]
    [Arguments(-1d, ulong.MaxValue)]
    public async Task Unsigned64PhysicalValuesKeepTheirWireBits(double physical, ulong expected)
    {
        SignalMessageLayout layout = new() { ByteLength = 8, Signals = [new("v", "V", 0, 64, SignalEndian.Little, 1, 0, "")] };
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).Set("v", physical);
        byte[] bytes = new byte[8];
        new SignalMessageLayer(layout, values).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes)).IsEqualTo(expected);

        values.SetRaw("v", ulong.MaxValue);
        new SignalMessageLayer(layout, values).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes)).IsEqualTo(ulong.MaxValue);
    }

    [Test]
    [Arguments(SignalEndian.Little, 0, 32, "FFFFFFFF")]
    [Arguments(SignalEndian.Big, 7, 32, "FFFFFFFF")]
    [Arguments(SignalEndian.Little, 7, 64, "80FFFFFFFFFFFFFF7F")]
    [Arguments(SignalEndian.Big, 0, 64, "01FFFFFFFFFFFFFFFE")]
    public async Task SignalFitsExactlyAndOneByteShortIsRejected(SignalEndian endian, int startBit, int width, string wireHex)
    {
        SignalSpec signal = new("v", "V", startBit, width, endian, 1, 0, "") { ValueEncoding = SignalValueEncoding.Float };
        int length = wireHex.Length / 2;
        SignalMessageLayout layout = new() { Signals = [signal], ByteLength = length };
        SignalMessageLayer layer = new(layout, SignalMessageValueSet.For(layout).SetRaw("v", ulong.MaxValue));
        byte[] bytes = new byte[length];
        layer.WriteHeader(bytes);
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo(wireHex);

        SignalMessageLayout shortLayout = new() { ByteLength = length - 1, Signals = [signal] };
        await Assert.That(() => new SignalMessageLayer(shortLayout, SignalMessageValueSet.For(shortLayout))).Throws<ArgumentException>();
    }

    [Test]
    public async Task SelectorAndInactiveGroupMustFitTheDeclaredPayload()
    {
        SignalMessageLayout selectorTooLong = new()
        {
            Mux = new("m", "M", 7, 64, SignalEndian.Little),
            MuxGroups = [new(0)],
            ByteLength = 8,
        };
        SignalMessageLayout groupTooLong = new()
        {
            ByteLength = 8,
            Mux = new("m", "M", 0, 1, SignalEndian.Little),
            MuxGroups = [new(0), new(1) { Signals = [new("v", "V", 0, 64, SignalEndian.Big, 1, 0, "")] }],
        };
        foreach (SignalMessageLayout layout in new[] { selectorTooLong, groupTooLong })
        {
            SignalMessageValueSet values = SignalMessageValueSet.For(layout).SetRaw("m", 0);
            await Assert.That(() => new SignalMessageLayer(layout, values)).Throws<ArgumentException>();
        }
    }

    [Test]
    [Arguments(SignalValueEncoding.Unsigned)]
    [Arguments(SignalValueEncoding.Signed)]
    [Arguments(SignalValueEncoding.Float)]
    public async Task ConstantSignalAcceptsItsOffsetAndExplicitBits(SignalValueEncoding encoding)
    {
        SignalSpec signal = new("v", "V", 0, 32, SignalEndian.Little, 0, 5, "") { ValueEncoding = encoding };
        SignalMessageLayout layout = new() { ByteLength = 4, Signals = [signal] };
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).Set("v", 7);
        await Assert.That(() => new SignalMessageLayer(layout, values)).Throws<InvalidOperationException>();

        byte[] bytes = [0xFF, 0xFF, 0xFF, 0xFF];
        new SignalMessageLayer(layout, values.Set("v", 5)).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes)).IsEqualTo(0u);
        new SignalMessageLayer(layout, values.SetRaw("v", 0x3F800000)).WriteHeader(bytes);
        await Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes)).IsEqualTo(0x3F800000u);
    }

    [Test]
    public async Task LayersOwnTheirBytesAcrossParallelWritesAndCallerUpdates()
    {
        SignalMessageLayout layout = new() { ByteLength = 2, Signals = [new("v", "V", 0, 8, SignalEndian.Little, 1, 0, "")] };
        SignalMessageValueSet values = SignalMessageValueSet.For(layout).SetRaw("v", 255);
        SignalMessageLayer original = new(layout, values);
        SignalMessageLayer updated = new(layout, values.SetRaw("v", 2));
        byte[] source = [0x55];
        SignalMessageLayer raw = SignalMessageLayer.FromRawBytes(source);
        source[0] = 0;

        string[] results = new string[16];
        Parallel.For(0, results.Length, i =>
        {
            byte[] output = [0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA];
            original.WriteHeader(output);
            updated.WriteHeader(output.AsSpan(2));
            raw.WriteHeader(output.AsSpan(4));
            results[i] = Convert.ToHexString(output);
        });
        await Assert.That(results.All(bytes => bytes == "FF00020055AA")).IsTrue();

        byte[] tooShort = [0xAA];
        await Assert.That(() => original.WriteHeader(tooShort)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(tooShort[0]).IsEqualTo((byte)0xAA);
    }
}
