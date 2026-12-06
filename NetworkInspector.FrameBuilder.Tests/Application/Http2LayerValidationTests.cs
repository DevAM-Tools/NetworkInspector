// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>Boundary and validation tests for the <see cref="Http2Layer"/> frame and body builders.</summary>
internal sealed class Http2LayerValidationTests
{
    #region Stream identifiers (RFC 7540 §5.1.1)

    /// <summary>Stream id 2^31-1 builds with the R bit clear; 2^31 is rejected instead of being masked to stream
    /// 0.</summary>
    [Test]
    public async Task FrameStreamIdOf2Pow31Minus1BuildsAnd2Pow31Fails()
    {
        Http2Layer layer = Http2Layer.BuildFrame(Http2FrameType.Data, 0, 0x7FFF_FFFFu, [0x42]);
        byte[] frame = new byte[layer.HeaderSize];
        layer.WriteHeader(frame);
        ArgumentOutOfRangeException? error = await Assert.That(static () => Http2Layer.BuildFrame(Http2FrameType.Data,
            0, 0x8000_0000u, []))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(Convert.ToHexString(frame)).IsEqualTo("00000100007FFFFFFF42");
        await Assert.That(error?.ParamName).IsEqualTo("streamId");
    }

    /// <summary>A GOAWAY last-stream-id above 2^31-1 is rejected; 2^31-1 builds.</summary>
    [Test]
    public async Task GoawayLastStreamIdIsBoundedTo31Bits()
    {
        byte[] body = Http2Layer.BuildGoawayBody(0x7FFF_FFFFu, 2, [0x42]);
        ArgumentOutOfRangeException? error = await Assert.That(static () => Http2Layer.BuildGoawayBody(0x8000_0000u, 0))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("7FFFFFFF0000000242");
        await Assert.That(error?.ParamName).IsEqualTo("lastStreamId");
    }

    #endregion

    #region WINDOW_UPDATE (RFC 7540 §6.9)

    /// <summary>Increments 1 and 2^31-1 build; 0 and 2^31 are rejected.</summary>
    [Test]
    [Arguments(1u, "00000001")]
    [Arguments(0x7FFF_FFFFu, "7FFFFFFF")]
    public async Task WindowUpdateIncrementInRangeBuilds(uint increment, string expectedHex)
    {
        byte[] body = Http2Layer.BuildWindowUpdateBody(increment);

        await Assert.That(Convert.ToHexString(body)).IsEqualTo(expectedHex);
    }

    /// <summary>An increment of 0 or one that sets the R bit is rejected with the parameter named.</summary>
    [Test]
    [Arguments(0u)]
    [Arguments(0x8000_0000u)]
    public async Task WindowUpdateIncrementOutOfRangeIsRejected(uint increment)
    {
        ArgumentOutOfRangeException? error = await Assert.That(() => Http2Layer.BuildWindowUpdateBody(increment))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(error?.ParamName).IsEqualTo("increment");
    }

    #endregion

    #region HPACK static index (RFC 7541 Appendix A)

    /// <summary>Indexes 1 and 61 build; 0 and 62 are rejected.</summary>
    [Test]
    [Arguments((byte)1, true)]
    [Arguments((byte)61, true)]
    [Arguments((byte)0, false)]
    [Arguments((byte)62, false)]
    public async Task HpackIndexMustAddressTheStaticTable(byte index, bool builds)
    {
        if (builds)
        {
            await Assert.That(Http2Layer.BuildHpackIndexed(index)[0]).IsEqualTo((byte)(0x80 | index));
        }
        else
        {
            ArgumentOutOfRangeException? error = await Assert.That(() => Http2Layer.BuildHpackIndexed(index))
                .Throws<ArgumentOutOfRangeException>();
            await Assert.That(error?.ParamName).IsEqualTo("staticTableIndex");
        }
    }

    #endregion

    #region SETTINGS (RFC 7540 §6.5)

    /// <summary>A null list is rejected; an empty list builds an empty body.</summary>
    [Test]
    public async Task SettingsNullIsRejectedAndEmptyBuilds()
    {
        await Assert.That(static () => Http2Layer.BuildSettingsBody(null!)).Throws<ArgumentNullException>();
        await Assert.That(Http2Layer.BuildSettingsBody().Length).IsEqualTo(0);
    }

