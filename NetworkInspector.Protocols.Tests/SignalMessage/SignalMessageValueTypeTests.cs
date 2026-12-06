// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Protocols.Tests.SignalMessage;

/// <summary>
/// The optional <c>value_type</c> of a signal (unsigned, signed, float): compiler validation, value-name keys per type,
/// the
/// precision of the field text (signal step and optional <c>significant_digits</c>), and the decoded value, raw child,
/// and
/// text of each type on a parsed frame.
/// </summary>
internal sealed class SignalMessageValueTypeTests
{
    #region Compile: value_type

    [Test, Property("Card", "TEST-SIGNAL-LEGACY")]
    [Arguments("")]
    [Arguments("\"value_type\": null,")]
    public async Task MissingAndNullTypesRegisterUnsignedEightBitSignals(string typeProperty)
    {
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Count", "start_bit": 0, "bit_length": 8, "byte_order": "little_endian",""",
            typeProperty + """ "value_names": { "255": "Full" } }""",
            [0xFF],
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", 255);
                await ProtocolTestHelper.AssertU64Field(stack, packet, "vt.s.raw", 255);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Count: 255.00 (255) [Full]");
            });
    }

    [Test]
    public async Task OversizedValueMapIsRefusedBeforeConvertingTheFirstKey()
    {
        SignalFieldConfig signal = _Signal("signed");
        signal.ValueNames = new Dictionary<string, string> { ["invalid"] = "First" };
        for (int i = 0; i < 8; i++)
        {
            signal.ValueNames.Add(i.ToString(CultureInfo.InvariantCulture), "Named");
        }

        (CompiledSignalMessage message, List<SettingsLoadWarning> warnings) = _Compile(signal);
        await Assert.That(message.StaticSignals.Length).IsEqualTo(0);
        await Assert.That(warnings.Single().Message).Contains("Enum value count 9 exceeds max_enum_values (8).");
    }

    [Test, Property("Card", "TEST-SIGNAL-LEGACY")]
    public async Task MissingValueTypeCompilesAsUnsigned()
    {
        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(_Signal(valueType: null));

        await Assert.That(warnings.Count).IsEqualTo(0);
        await Assert.That(compiled.StaticSignals.Single().ValueType).IsEqualTo(SignalValueType.Unsigned);
    }

    [Test]
    [Arguments("")]
    [Arguments("int")]
    [Arguments("uint")]
    public async Task UnknownValueTypeSkipsTheSignalWithAWarning(string valueType)
    {
        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(_Signal(valueType: valueType));

        await Assert.That(compiled.StaticSignals.Length).IsEqualTo(0);
        await Assert.That(warnings.Any(w => w.Message.Contains("value_type", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    [Arguments("unsigned", SignalValueType.Unsigned)]
    [Arguments("Signed", SignalValueType.Signed)]
    [Arguments("FLOAT", SignalValueType.Float)]
    public async Task ValueTypeIsReadCaseInsensitively(string valueType, SignalValueType expected)
    {
        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(_Signal(valueType: valueType,
            bitLength: 32));

        await Assert.That(warnings.Count).IsEqualTo(0);
        await Assert.That(compiled.StaticSignals[0].ValueType).IsEqualTo(expected);
    }

    [Test]
    [Arguments(16)]
    [Arguments(31)]
    [Arguments(63)]
    public async Task FloatOfAWidthOtherThan32Or64SkipsTheSignal(int bitLength)
    {
        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(_Signal("float", bitLength));

        await Assert.That(compiled.StaticSignals.Length).IsEqualTo(0);
        await Assert.That(warnings.Any(w => w.Message.Contains("bit_length 32 or 64", StringComparison.Ordinal))).IsTrue();
    }

    [Test]
    public async Task FloatWithValueNamesSkipsTheSignal()
    {
        SignalFieldConfig signal = _Signal("float", 32);
        signal.ValueNames = new Dictionary<string, string> { ["0"] = "Zero" };

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal);

        await Assert.That(compiled.StaticSignals.Length).IsEqualTo(0);
        await Assert.That(warnings.Any(w => w.Message.Contains("not supported for value_type 'float'", StringComparison.Ordinal)))
            .IsTrue();
    }

    #endregion

    #region Compile: value_names keys

    [Test]
    [Arguments("-1", 0xFFUL)]
    [Arguments("-128", 0x80UL)]
    [Arguments("127", 0x7FUL)]
    [Arguments("0", 0x00UL)]
    public async Task SignedValueNameKeyNamesItsTwosComplementPattern(string key, ulong pattern)
    {
        SignalFieldConfig signal = _Signal("signed", 8);
        signal.ValueNames = new Dictionary<string, string> { [key] = "Named" };

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal);

        await Assert.That(warnings.Count).IsEqualTo(0);
        await Assert.That(compiled.StaticSignals[0].Enums.TryGetName(pattern, out string? name)).IsTrue();
        await Assert.That(name).IsEqualTo("Named");
    }

    [Test]
    [Arguments("128")]
    [Arguments("-129")]
    [Arguments("255")]
    public async Task SignedValueNameKeyOutsideTheSignedRangeSkipsTheSignal(string key)
    {
        SignalFieldConfig signal = _Signal("signed", 8);
        signal.ValueNames = new Dictionary<string, string> { [key] = "X" };

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal);

        await Assert.That(compiled.StaticSignals.Length).IsEqualTo(0);
        await Assert.That(warnings.Any(w => w.Message.Contains("outside the signed range -128..127", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task SignedSixtyFourBitKeysCoverTheWholeLongRange()
    {
        SignalFieldConfig signal = _Signal("signed", 64);
        signal.ValueNames = new Dictionary<string, string>
        {
            ["-9223372036854775808"] = "Min",
            ["9223372036854775807"] = "Max",
        };

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal, byteLength: 8);

        await Assert.That(warnings.Count).IsEqualTo(0);
        await Assert.That(compiled.StaticSignals[0].Enums.TryGetName(0x8000000000000000UL, out string? min)).IsTrue();
        await Assert.That(min).IsEqualTo("Min");
    }

    [Test]
    public async Task UnsignedValueNameKeyMayNotBeNegative()
    {
        SignalFieldConfig signal = _Signal("unsigned", 8);
        signal.ValueNames = new Dictionary<string, string> { ["-1"] = "X" };

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal);

        await Assert.That(compiled.StaticSignals.Length).IsEqualTo(0);
        await Assert.That(warnings.Any(w => w.Message.Contains("invalid value_names key '-1'", StringComparison.Ordinal))).IsTrue();
    }

    #endregion

    #region Compile: precision of the field text

    [Test]
    [Arguments("unsigned", 1.0, 0.0, (byte)0)]
    [Arguments("unsigned", 0.1, 0.0, (byte)1)]
    [Arguments("signed", 0.25, -40.0, (byte)2)]
    [Arguments("unsigned", 0.001, 0.0, (byte)3)]
    [Arguments("unsigned", 1.0, 0.5, (byte)1)]
    [Arguments("unsigned", 1e-16, 0.0, SignalInfo.NoResolution)]
    [Arguments("unsigned", 1.0 / 3.0, 0.0, SignalInfo.NoResolution)]
    [Arguments("float", 0.1, 0.0, SignalInfo.NoResolution)]
    public async Task ResolutionFollowsFactorAndOffset(string valueType, double factor, double offset, byte expected)
    {
        SignalFieldConfig signal = _Signal(valueType, 32);
        signal.Factor = factor;
        signal.Offset = offset;

        (CompiledSignalMessage compiled, _) = _Compile(signal);

        await Assert.That(compiled.StaticSignals[0].ResolutionDecimals).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null, SignalInfo.AutomaticDigits)]
    [Arguments(1, (byte)1)]
    [Arguments(6, (byte)6)]
    [Arguments(17, (byte)17)]
    public async Task SignificantDigitsAreOptionalAndKeptWhenInRange(int? digits, byte expected)
    {
        SignalFieldConfig signal = _Signal("unsigned", 8);
        signal.SignificantDigits = digits;

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal);

        await Assert.That(warnings.Count).IsEqualTo(0);
        await Assert.That(compiled.StaticSignals[0].SignificantDigits).IsEqualTo(expected);
    }

    [Test]
    [Arguments(0)]
    [Arguments(18)]
    [Arguments(-1)]
    public async Task SignificantDigitsOutsideOneToSeventeenSkipTheSignal(int digits)
    {
        SignalFieldConfig signal = _Signal("unsigned", 8);
        signal.SignificantDigits = digits;

        (CompiledSignalMessage compiled, List<SettingsLoadWarning> warnings) = _Compile(signal);

        await Assert.That(compiled.StaticSignals.Length).IsEqualTo(0);
        string detail = Invariant($"significant_digits must be in the range 1..17, not {digits}.");
        await Assert.That(warnings.Any(w => w.Message.Contains(detail, StringComparison.Ordinal))).IsTrue();
    }

    #endregion

    #region Parse: value, raw child, and text per value type

    [Test, Property("Card", "TEST-SIGNAL-DECODE")]
    public async Task SignedSignalShowsItsNegativeValueRawAndText()
    {
        // 12-bit 0xFFF at bit 0 (little-endian) is −1; × 0.1 → −0.1 °C. Unsigned it would read 409.5.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Temp", "start_bit": 0, "bit_length": 12, "byte_order": "little_endian",""",
            """ "value_type": "signed", "factor": 0.1, "unit": "°C" }""",
            [0xFF, 0x0F],
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", -0.1);
                await ProtocolTestHelper.AssertI64Field(stack, packet, "vt.s.raw", -1);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Temp: -0.1 °C (-1)");
            });
    }

    [Test]
    public async Task WideSignedSignalFormatsWithItsSignOnMaterialize()
    {
        // 16 bits take the lazy text path instead of the precomputed table.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Wide", "start_bit": 0, "bit_length": 16, "byte_order": "little_endian",""",
            """ "value_type": "signed" }""",
            [0x00, 0x80],
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", -32768.0);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Wide: -32768 (-32768)");
            });
    }

    [Test]
    public async Task SignedValueNameOfMinusOneIsShown()
    {
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Level", "start_bit": 0, "bit_length": 8, "byte_order": "little_endian",""",
            """ "value_type": "signed", "value_names": { "-1": "SNA" } }""",
            [0xFF],
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertStringField(stack, packet, "vt.s.enum", "SNA");
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Level: -1 (-1) [SNA]");
            });
    }

    [Test, Property("Card", "TEST-SIGNAL-DECODE")]
    [Arguments(0u, 16777216d, "Pressure: 16777216 (0x00000000)")]
    [Arguments(0x3F800000u, 16777217d, "Pressure: 16777217 (0x3F800000)")]
    public async Task ScaledFloat32ShowsTheDistinctPhysicalValues(uint raw, double physical, string expected)
    {
        byte[] payload = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, raw);
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Pressure", "start_bit": 0, "bit_length": 32, "byte_order": "little_endian",""",
            """ "value_type": "float", "offset": 16777216 }""",
            payload,
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", physical);
                await ProtocolTestHelper.AssertU64Field(stack, packet, "vt.s.raw", raw);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", expected);
            });
    }

    [Test, Property("Card", "TEST-SIGNAL-DECODE")]
    public async Task Float32SignalShowsItsValueAtSinglePrecisionAndTheBitPattern()
    {
        // 0.1f = 0x3DCCCCCD, little-endian on the wire.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Pressure", "start_bit": 0, "bit_length": 32, "byte_order": "little_endian",""",
            """ "value_type": "float", "unit": "bar" }""",
            [0xCD, 0xCC, 0xCC, 0x3D],
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", 0.1f);
                await ProtocolTestHelper.AssertU64Field(stack, packet, "vt.s.raw", 0x3DCCCCCDUL);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Pressure: 0.1 bar (0x3DCCCCCD)");
            });
    }

    [Test]
    public async Task ZeroFactorKeepsTheOffsetAndRawFloatBitsOnRead()
    {
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Constant", "start_bit": 0, "bit_length": 32, "byte_order": "little_endian",""",
            """ "value_type": "float", "factor": 0, "offset": 5 }""",
            [0x00, 0x00, 0x80, 0x3F],
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", 5);
                await ProtocolTestHelper.AssertU64Field(stack, packet, "vt.s.raw", 0x3F800000);
            });
    }

    [Test, Property("Card", "TEST-SIGNAL-DECODE")]
    public async Task Float64BigEndianSignalShowsItsShortestText()
    {
        // -12.345 as a double, most significant byte first (Motorola start bit 7).
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(-12.345));
        byte[] payload = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(payload, bits);
        string expected = Invariant($"Angle: -12.345 (0x{bits:X16})");
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Angle", "start_bit": 7, "bit_length": 64, "byte_order": "big_endian",""",
            """ "value_type": "float" }""",
            payload,
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", -12.345);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", expected);
            });
    }

    [Test]
    public async Task FloatNaNPatternShowsNaN()
    {
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "F", "start_bit": 0, "bit_length": 32, "byte_order": "little_endian",""",
            """ "value_type": "float" }""",
            [0x00, 0x00, 0xC0, 0x7F],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "F: NaN (0x7FC00000)"));
    }

    #endregion

    #region Parse: decimals of the field text

    [Test]
    public async Task SmallFactorKeepsItsDecimalsInTheText()
    {
        // Factor 0.001: raw 4 is 0.004, which a fixed two decimals would show as 0.00.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Flow", "start_bit": 0, "bit_length": 16, "byte_order": "little_endian",""",
            """ "value_type": "unsigned", "factor": 0.001 }""",
            [0x04, 0x00],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Flow: 0.004 (4)"));
    }

    [Test]
    public async Task BinaryResidueOfTheScalingIsNotShown()
    {
        // 3 × 0.1 is 0.30000000000000004 in binary; one decimal (from the factor) shows 0.3.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "V", "start_bit": 0, "bit_length": 8, "byte_order": "little_endian",""",
            """ "value_type": "unsigned", "factor": 0.1 }""",
            [0x03],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "V: 0.3 (3)"));
    }

    [Test]
    public async Task ResidueJustBelowZeroShowsZeroWithoutASign()
    {
        // −3 × 0.1 + 0.3 is −5.55e-17 in binary; rounded to the step 0.1 it must read 0, not -0 or
        // -5.55111512312578E-17.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Z", "start_bit": 0, "bit_length": 8, "byte_order": "little_endian",""",
            """ "value_type": "signed", "factor": 0.1, "offset": 0.3 }""",
            [0xFD],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "Z: 0 (-3)"));
    }

    [Test]
    public async Task TextIsNotPaddedToTheDecimalsOfTheFactor()
    {
        // Factor 0.25: raw 8 is exactly 2, shown without the trailing zeros of a fixed two decimals.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "P", "start_bit": 0, "bit_length": 8, "byte_order": "little_endian",""",
            """ "value_type": "unsigned", "factor": 0.25 }""",
            [0x08],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "P: 2 (8)"));
    }

    [Test]
    public async Task LargestUnsigned64BitValueShowsFifteenDigitsAndTheExactRaw()
    {
        // 2^64 − 1 is 18446744073709551616 as a double: the digits past the 15th would be invented, so the text
        // switches to
        // exponent form and the raw part keeps the exact integer.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "Count", "start_bit": 0, "bit_length": 64, "byte_order": "little_endian",""",
            """ "value_type": "unsigned" }""",
            [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(
                stack,
                packet,
                "vt.s",
                "Count: 1.84467440737096E+19 (18446744073709551615)"));
    }

    [Test]
    public async Task Float64ResidueBeyondFifteenDigitsIsNotShown()
    {
        // 0.1 + 0.2 as sent by a float64 producer is 0.30000000000000004; digits 16 and 17 are the residue.
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(0.1 + 0.2));
        byte[] payload = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, bits);
        string expected = Invariant($"D: 0.3 (0x{bits:X16})");
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "D", "start_bit": 0, "bit_length": 64, "byte_order": "little_endian",""",
            """ "value_type": "float" }""",
            payload,
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", 0.1 + 0.2);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", expected);
            });
    }

    [Test]
    public async Task SmallValueSwitchesToExponentForm()
    {
        // Factor 1e-6: raw 5 is 0.000005, below 10^-4, so the general format writes it with an exponent.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "I", "start_bit": 0, "bit_length": 8, "byte_order": "little_endian",""",
            """ "value_type": "unsigned", "factor": 0.000001, "unit": "A" }""",
            [0x05],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "I: 5E-06 A (5)"));
    }

    #endregion

    #region Parse: configured significant digits

    [Test]
    public async Task SignificantDigitsRoundAnIntegerSignal()
    {
        // 123456789 × 0.0001 = 12345.6789; six significant digits show 12345.7.
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "E", "start_bit": 0, "bit_length": 32, "byte_order": "little_endian",""",
            """ "value_type": "unsigned", "factor": 0.0001, "significant_digits": 6 }""",
            [0x15, 0xCD, 0x5B, 0x07],
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", "E: 12345.7 (123456789)"));
    }

    [Test]
    public async Task SignificantDigitsRoundAFloatSignalButNotItsFieldValue()
    {
        // -12.345678 as a double with three significant digits: the text reads -12.3, the field keeps every digit.
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(-12.345678));
        byte[] payload = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, bits);
        string expected = Invariant($"A: -12.3 (0x{bits:X16})");
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "A", "start_bit": 0, "bit_length": 64, "byte_order": "little_endian",""",
            """ "value_type": "float", "significant_digits": 3 }""",
            payload,
            async (stack, packet) =>
            {
                await ProtocolTestHelper.AssertF64Field(stack, packet, "vt.s", -12.345678);
                await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", expected);
            });
    }

    [Test]
    public async Task SeventeenSignificantDigitsShowTheFullDouble()
    {
        // The automatic text stops at 15 digits; asking for 17 shows the exact double, residue included.
        ulong bits = unchecked((ulong)BitConverter.DoubleToInt64Bits(0.1 + 0.2));
        byte[] payload = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, bits);
        string expected = Invariant($"D: 0.30000000000000004 (0x{bits:X16})");
        await _ParseAndAssert(
            """{ "name": "vt.s", "ui_name": "D", "start_bit": 0, "bit_length": 64, "byte_order": "little_endian",""",
            """ "value_type": "float", "significant_digits": 17 }""",
            payload,
            async (stack, packet) => await ProtocolTestHelper.AssertDisplayText(stack, packet, "vt.s", expected));
    }

    #endregion

    #region Helpers

    /// <summary>A little-endian signal DTO at bit 0 with the given value type and bit length.</summary>
    private static SignalFieldConfig _Signal(string? valueType, int bitLength = 8) => new()
    {
        Name = "vt.s",
        UiName = "S",
        StartBit = 0,
        BitLength = bitLength,
        ByteOrder = "little_endian",
        ValueType = valueType,
    };

    /// <summary>Compiles one message holding <paramref name="signal"/>; the message itself always compiles.</summary>
    private static (CompiledSignalMessage Compiled, List<SettingsLoadWarning> Warnings) _Compile(
        SignalFieldConfig signal,
        int byteLength = 4)
    {
        SignalMessageConfig message = new()
        {
            Name = "vt",
            UiName = "VT",
            ByteLength = byteLength,
            DispatchBindings = [new() { Table = "udp.port", Key = 1 }],
            Signals = [signal],
        };
        List<SettingsLoadWarning> warnings = [];
        CompiledSignalMessage[] compiled = SignalMessageCompiler.CompileMessages(
            new() { Messages = [message] },
            new SignalMessageCompileSettings(false, false, 8),
            warnings);
        return (compiled[0], warnings);
    }

    /// <summary>
    /// Writes a one-signal configuration (the signal JSON is split in two parts only to keep source lines short),
    /// parses a
    /// UDP frame carrying <paramref name="payload"/> with <c>.raw</c> and <c>.enum</c> children on, and runs
    /// <paramref name="assert"/>.
    /// </summary>
    private static async Task _ParseAndAssert(
        string signalJsonStart,
        string signalJsonEnd,
        byte[] payload,
        Func<Stack, Packet, Task> assert)
    {
        string json = """{ "messages": [{ "name": "vt", "ui_name": "VT", "byte_length": """
            + payload.Length.ToString(CultureInfo.InvariantCulture)
            + """, "dispatch_bindings": [{ "table": "udp.port", "key": 17090 }], "signals": ["""
            + signalJsonStart
            + signalJsonEnd
            + "] }] }";
        byte[] frame = FrameStack
            .Start(AutomotiveEthUdpFrames.TestEthernet())
            .Then(AutomotiveEthUdpFrames.TestIpv4())
            .Then(new UdpLayer(15000, 17090))
            .Then(SignalMessageLayer.FromRawBytes(payload))
            .CreateWithFixedValues()
            .EmitFrame(ReadOnlySpan<byte>.Empty);

        string dir = TestRunTemp.CreateFolder("ni_spdu_vt_").FullName;
        string path = Path.Combine(dir, "signal_message.json");
        try
        {
            await File.WriteAllTextAsync(path, json).ConfigureAwait(false);
            (Stack stack, Packet packet) = ProtocolTestHelper.BuildAndParse(
                frame,
                sm =>
                {
                    sm.PreloadValue("signal_message.config_file", path);
                    sm.PreloadValue("signal_message.show_raw", true);
                    sm.PreloadValue("signal_message.show_enum", true);
                });

            using (stack)
            {
                await assert(stack, packet).ConfigureAwait(false);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    #endregion
}
