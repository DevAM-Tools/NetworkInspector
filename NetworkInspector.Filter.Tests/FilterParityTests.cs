// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Tests;

/// <summary>
/// Regression and cross-implementation parity tests for <see cref="NetworkInspector.Filter"/>: float digit separators,
/// negative floats, 8-pair colon EUI-64 dual-binding, nested flank refusal, exact 64-bit window parsing, UTF-16
/// surrogate-safe error spans, 32-Rune safe error quoting, IPv4 lexer boundaries, poisoned verdict recording, flank
/// observer pre-packet commit guard, lazy match-cache allocation/order, incomparable order parity, and linear-time
/// regex pre-check eligibility.
/// </summary>
internal sealed class FilterParityTests
{
    #region Parser and Lexer parity

    [Test]
    [Arguments("1_000.5", 1000.5d)]
    [Arguments("0.125_5", 0.1255d)]
    [Arguments("-10.5", -10.5d)]
    [Arguments("-1_000.5", -1000.5d)]
    public async Task FloatLiteralsWithSeparatorsAndSignParseAccurately(string literal, double expected)
    {
        FilterLexer lexer = new(literal);
        FilterResult<List<Token>> tokens = lexer.Tokenize();
        await Assert.That(tokens.IsSuccess).IsTrue();
        await Assert.That(tokens.Value[0].Kind).IsEqualTo(TokenKind.Float);

        FilterResult<FieldValueData> parsed = LiteralParser.Parse(tokens.Value[0]);
        await Assert.That(parsed.IsSuccess).IsTrue();
        await Assert.That(parsed.Value.Type).IsEqualTo(FieldType.F64);
        _ = parsed.Value.TryGetAsF64(out double actual);
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    [Arguments("-1.5s")]
    [Arguments("-0x10")]
    public async Task NegativeDurationsAndNegativeRadixIntegersAreRejected(string expression)
    {
        bool parsed = Filter.TryParse(Invariant($"x == {expression}"), null, out FilterError? failure);
        await Assert.That(parsed).IsFalse();
        await Assert.That(failure).IsNotNull();
    }

    [Test]
    public async Task Ipv4ProbeRejectsUnderscoreFirstSegmentAndFiveOctetRuns()
    {
        FilterLexer fiveOctets = new("1.2.3.4.5");
        FilterResult<List<Token>> fiveResult = fiveOctets.Tokenize();
        await Assert.That(fiveResult.IsSuccess).IsFalse();
        await Assert.That(fiveResult.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(fiveResult.Error.Position).IsEqualTo(0);
        await Assert.That(fiveResult.Error.Length).IsEqualTo(9);

        FilterLexer underscoreFirst = new("1_92.168.1.1");
        FilterResult<List<Token>> sepResult = underscoreFirst.Tokenize();
        await Assert.That(sepResult.IsSuccess).IsFalse();
        await Assert.That(sepResult.Error.Kind).IsEqualTo(FilterErrorKind.LexerError);
    }

    [Test]
    public async Task SurrogatePairUnknownCharacterAndExpressionLengthSpanStayIntact()
    {
        FilterLexer emojiLexer = new("\U0001F600");
        FilterResult<List<Token>> emojiResult = emojiLexer.Tokenize();
        await Assert.That(emojiResult.IsSuccess).IsFalse();
        await Assert.That(emojiResult.Error.Kind).IsEqualTo(FilterErrorKind.LexerError);
        await Assert.That(emojiResult.Error.Position).IsEqualTo(0);
        await Assert.That(emojiResult.Error.Length).IsEqualTo(2);
        await Assert.That(emojiResult.Error.Message).Contains("\U0001F600");

        using SettingsManager settings = new();
        _ = FilterLimits.Register(settings);
        Setting lengthSetting = settings.GetSetting(FilterLimits.MaxExpressionLength.Key)!;
        lengthSetting.SetPendingValue(SettingValue.Limit(LimitValue.Of(3)));
        lengthSetting.Apply();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        using Stack stack = builder.Build();

        // "aa😀b" has UTF-16 indices: 0='a', 1='a', 2=high surrogate, 3=low surrogate, 4='b'.
        // Limit 3 lands on index 3 (low surrogate), so the error span steps back to 2 (length 3).
        FilterResult<Filter> compiled = Filter.Compile("aa\U0001F600b", stack);
        await Assert.That(compiled.IsSuccess).IsFalse();
        await Assert.That(compiled.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(compiled.Error.Position).IsEqualTo(2);
        await Assert.That(compiled.Error.Length).IsEqualTo(3);
    }

    [Test]
    public async Task ParseWindowPreservesFull64BitNanosecondPrecisionAboveTwoToThe53()
    {
        // 2^53 + 1 = 9_007_199_254_740_993 loses its low bit in IEEE-754 double but stays exact in 64-bit arithmetic.
        const long expected = 9_007_199_254_740_993L;
        FilterLexer lexer = new("9007199254740993ns");
        FilterResult<List<Token>> tokens = lexer.Tokenize();
        await Assert.That(tokens.IsSuccess).IsTrue();

        FilterResult<FlankWindow> window = LiteralParser.ParseWindow(tokens.Value[0]);
        await Assert.That(window.IsSuccess).IsTrue();
        await Assert.That(window.Value.IsPacketCount).IsFalse();
        await Assert.That(window.Value.Nanoseconds).IsEqualTo(expected);

        // Fractional seconds remain exact too.
        FilterLexer fracLexer = new("1.5s");
        FilterResult<FlankWindow> fracWindow = LiteralParser.ParseWindow(fracLexer.Tokenize().Value[0]);
        await Assert.That(fracWindow.IsSuccess).IsTrue();
        await Assert.That(fracWindow.Value.Nanoseconds).IsEqualTo(1_500_000_000L);

        // Overflowing huge duration does not throw OverflowException; returns InvalidValue.
        FilterLexer overflowLexer = new("99999999999999999999999999999h");
        FilterResult<FlankWindow> overflowWindow = LiteralParser.ParseWindow(overflowLexer.Tokenize().Value[0]);
        await Assert.That(overflowWindow.IsSuccess).IsFalse();
        await Assert.That(overflowWindow.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
    }

    [Test]
    public async Task NestedFlankInsideWhenGateIsRefusedWithPositionedSyntaxError()
    {
        const string expr = "flank(ip.ttl, changed, within: 1s, when: flank(udp.srcport, changed, within: 1s))";
        bool ok = Filter.TryParse(expr, null, out FilterError? error);

        await Assert.That(ok).IsFalse();
        await Assert.That(error).IsNotNull();
        await Assert.That(error!.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
        int innerStart = expr.IndexOf("flank(udp", StringComparison.Ordinal);
        await Assert.That(error.Position).IsEqualTo(innerStart);
        await Assert.That(error.Length).IsEqualTo("flank(udp.srcport, changed, within: 1s)".Length);

        // Editor completions inside when: exclude nested flank.
        FilterCompletions completions = Filter.GetCompletions("flank(ip.ttl, within: 1s, when: fl", 34, null);
        await Assert.That(completions.Items.Any(static i => i.Text == "flank")).IsFalse();
    }

    #endregion

    #region Error quoting and EUI-64 / ordering parity

    [Test]
    public async Task FilterErrorQuotesBoundTo32RunesAndSanitizeControlsAndBidi()
    {
        string raw = new string('a', 10) + "\u001B\n\u2028\u202E" + new string('b', 40);
        FilterError error = FilterError.UnknownField(raw, 0, raw.Length);

        await Assert.That(error.Message).Contains("…");
        await Assert.That(error.Message).Contains("\uFFFD");
        await Assert.That(error.Message).DoesNotContain("\u001B");
        await Assert.That(error.Message).DoesNotContain("\n");
        await Assert.That(error.Message).DoesNotContain("\u2028");
        await Assert.That(error.Message).DoesNotContain("\u202E");

        // Verify quoted excerpt inside single quotes has at most 32 Runes plus '…'.
        int firstQuote = error.Message.IndexOf('\'', StringComparison.Ordinal);
        int lastQuote = error.Message.LastIndexOf('\'');
        string quoted = error.Message[(firstQuote + 1)..lastQuote];
        int runeCount = quoted.EnumerateRunes().Count();
        await Assert.That(runeCount).IsEqualTo(33);
    }

    [Test]
    public async Task EightPairColonHexMatchesBytesEui64AndIpv6()
    {
        FilterLexer lexer = new("01:02:03:04:05:06:07:08");
        FieldValueData literal = LiteralParser.Parse(lexer.Tokenize().Value[0]).Value;
        ComparePredicate eq = new(CompareOp.Equal, literal);

        FieldValueData bytes8 = FieldValueData.NewBytes([0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08]);
        FieldValueData eui64 = FieldValueData.NewEui64(new Eui64(0x0102030405060708UL));
        FieldValueData ipv6 = FieldValueData.NewIPv6(new IPv6Address(0x0001000200030004UL, 0x0005000600070008UL));
        FieldValueData wrongEui64 = FieldValueData.NewEui64(new Eui64(0x0102030405060709UL));

        await Assert.That(eq.Test(bytes8)).IsTrue();
        await Assert.That(eq.Test(eui64)).IsTrue();
        await Assert.That(eq.Test(ipv6)).IsTrue();
        await Assert.That(eq.Test(wrongEui64)).IsFalse();
    }

    [Test]
    public async Task FilterCompareMatchesFieldValueDataOrderForIncomparableAndNaN()
    {
        FieldValueData nan = FieldValueData.NewF64(double.NaN);
        FieldValueData negInf = FieldValueData.NewF64(double.NegativeInfinity);
        FieldValueData str = FieldValueData.NewString("53");
        FieldValueData u64 = FieldValueData.NewU64(53);

        await Assert.That(FilterCompare.Compare(nan, negInf)).IsEqualTo(nan.CompareTo(negInf));
        await Assert.That(FilterCompare.Apply(nan, CompareOp.LessThan, negInf)).IsTrue();
        await Assert.That(FilterCompare.Compare(str, u64)).IsEqualTo(str.CompareTo(u64));
        await Assert.That(FilterCompare.Apply(str, CompareOp.Equal, u64)).IsFalse();
        await Assert.That(FilterCompare.Apply(str, CompareOp.NotEqual, u64)).IsTrue();
    }

    #endregion

    #region Stateful, observer, cache, and precheck parity

    [Test]
    public async Task FilterObserverDoesNotRunPhantomFlankCommitBeforeFirstPacket()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterResult<FilterObserver> compiled = Filter.Compile(
            "flank(ip.ttl, from: 64, to: 65, within: 5packets)",
            stack,
            FilterObserverOptions.Default);
        await Assert.That(compiled.IsSuccess).IsTrue();
        FilterObserver observer = compiled.Value;

        // Reading before any BeginPacket returns false without advancing flank state.
        bool readBefore = observer.TryReadMatch(out bool matchedBefore, out FilterError? errorBefore);
        await Assert.That(readBefore).IsTrue();
        await Assert.That(matchedBefore).IsFalse();
        await Assert.That(errorBefore).IsNull();

        // First packet arms TTL=64; second packet fires on TTL=65.
        Packet packet0 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 64), 0);
        _ = packet0;
        ParseObserver[] entries = [new() { Observer = observer, Watch = observer.ExtractionWatch }];
        ParseOptions opts = new(FieldTreeMode.Skip, observers: entries);

        Frame frame0 = Frame.Create(
            0, Timestamp.FromSecs(1), FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 64),
            LinkType.Ethernet, FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        Frame frame1 = Frame.Create(
            1, Timestamp.FromSecs(2), FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 65),
            LinkType.Ethernet, FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;

        // Parse packet 0 without reading TryReadMatch, then packet 1: packet 0 commits on BeginPacket(1), not before 0.
        _ = Packet.TryParse(1, stack, frame0, in opts, out _, out _);
        _ = Packet.TryParse(2, stack, frame1, in opts, out _, out _);
        bool read1 = observer.TryReadMatch(out bool matched1, out FilterError? error1);
        await Assert.That(read1).IsTrue();
        await Assert.That(matched1).IsTrue();
        await Assert.That(error1).IsNull();

        // After ResetState, no phantom commit runs either.
        observer.ResetState();
        bool readAfterReset = observer.TryReadMatch(out bool matchedAfterReset, out _);
        await Assert.That(readAfterReset).IsTrue();
        await Assert.That(matchedAfterReset).IsFalse();
    }

    [Test]
    public async Task RecordVerdictIgnoresPoisonedFilterInvalidIdAndDuplicateOverwrite()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        FaultingStringProtocol proto = new();
        ProtocolId pid = builder.RegisterProtocol(proto);
        proto.RegisterFields(builder, pid);
        using Stack stack = builder.Build();

        Filter filter = FilterTestHelper.CompileOrThrow("packet.info == \"ok\"", stack);

        // First verdict wins on duplicate RecordVerdict; invalid PacketId is ignored.
        filter.RecordVerdict(PacketId.Invalid, matched: true);
        await Assert.That(filter.EvaluatedCount).IsEqualTo(0L);
        filter.RecordVerdict(new PacketId(5), matched: false);
        filter.RecordVerdict(new PacketId(5), matched: true);
        await Assert.That(filter.TryGetCachedVerdict(new PacketId(5), out bool cached5)).IsTrue();
        await Assert.That(cached5).IsFalse();

        // Trigger a runtime fault to poison the filter; subsequent RecordVerdict must not mutate the cache.
        Frame frame = Frame.Create(
            0, Timestamp.FromSecs(1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions opts = new(FieldTreeMode.Build, firstProtocol: pid);
        _ = Packet.TryParse(0, stack, frame, in opts, out Packet? faultingPacket, out _);
        bool ok = filter.TryIsMatch(faultingPacket!, out _, out FilterError? err);
        await Assert.That(ok).IsFalse();
        await Assert.That(err!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(filter.IsPoisoned).IsTrue();

        filter.RecordVerdict(new PacketId(9), matched: true);
        await Assert.That(filter.EvaluatedCount).IsEqualTo(1L);
    }

    [Test]
    public async Task MatchCacheDisabledAllocatesNoCacheAndReturnsEmptyViews()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = Filter.Compile(
            "udp.srcport == 53", stack, new FilterCompileOptions { EnableMatchCache = false }).Value;

        Packet matching = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        bool ok = filter.TryIsMatch(matching, out bool matched, out _);

        await Assert.That(ok).IsTrue();
        await Assert.That(matched).IsTrue();
        await Assert.That(filter.EvaluatedCount).IsEqualTo(0L);
        await Assert.That(filter.MatchedPackets.Cardinality).IsEqualTo(0L);
        await Assert.That(filter.EvaluatedPackets.Cardinality).IsEqualTo(0L);
        filter.ResetState();
    }

    [Test]
    public async Task MatchCachePublishesMatchedBeforeEvaluated()
    {
        MatchCache cache = new();
        cache.Store(new PacketId(7), matched: true);
        cache.Store(new PacketId(7), matched: false);

        await Assert.That(cache.TryGet(new PacketId(7), out bool matched)).IsTrue();
        await Assert.That(matched).IsTrue();
        await Assert.That(cache.Evaluated.Contains(7u)).IsTrue();
        await Assert.That(cache.Matched.Contains(7u)).IsTrue();
    }

    [Test]
    public async Task MatchCacheConcurrentWriterAndReadersNeverObserveEvaluatedWithoutMatched()
    {
        MatchCache cache = new();
        const int count = 2_000;
        using Barrier barrier = new(3);
        int violations = 0;

        Task writer = Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (int id = 0; id < count; id++)
            {
                cache.Store(new PacketId(id), matched: (id & 1) == 0);
            }
        });

        Task ReaderWork() => Task.Run(() =>
        {
            barrier.SignalAndWait();
            for (int pass = 0; pass < 8; pass++)
            {
                for (int id = 0; id < count; id++)
                {
                    if (cache.TryGet(new PacketId(id), out bool matched))
                    {
                        bool expected = (id & 1) == 0;
                        if (matched != expected)
                        {
                            Interlocked.Increment(ref violations);
                        }
                    }
                }
            }
        });

        await Task.WhenAll(writer, ReaderWork(), ReaderWork());
        await Assert.That(Volatile.Read(ref violations)).IsEqualTo(0);
        await Assert.That(cache.EvaluatedCount).IsEqualTo(count);
        await Assert.That(cache.Matched.Cardinality).IsEqualTo(count / 2);
    }

    [Test]
    public async Task ParserErrorsQuoteUntrustedTokensAcrossAllErrorSites()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        string longIdent = new('a', 60);
        string nastyString = "\"\u001B[31m\n\u2028\u202E" + new string('z', 50) + "\"";
        string hugeDigits = new('9', 200);

        FilterResult<Filter> missingColon = Filter.Compile(
            Invariant($"flank(ip.ttl, {longIdent} 1, within: 1s)"), stack);
        FilterResult<Filter> nonLiteral = Filter.Compile(
            Invariant($"udp.srcport == {longIdent}"), stack);
        FilterResult<Filter> badSliceIndex = Filter.Compile(
            Invariant($"udp.payload[{nastyString}:1] == 00"), stack);
        FilterResult<Filter> hugeSliceIndex = Filter.Compile(
            Invariant($"udp.payload[{hugeDigits}:1] == 00"), stack);

        FilterError[] errors =
        [
            missingColon.Error,
            nonLiteral.Error,
            badSliceIndex.Error,
            hugeSliceIndex.Error,
        ];
        foreach (FilterError err in errors)
        {
            await Assert.That(err.Message).Contains("…");
            await Assert.That(err.Message).DoesNotContain("\n");
            await Assert.That(err.Message).DoesNotContain("\u001B");
            await Assert.That(err.Message).DoesNotContain("\u2028");
            await Assert.That(err.Message).DoesNotContain("\u202E");
        }

        await Assert.That(badSliceIndex.Error.Message).Contains("\uFFFD");
        await Assert.That(hugeSliceIndex.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
    }

    #endregion

    #region Helpers

    /// <summary>Protocol emitting a deferred string field whose formatter throws.</summary>
    private sealed class FaultingStringProtocol : IProtocol
    {
        public string Name => "fault";
        public string UiName => "Fault";
        private FieldId _TextId;

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId) =>
            _TextId = builder.RegisterField(protocolId, "fault.text", "Text", FieldType.String);

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            parentField.SetPacketInfo(LazyString.Lazy(static () => throw new FormatException("formatter boom")));
            return data.Length;
        }
    }

    #endregion
}
