// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Styling;

/// <summary>Code tests of the color arithmetic: the two hex forms, luminance, contrast, and channel spread.</summary>
public sealed class ColorMathTests
{
    [Test]
    [Arguments("#abc", 0xaa, 0xbb, 0xcc)]
    [Arguments("#ABC", 0xaa, 0xbb, 0xcc)]
    [Arguments("#000", 0, 0, 0)]
    [Arguments("#fff", 255, 255, 255)]
    [Arguments("#4da3ff", 0x4d, 0xa3, 0xff)]
    [Arguments("#4DA3FF", 0x4d, 0xa3, 0xff)]
    public async Task HexFormsAreRead(string text, int red, int green, int blue)
    {
        bool parsed = ColorMath.TryParseHex(text, out (byte R, byte G, byte B) color);

        await Assert.That(parsed).IsTrue();
        await Assert.That(((int)color.R, (int)color.G, (int)color.B)).IsEqualTo((red, green, blue));
    }

    [Test]
    [Arguments("")]
    [Arguments("#")]
    [Arguments("#12")]
    [Arguments("#ffff")]
    [Arguments("#12345")]
    [Arguments("#1234567")]
    [Arguments("abcdefg")]
    [Arguments("red")]
    [Arguments(" #fff")]
    [Arguments("#gff")]
    [Arguments("#ffg")]
    [Arguments("#g00000")]
    [Arguments("#00000g")]
    [Arguments("#+1ffff")]
    [Arguments("rgb(1, 2, 3)")]
    public async Task OtherTextIsNoColor(string text)
    {
        bool parsed = ColorMath.TryParseHex(text, out (byte R, byte G, byte B) color);

        await Assert.That(parsed).IsFalse();
        await Assert.That(color).IsEqualTo(((byte)0, (byte)0, (byte)0));
    }

    [Test]
    public async Task NullIsNoColor() => await Assert.That(ColorMath.TryParseHex(null, out _)).IsFalse();

    [Test]
    public async Task LuminanceRunsFromBlackToWhite()
    {
        // 10 of 255 lies below the 0.03928 knee (linear part), 11 above it (power part).
        double atKnee = ColorMath.Luminance((10, 10, 10));
        double aboveKnee = ColorMath.Luminance((11, 11, 11));

        await Assert.That(ColorMath.Luminance((0, 0, 0))).IsEqualTo(0);
        await Assert.That(ColorMath.Luminance((255, 255, 255))).IsEqualTo(1).Within(1e-12);
        await Assert.That(atKnee).IsEqualTo(10 / 255.0 / 12.92).Within(1e-12);
        await Assert.That(aboveKnee).IsEqualTo(Math.Pow(((11 / 255.0) + 0.055) / 1.055, 2.4)).Within(1e-12);
    }

    [Test]
    public async Task LuminanceWeighsGreenMost()
    {
        await Assert.That(ColorMath.Luminance((255, 0, 0))).IsEqualTo(0.2126).Within(1e-12);
        await Assert.That(ColorMath.Luminance((0, 255, 0))).IsEqualTo(0.7152).Within(1e-12);
        await Assert.That(ColorMath.Luminance((0, 0, 255))).IsEqualTo(0.0722).Within(1e-12);
    }

    [Test]
    public async Task ContrastIsTheLighterOverTheDarkerInEitherOrder()
    {
        double blackOnWhite = ColorMath.Contrast((0, 0, 0), (255, 255, 255));
        double whiteOnBlack = ColorMath.Contrast((255, 255, 255), (0, 0, 0));
        double same = ColorMath.Contrast((0x4d, 0xa3, 0xff), (0x4d, 0xa3, 0xff));

        await Assert.That(blackOnWhite).IsEqualTo(21).Within(1e-9);
        await Assert.That(whiteOnBlack).IsEqualTo(blackOnWhite);
        await Assert.That(same).IsEqualTo(1);
    }

    [Test]
    [Arguments(0x88, 0x88, 0x88, 0)]
    [Arguments(255, 0, 0, 255)]
    [Arguments(0, 0, 255, 255)]
    [Arguments(0x4d, 0xa3, 0xff, 178)]
    [Arguments(0x40, 0xc0, 0xc0, 128)]
    [Arguments(0xc0, 0x40, 0xc0, 128)]
    public async Task SpreadIsTheLargestMinusTheSmallestChannel(int red, int green, int blue, int spread) =>
        await Assert.That(ColorMath.ChannelSpread((checked((byte)red), checked((byte)green), checked((byte)blue))))
            .IsEqualTo(spread);
}
