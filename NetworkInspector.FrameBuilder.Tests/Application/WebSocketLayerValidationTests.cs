// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Application;

/// <summary>Opcode and control-frame validation of <see cref="WebSocketLayer"/> (RFC 6455 §5.2, §5.5).</summary>
internal sealed class WebSocketLayerValidationTests
{
    #region Frame encoding

    /// <summary>Encodes one frame and returns its bytes as hex.</summary>
    /// <param name="payloadLength">Payload length; the payload bytes are zero.</param>
    /// <param name="opcode">Frame opcode.</param>
    /// <param name="options">Frame options.</param>
    /// <returns>The first header bytes and payload as hex.</returns>
    private static string _Frame(int payloadLength, byte opcode, WebSocketFrameOptions options)
    {
        ArrayBufferWriter<byte> writer = new();
        new WebSocketLayer(new byte[payloadLength], opcode, options).WriteStream(writer);
        return Convert.ToHexString(writer.WrittenSpan);
    }

    #endregion

    #region Opcode (RFC 6455 §5.2)

    /// <summary>Opcode 0x0F builds in the low nibble; 0x10 is rejected instead of overwriting FIN and RSV
    /// bits.</summary>
    [Test]
    public async Task OpcodeOf0x0FBuildsAnd0x10Fails()
    {
        string frame = _Frame(0, 0x0F, default);
        ArgumentOutOfRangeException? error = await Assert.That(static () => new WebSocketLayer(ReadOnlyMemory<byte>
            .Empty, 0x10))
            .Throws<ArgumentOutOfRangeException>();

        await Assert.That(frame).IsEqualTo("8F00");
        await Assert.That(error?.ParamName).IsEqualTo("opcode");
    }

    #endregion

    #region Control frames (RFC 6455 §5.5)

    /// <summary>A control frame of 125 bytes builds; 126 bytes are rejected with the payload named.</summary>
    [Test]
    [Arguments(WebSocketOpcode.Ping)]
    [Arguments(WebSocketOpcode.Pong)]
    [Arguments(WebSocketOpcode.Close)]
    public async Task ControlPayloadOf125BuildsAnd126Fails(byte opcode)
    {
        string frame = _Frame(125, opcode, default);
        ArgumentException? error = await Assert.That(() => new WebSocketLayer(new byte[126], opcode))
            .Throws<ArgumentException>();

        await Assert.That(frame[..4]).IsEqualTo(Invariant($"{0x80 | opcode:X2}7D"));
        await Assert.That(error?.ParamName).IsEqualTo("payload");
    }

    /// <summary>A control frame without FIN is rejected unless the malformed opt-in is set.</summary>
    [Test]
    public async Task FragmentedControlFrameNeedsTheOptIn()
    {
        WebSocketFrameOptions noFin = new(Fin: false);

        await Assert.That(() => new WebSocketLayer(ReadOnlyMemory<byte>.Empty, WebSocketOpcode.Close, noFin))
            .Throws<ArgumentException>();
        await Assert.That(_Frame(0, WebSocketOpcode.Close, noFin with { AllowMalformedControlFrame = true })).IsEqualTo(
            "0800");
    }

    /// <summary>With the opt-in, an oversized ping builds with the 16-bit extended length a parser test
    /// needs.</summary>
    [Test]
    public async Task OversizedControlFrameBuildsWithTheOptIn()
    {
        string frame = _Frame(126, WebSocketOpcode.Ping, new WebSocketFrameOptions { AllowMalformedControlFrame =
            true });

        await Assert.That(frame[..8]).IsEqualTo("897E007E");
    }

    /// <summary>Data frames keep any length and may omit FIN; the control rules do not touch them.</summary>
    [Test]
    [Arguments(WebSocketOpcode.Text)]
    [Arguments(WebSocketOpcode.Binary)]
    [Arguments(WebSocketOpcode.Continuation)]
    public async Task DataFramesIgnoreTheControlRules(byte opcode)
    {
        string frame = _Frame(200, opcode, new WebSocketFrameOptions(Fin: false));

        await Assert.That(frame[..8]).IsEqualTo(Invariant($"{opcode:X2}7E00C8"));
    }

    /// <summary>The opt-in defaults to off for <c>new()</c> and <c>default</c>.</summary>
    [Test]
    public async Task MalformedControlFrameOptInDefaultsToOff()
    {
        WebSocketFrameOptions created = new();
        WebSocketFrameOptions zeroed = default;

        await Assert.That(created.AllowMalformedControlFrame).IsFalse();
        await Assert.That(zeroed.AllowMalformedControlFrame).IsFalse();
    }

    #endregion
}