    /// <summary>
    /// 2,796,202 settings (16,777,212 bytes) fit the 24-bit frame length and build; one more is rejected before any
    /// byte is written. Uses about 40 MB of memory.
    /// </summary>
    [Test]
    public async Task SettingsAtTheFramePayloadLimitBuildAndOneMoreFails()
    {
        (ushort id, uint value)[] settings = new (ushort id, uint value)[2_796_203];
        settings[^2] = (0x5, 0x4000);
        ArrayBufferWriter<byte> writer = new(16_777_212);

        Http2Layer.WriteSettingsBody(writer, settings.AsSpan(0, 2_796_202));
        int written = writer.WrittenCount;
        ArgumentOutOfRangeException? error = await Assert.That(() => Http2Layer.WriteSettingsBody(writer, settings))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(written).IsEqualTo(16_777_212);
        await Assert.That(Convert.ToHexString(writer.WrittenSpan[^6..])).IsEqualTo("000500004000");
        await Assert.That(writer.WrittenCount).IsEqualTo(written);
        await Assert.That(error?.ParamName).IsEqualTo("settings");
    }

    #endregion

    #region Writer twins

    /// <summary>Each HTTP/2 writer emits the bytes of its build twin.</summary>
    [Test]
    public async Task WritersMatchTheirBuildTwins()
    {
        byte[] body = [1, 2, 3];
        Http2Layer frame = Http2Layer.BuildFrame(Http2FrameType.Headers, Http2FrameFlags.EndHeaders, 3, body);
        byte[] frameBytes = new byte[frame.HeaderSize];
        frame.WriteHeader(frameBytes);

        await Assert.That(_Written(w => Http2Layer.WriteFrame(w, Http2FrameType.Headers, Http2FrameFlags.EndHeaders, 3,
            body)))
            .IsEqualTo(Convert.ToHexString(frameBytes));
        await Assert.That(_Written(static w => Http2Layer.WriteSettingsBody(w, ((ushort)3, 100u), ((ushort)4, 65535u))))
            .IsEqualTo(Convert.ToHexString(Http2Layer.BuildSettingsBody((3, 100), (4, 65535))));
        await Assert.That(_Written(static w => Http2Layer.WritePingBody(w, 0x0102030405060708)))
            .IsEqualTo(Convert.ToHexString(Http2Layer.BuildPingBody(0x0102030405060708)));
        await Assert.That(_Written(static w => Http2Layer.WriteWindowUpdateBody(w, 0x10000)))
            .IsEqualTo(Convert.ToHexString(Http2Layer.BuildWindowUpdateBody(0x10000)));
        await Assert.That(_Written(static w => Http2Layer.WriteRstStreamBody(w, 8)))
            .IsEqualTo(Convert.ToHexString(Http2Layer.BuildRstStreamBody(8)));
        await Assert.That(_Written(w => Http2Layer.WriteGoawayBody(w, 7, 1, body)))
            .IsEqualTo(Convert.ToHexString(Http2Layer.BuildGoawayBody(7, 1, body)));
        await Assert.That(_Written(static w => Http2Layer.WriteHpackIndexed(w, 2)))
            .IsEqualTo(Convert.ToHexString(Http2Layer.BuildHpackIndexed(2)));
    }

    /// <summary>A rejected writer call leaves the writer unchanged.</summary>
    [Test]
    public async Task RejectedWriterCallsWriteNothing()
    {
        ArrayBufferWriter<byte> writer = new();

        await Assert.That(() => Http2Layer.WriteFrame(writer, 0, 0, 0x8000_0000u, []))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Http2Layer.WriteWindowUpdateBody(writer, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Http2Layer.WriteGoawayBody(writer, 0x8000_0000u, 0))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Http2Layer.WriteHpackIndexed(writer, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Runs <paramref name="write"/> on a fresh writer and returns the written bytes as hex.</summary>
    /// <param name="write">Writer call under test.</param>
    /// <returns>The written bytes as upper-case hex.</returns>
    private static string _Written(Action<ArrayBufferWriter<byte>> write)
    {
        ArrayBufferWriter<byte> writer = new();
        write(writer);
        return Convert.ToHexString(writer.WrittenSpan);
    }

    #endregion
}
