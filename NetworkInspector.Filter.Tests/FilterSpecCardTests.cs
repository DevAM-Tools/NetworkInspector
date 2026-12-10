// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Tests;

/// <summary>
/// Dedicated falsifiable specification tests proving all <c>TEST-FILTER-*</c> cards across standalone packaging,
/// error catalog and quoting, trust-boundary limits, lexer/parser/literals, binding, pruning, comparisons, accessors,
/// tree/scope/flank evaluation, caching, skip-parse observers, lifecycle guards, pre-check bridge, completions, and
/// worked agent guide calls.
/// </summary>
internal sealed class FilterSpecCardTests
{
    #region Packaging, errors, and quoting

    [Test]
    [Property("Card", "TEST-FILTER-STANDALONE")]
    public async Task FilterAssemblyHasNoUpstreamOrUiDependenciesAndRunsOnSyntheticStack()
    {
        HashSet<string> allowed = new(StringComparer.Ordinal)
        {
            "NetworkInspector.Core",
            "NetworkInspector.Limits",
            "NetworkInspector.Settings",
            "NetworkInspector.Values",
            "InvariantStringHelper",
        };

        foreach (System.Reflection.AssemblyName reference in typeof(Filter).Assembly.GetReferencedAssemblies())
        {
            string name = reference.Name ?? string.Empty;
            bool isRuntime = name.StartsWith("System.", StringComparison.Ordinal)
                || name.Equals("System", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.", StringComparison.Ordinal)
                || name.Equals("netstandard", StringComparison.Ordinal);
            await Assert.That(isRuntime || allowed.Contains(name)).IsTrue();
        }

        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        SyntheticProtocol proto = new();
        ProtocolId pid = builder.RegisterProtocol(proto);
        proto.RegisterFields(builder, pid);
        using Stack stack = builder.Build();

        Filter filter = Filter.Compile("synth.port == 443", stack).Value;
        FilterObserver observer = Filter.Compile("synth.port == 443", stack, FilterObserverOptions.Default).Value;
        Frame frame = Frame.Create(
            0, Timestamp.FromSecs(1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions treeOpts = new(FieldTreeMode.Build, firstProtocol: pid);
        _ = Packet.TryParse(0, stack, frame, in treeOpts, out Packet? packet, out _);
        bool treeOk = filter.TryIsMatch(packet!, out bool treeMatch, out _);

        ParseObserver[] obs = [new() { Observer = observer, Watch = observer.ExtractionWatch }];
        ParseOptions skipOpts = new(FieldTreeMode.Skip, observers: obs, firstProtocol: pid);
        _ = Packet.TryParse(0, stack, frame, in skipOpts, out _, out _);
        bool obsOk = observer.TryReadMatch(out bool obsMatch, out _);

        await Assert.That(treeOk && treeMatch).IsTrue();
        await Assert.That(obsOk && obsMatch).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-ERRORS-CATALOG")]
    public async Task AllFilterErrorKindsFormatConsistentlyAndShareAcrossThreads()
    {
        FilterError[] errors =
        [
            FilterError.Lexer("bad", 0, 1),
            FilterError.Syntax("bad", 2, 3),
            FilterError.InvalidValue("bad", 4, 2),
            FilterError.UnsupportedFeature("seq", 0, 3),
            FilterError.UnknownField("udp.srcprot", 0, 11, "udp.srcport"),
            FilterError.UnknownField("nope", 0, 4),
            FilterError.TypeMismatch("mismatch", 0, 3),
            FilterError.StackRequired(),
            FilterError.Compiler("internal"),
            FilterError.CallbackFailed("boom"),
            FilterError.Runtime("runtime"),
            FilterError.OutOfOrder(1, 5),
            FilterError.NoFieldTree(),
            FilterError.NeedsFieldTree(),
        ];

        await Assert.That(errors.Select(static e => e.Kind).Distinct().Count()).IsEqualTo(13);
        FilterError suggested = errors[4];
        await Assert.That(suggested.ToString()).IsEqualTo(
            "[UnknownField] at 0 (length 11): Unknown field or protocol 'udp.srcprot'. Did you mean 'udp.srcport'?");
        await Assert.That(errors[7].ToString()).StartsWith("[StackRequired]: ");

        Task[] readers = new Task[4];
        for (int t = 0; t < readers.Length; t++)
        {
            readers[t] = Task.Run(() =>
            {
                for (int i = 0; i < 200; i++)
                {
                    if (suggested.Kind != FilterErrorKind.UnknownField
                        || suggested.Suggestion != "udp.srcport"
                        || suggested.Position != 0
                        || suggested.Length != 11)
                    {
                        throw new InvalidOperationException("Concurrent error read mismatch.");
                    }
                }
            });
        }

        await Task.WhenAll(readers);
    }

    [Test]
    [Property("Card", "TEST-FILTER-ERROR-QUOTE")]
    public async Task FilterErrorSanitizesControlsAndBoundsQuotesTo32RunesWithoutPayloadLeak()
    {
        string hostile = new string('x', 8) + "\u001B\n\u2028\u202E" + new string('y', 40);
        FilterError unknown = FilterError.UnknownField(hostile, 0, hostile.Length);

        await Assert.That(unknown.Message).Contains("…");
        await Assert.That(unknown.Message).Contains("\uFFFD");
        await Assert.That(unknown.Message).DoesNotContain("\u001B");
        await Assert.That(unknown.Message).DoesNotContain("\n");
        await Assert.That(unknown.Message).DoesNotContain("\u2028");
        await Assert.That(unknown.Message).DoesNotContain("\u202E");

        int q1 = unknown.Message.IndexOf('\'', StringComparison.Ordinal);
        int q2 = unknown.Message.LastIndexOf('\'');
        await Assert.That(unknown.Message[(q1 + 1)..q2].EnumerateRunes().Count()).IsEqualTo(33);

        // RuntimeError on a faulting deferred string carries only the formatter error, never raw frame payload bytes.
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        FaultingInfoProtocol proto = new();
        ProtocolId pid = builder.RegisterProtocol(proto);
        using Stack stack = builder.Build();

        Filter filter = Filter.Compile("packet.info == \"ok\"", stack).Value;
        byte[] secretPayload = Encoding.ASCII.GetBytes("TOPSECRET_PAYLOAD_9999");
        Frame frame = Frame.Create(
            0, Timestamp.FromSecs(1), secretPayload, LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions opts = new(FieldTreeMode.Build, firstProtocol: pid);
        _ = Packet.TryParse(0, stack, frame, in opts, out Packet? packet, out _);

        bool ok = filter.TryIsMatch(packet!, out _, out FilterError? rtErr);
        await Assert.That(ok).IsFalse();
        await Assert.That(rtErr!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(rtErr.Message).DoesNotContain("TOPSECRET_PAYLOAD_9999");
    }

    #endregion

    #region Limits and compile options

    [Test]
    [Property("Card", "TEST-FILTER-LIMIT-CATALOG")]
    public async Task FilterLimitCatalogIsUniqueIdempotentAndFallsBackToDefaults()
    {
        LimitCatalog.Check(FilterLimits.All);
        await Assert.That(FilterLimits.All.Count).IsEqualTo(4);

        using SettingsManager settings = new();
        IReadOnlyList<SettingsLoadWarning> first = FilterLimits.Register(settings);
        IReadOnlyList<SettingsLoadWarning> second = FilterLimits.Register(settings);
        await Assert.That(first.Count).IsEqualTo(0);
        await Assert.That(second.Count).IsEqualTo(0);

        await Assert.That(FilterLimits.Read(FilterLimits.MaxExpressionLength, null).Value).IsEqualTo(65_536L);
        await Assert.That(FilterLimits.Read(FilterLimits.Nesting, null).Value).IsEqualTo(64L);
        await Assert.That(FilterLimits.Read(FilterLimits.Terms, null).Value).IsEqualTo(1_024L);
        await Assert.That(FilterLimits.Read(FilterLimits.RegexTimeout, null).Value).IsEqualTo(1_000L);

        // Persisted out-of-range value emits a load warning and preserves the finite default.
        DirectoryInfo folder = TestRunTemp.CreateFolder("filter-limit-catalog-warn");
        SettingsStorageLayout layout = SettingsStorageLayout.Create("FilterSpecTest");
        using (SettingsManager seed = new(folder.FullName, layout))
        {
            _ = FilterLimits.Register(seed);
            _ApplyLimit(seed, FilterLimits.Terms.Key, LimitValue.Of(500));
            seed.Save();
        }

        string settingsPath = Directory.GetFiles(folder.FullName, "*.json", SearchOption.AllDirectories)[0];
        string raw = await File.ReadAllTextAsync(settingsPath);
        await File.WriteAllTextAsync(settingsPath, raw.Replace("500", "0", StringComparison.Ordinal));
        using SettingsManager reloaded = new(folder.FullName, layout);
        reloaded.Load();
        IReadOnlyList<SettingsLoadWarning> warnings = FilterLimits.Register(reloaded);
        await Assert.That(warnings.Count).IsEqualTo(1);
        await Assert.That(warnings[0].SettingName).IsEqualTo(FilterLimits.Terms.Key);
        await Assert.That(FilterLimits.Register(reloaded).Count).IsEqualTo(0);
        await Assert.That(reloaded.GetLiveLimit(FilterLimits.Terms.Key)!.Value.Value).IsEqualTo(1_024L);
    }

    [Test]
    [Property("Card", "TEST-FILTER-LIMIT-EXPRESSION-LEN")]
    public async Task ExpressionLengthLimitEnforcesDefaultAtAboveSurrogateOffAndRange()
    {
        await Assert.That(FilterLimits.MaxExpressionLength.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(FilterLimits.MaxExpressionLength.DefaultValue.Value).IsEqualTo(65_536L);

        using SettingsManager settings = new();
        _ = FilterLimits.Register(settings);
        _ApplyLimit(settings, FilterLimits.MaxExpressionLength.Key, LimitValue.Of(10));
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        using Stack stack = builder.Build();

        // Exact limit succeeds.
        await Assert.That(Filter.Compile("tcp && udp", stack).IsSuccess).IsTrue();

        // Above limit fails without calling OnFieldNameSpan.
        int callbacks = 0;
        FilterCompileOptions opts = new() { OnFieldNameSpan = (_, _, _, _) => callbacks++ };
        FilterResult<Filter> over = Filter.Compile("tcp && udp && ip", stack, opts);
        await Assert.That(over.IsSuccess).IsFalse();
        await Assert.That(over.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(over.Error.Message).Contains("filter.maxExpressionLength");
        await Assert.That(callbacks).IsEqualTo(0);
        await Assert.That(Filter.Compile("tcp && udp && ip", stack, FilterObserverOptions.Default).IsSuccess).IsFalse();
        await Assert.That(Filter.GetCompletions("tcp && udp && ip", 0, stack).Error).IsNotNull();
        string overDefault = new string(' ', 65_540) + "tcp";
        await Assert.That(Filter.TryParse(overDefault, null, out FilterError? parseOver)).IsFalse();
        await Assert.That(parseOver!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(parseOver.Message).Contains("filter.maxExpressionLength");

        // Surrogate-pair step-back when ceiling lands on low surrogate.
        _ApplyLimit(settings, FilterLimits.MaxExpressionLength.Key, LimitValue.Of(3));
        FilterResult<Filter> surrogate = Filter.Compile("aa\U0001F600b", stack);
        await Assert.That(surrogate.Error.Position).IsEqualTo(2);
        await Assert.That(surrogate.Error.Length).IsEqualTo(3);

        // Off lifts cap.
        _ApplyLimit(settings, FilterLimits.MaxExpressionLength.Key, LimitValue.Off);
        await Assert.That(Filter.Compile(new string(' ', 70_000) + "tcp", stack).IsSuccess).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-LIMIT-NESTING")]
    public async Task NestingLimitEnforcesDefaultAtAboveOffAndRange()
    {
        await Assert.That(FilterLimits.Nesting.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(FilterLimits.Nesting.DefaultValue.Value).IsEqualTo(64L);

        using SettingsManager settings = new();
        _ = FilterLimits.Register(settings);
        _ApplyLimit(settings, FilterLimits.Nesting.Key, LimitValue.Of(4));
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        using Stack stack = builder.Build();

        // Depth 4 succeeds and depth 5 fails with SyntaxError naming filter.nesting for parens, !, not, scope, when:.
        string[] acceptedAtFour =
        [
            "((((tcp))))",
            "!!!!tcp",
            "not not not not tcp",
            "$udp { $udp { $udp { $udp { tcp } } } }",
            "flank(ip.ttl, changed, within: 1s, when: (((tcp))))",
        ];
        foreach (string expr in acceptedAtFour)
        {
            await Assert.That(Filter.Compile(expr, stack).IsSuccess).IsTrue();
        }

        string[] refusedAtFive =
        [
            "(((((tcp)))))",
            "!!!!!tcp",
            "not not not not not tcp",
            "$udp { $udp { $udp { $udp { $udp { tcp } } } } }",
            "flank(ip.ttl, changed, within: 1s, when: ((((tcp)))))",
        ];
        foreach (string expr in refusedAtFive)
        {
            FilterResult<Filter> over = Filter.Compile(expr, stack);
            await Assert.That(over.IsSuccess).IsFalse();
            await Assert.That(over.Error.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
            await Assert.That(over.Error.Message).Contains("filter.nesting");
        }

        _ApplyLimit(settings, FilterLimits.Nesting.Key, LimitValue.Off);
        string deep = new string('(', 70) + "tcp" + new string(')', 70);
        await Assert.That(Filter.Compile(deep, stack).IsSuccess).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-LIMIT-TERMS")]
    public async Task TermsLimitEnforcesDefaultAtAboveOffAndRange()
    {
        await Assert.That(FilterLimits.Terms.TryParse("0", out _, out _)).IsFalse();
        await Assert.That(FilterLimits.Terms.DefaultValue.Value).IsEqualTo(1_024L);

        using SettingsManager settings = new();
        _ = FilterLimits.Register(settings);
        _ApplyLimit(settings, FilterLimits.Terms.Key, LimitValue.Of(2));
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolRegistration.RegisterStandardProtocols(builder);
        using Stack stack = builder.Build();

        await Assert.That(Filter.Compile("tcp && udp", stack).IsSuccess).IsTrue();
        FilterResult<Filter> over = Filter.Compile("tcp && udp && ip", stack);
        await Assert.That(over.IsSuccess).IsFalse();
        await Assert.That(over.Error.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
        await Assert.That(over.Error.Message).Contains("filter.terms");
        await Assert.That(over.Error.Position).IsEqualTo(14);

        _ApplyLimit(settings, FilterLimits.Terms.Key, LimitValue.Off);
        string many = string.Join(" && ", Enumerable.Repeat("tcp", 1_030));
        await Assert.That(Filter.Compile(many, stack).IsSuccess).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-LIMIT-REGEX-TIMEOUT")]
    public async Task RegexTimeoutLimitSupportsLinearEngineTimeoutFallbackOffAndValidation()
    {
        await Assert.That(FilterLimits.RegexTimeout.TryParse("0 ms", out _, out _)).IsFalse();
        await Assert.That(FilterLimits.RegexTimeout.DefaultValue.Value).IsEqualTo(1_000L);

        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        CustomInfoProtocol infoProto = new();
        ProtocolId infoPid = builder.RegisterProtocol(infoProto);
        using Stack stack = builder.Build();

        Packet MakeInfoPacket(int id, string text)
        {
            infoProto.NextInfo = text;
            Frame frame = Frame.Create(
                id, Timestamp.FromSecs(id + 1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
                stack.FrameInterfaceRegistry).Value;
            ParseOptions opts = new(FieldTreeMode.Build, firstProtocol: infoPid);
            _ = Packet.TryParse(id, stack, frame, in opts, out Packet? pkt, out _);
            return pkt!;
        }

        // Linear-time nested quantifier evaluates a long non-matching payload cleanly without timing out.
        FilterResult<Filter> linear = Filter.Compile("packet.info matches \"^(a+)+$\"", stack);
        await Assert.That(linear.IsSuccess).IsTrue();
        Packet longNoMatch = MakeInfoPacket(0, new string('a', 500) + "!");
        await Assert.That(linear.Value.TryIsMatch(longNoMatch, out bool linearMatched, out FilterError? linearErr))
            .IsTrue();
        await Assert.That(linearMatched).IsFalse();
        await Assert.That(linearErr).IsNull();

        // Backtracking lookahead pattern exceeds a 1 ms timeout, returning RuntimeError naming filter.regexTimeout.
        FilterResult<Filter> slow = Filter.Compile(
            "packet.info matches \"^(?=(a+)+b)a+b$\"",
            stack,
            new FilterCompileOptions { RegexTimeout = TimeSpan.FromMilliseconds(1) });
        await Assert.That(slow.IsSuccess).IsTrue();
        Packet catastrophic = MakeInfoPacket(1, new string('a', 32) + "!");
        bool slowOk = slow.Value.TryIsMatch(catastrophic, out _, out FilterError? timeoutErr);
        await Assert.That(slowOk).IsFalse();
        await Assert.That(timeoutErr!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(timeoutErr.Message).Contains("filter.regexTimeout");

        // Invalid option timeout refused before lexing.
        FilterResult<Filter> badOpt = Filter.Compile(
            "packet.info == \"x\"", stack, new FilterCompileOptions { RegexTimeout = TimeSpan.Zero });
        await Assert.That(badOpt.IsSuccess).IsFalse();
        await Assert.That(badOpt.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);

        // Off option lifts timeout and evaluates backtracking pattern cleanly.
        FilterResult<Filter> offOpt = Filter.Compile(
            "packet.info matches \"(?=a)a\"",
            stack,
            new FilterCompileOptions { RegexTimeout = Timeout.InfiniteTimeSpan });
        await Assert.That(offOpt.IsSuccess).IsTrue();
        Packet simpleMatch = MakeInfoPacket(2, "a");
        await Assert.That(offOpt.Value.TryIsMatch(simpleMatch, out bool offMatched, out _)).IsTrue();
        await Assert.That(offMatched).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-COMPILE-OPTIONS")]
    public async Task CompileOptionsReportsNameSpansAndConvertsCallbackExceptions()
    {
        List<(int Start, int Length, FilterFieldNameKind Kind)> spans = [];
        FilterCompileOptions opts = new()
        {
            OnFieldNameSpan = (_, start, length, kind) => spans.Add((start, length, kind)),
        };

        await Assert.That(Filter.TryParse("tcp && $udp { udp.dstport == 53 }", opts, out _)).IsTrue();
        await Assert.That(spans).IsEquivalentTo(
        [
            (0, 3, FilterFieldNameKind.ProtocolName),
            (8, 3, FilterFieldNameKind.ScopeAnchor),
            (14, 11, FilterFieldNameKind.FieldPath),
        ]);

        FilterCompileOptions throwing = new()
        {
            OnFieldNameSpan = (_, _, _, _) => throw new InvalidOperationException("editor boom"),
        };
        bool ok = Filter.TryParse("tcp && @", throwing, out FilterError? err);
        await Assert.That(ok).IsFalse();
        await Assert.That(err!.Kind).IsEqualTo(FilterErrorKind.CallbackFailed);
        await Assert.That(err.Message).Contains("editor boom");
    }

    #endregion

    #region Lexer, literals, grammar, scopes, flanks, binding, pruning

    [Test]
    [Property("Card", "TEST-FILTER-LEXER-TOKENS")]
    public async Task LexerDisambiguatesHexRadixIpv4Ipv6SignedFloatsBracketsAndErrors()
    {
        await Assert.That(Filter.TryParse("udp.payload[10:12] == 0b:cd && eth.src == 0b:11:22:33:44:55")).IsTrue();
        await Assert.That(Filter.TryParse("ip6.src == 0b::1 && x == -10.5 && y == -1_000.5")).IsTrue();
        await Assert.That(Filter.TryParse("ip.src = 10.0.0.1", null, out FilterError? assignErr)).IsFalse();
        await Assert.That(assignErr!.Kind).IsEqualTo(FilterErrorKind.LexerError);

        FilterResult<List<Token>> fiveOctet = new FilterLexer("1.2.3.4.5").Tokenize();
        await Assert.That(fiveOctet.IsSuccess).IsFalse();
        await Assert.That(fiveOctet.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);

        FilterResult<List<Token>> emoji = new FilterLexer("\U0001F600").Tokenize();
        await Assert.That(emoji.Error.Length).IsEqualTo(2);
    }

    [Test]
    [Property("Card", "TEST-FILTER-LITERALS")]
    public async Task LiteralParserHandlesSeparatorsSignedFloatsAndExact64BitWindows()
    {
        await Assert.That(Filter.TryParse("a == 1_000.5 && b == 0.125_5 && c == -10.5 && d == 0xFFFF_FFFF_FFFF_FFFF"))
            .IsTrue();
        FilterResult<FlankWindow> bigNs = LiteralParser.ParseWindow(new FilterLexer("9007199254740993ns").Tokenize().Value[0]);
        await Assert.That(bigNs.IsSuccess).IsTrue();
        await Assert.That(bigNs.Value.Nanoseconds).IsEqualTo(9_007_199_254_740_993L);

        FilterResult<FlankWindow> fracPkt = LiteralParser.ParseWindow(new FilterLexer("1.5packets").Tokenize().Value[0]);
        await Assert.That(fracPkt.IsSuccess).IsFalse();
        await Assert.That(fracPkt.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
    }

    [Test]
    [Property("Card", "TEST-FILTER-GRAMMAR")]
    public async Task GrammarSupportsFullOperatorsAndRejectsInvalidAndV1Constructs()
    {
        await Assert.That(Filter.TryParse(
            "tcp && (udp.port in {53, 5353} || len(udp.payload) in 8..64) && eth.src[0:3] == 00:11:22")).IsTrue();

        await Assert.That(Filter.TryParse("tcp.port in {}", null, out FilterError? emptySet)).IsFalse();
        await Assert.That(emptySet!.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
        await Assert.That(Filter.TryParse("eth.src[3:3] == 00:11", null, out FilterError? emptySlice)).IsFalse();
        await Assert.That(emptySlice!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(Filter.TryParse("seq(a, b)", null, out FilterError? v1)).IsFalse();
        await Assert.That(v1!.Kind).IsEqualTo(FilterErrorKind.UnsupportedFeature);
    }

    [Test]
    [Property("Card", "TEST-FILTER-SCOPE-SYNTAX")]
    public async Task ScopeSyntaxParsesIndexedAndExistentialScopesAndRefusesNegativeIndex()
    {
        await Assert.That(Filter.TryParse("$udp[0] { udp.dstport == 53 }")).IsTrue();
        await Assert.That(Filter.TryParse("$udp { $ip { ip.ttl > 0 } }")).IsTrue();
        await Assert.That(Filter.TryParse("$udp[-1] { tcp }", null, out FilterError? neg)).IsFalse();
        await Assert.That(neg!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(Filter.TryParse("$ { tcp }", null, out FilterError? missing)).IsFalse();
        await Assert.That(missing!.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
    }

    [Test]
    [Property("Card", "TEST-FILTER-FLANK-SYNTAX")]
    public async Task FlankSyntaxValidatesArgumentsAndRefusesNestedFlankInWhen()
    {
        await Assert.That(Filter.TryParse(
            "flank(ip.ttl, from: 0, to: >= 5, by: >= 2, within: 10ms, when: udp)")).IsTrue();
        await Assert.That(Filter.TryParse("flank(ip.ttl, to: 5)", null, out FilterError? noWithin)).IsFalse();
        await Assert.That(noWithin!.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
        await Assert.That(Filter.TryParse(
            "flank(ip.ttl, changed, within: 1s, when: flank(ip.ttl, changed, within: 1s))",
            null, out FilterError? nested)).IsFalse();
        await Assert.That(nested!.Kind).IsEqualTo(FilterErrorKind.SyntaxError);
        await Assert.That(Filter.TryParse("flank(ip.ttl, by: 1.5, within: 1s)", null, out FilterError? badBy)).IsFalse();
        await Assert.That(badBy!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
    }

    [Test]
    [Property("Card", "TEST-FILTER-BINDING")]
    public async Task BindingEnforcesOrdinalPriorityTypeChecksAndBareNameSuggestions()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        await Assert.That(Filter.Compile("udp == 53", stack).Error.Kind).IsEqualTo(FilterErrorKind.TypeMismatch);
        await Assert.That(Filter.Compile("flank(dns.qry.name, by: 1, within: 1s)", stack).Error.Kind)
            .IsEqualTo(FilterErrorKind.TypeMismatch);

        FilterError typo = Filter.Compile("len(udp.srcprot) > 0", stack).Error;
        await Assert.That(typo.Kind).IsEqualTo(FilterErrorKind.UnknownField);
        await Assert.That(typo.Position).IsEqualTo(4);
        await Assert.That(typo.Length).IsEqualTo(11);
        await Assert.That(typo.Suggestion).IsEqualTo("udp.srcport");
    }

    [Test]
    [Property("Card", "TEST-FILTER-PRUNING")]
    public async Task PruningDerivesSoundSupersetInBulkAndLiveModesAndRefusesUnsafeFilters()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        using Stack otherStack = FilterTestHelper.BuildStack();
        PacketIndex index = new(stack);
        Frame udpFrame = Frame.Create(
            0, Timestamp.FromSecs(1), FilterTestHelper.BuildUdpFrame(1000, 53), LinkType.Ethernet,
            FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        ParseOptions opts = new(FieldTreeMode.Build, index: index);
        _ = Packet.TryParse(0, stack, udpFrame, in opts, out _, out _);

        Filter prunable = FilterTestHelper.CompileOrThrow("udp && !tcp", stack);
        await Assert.That(prunable.TryBuildCandidates(index, out RoaringBitmap? candidates)).IsTrue();
        await Assert.That(candidates!.Contains(0u)).IsTrue();
        await Assert.That(prunable.TryIsPresenceCandidate(index, 0u, out bool isCand)).IsTrue();
        await Assert.That(isCand).IsTrue();

        Filter unprunable = FilterTestHelper.CompileOrThrow("udp || !tcp", stack);
        await Assert.That(unprunable.TryBuildCandidates(index, out _)).IsFalse();

        PacketIndex foreign = new(otherStack);
        await Assert.That(prunable.TryBuildCandidates(foreign, out _)).IsFalse();
    }

    #endregion

    #region Comparisons, accessors, evaluation, scopes, flanks, cache, observer, lifecycle, precheck, completions, agent

    [Test]
    [Property("Card", "TEST-FILTER-COMPARE")]
    public async Task CompareCoercesBooleansAlignsFieldValueDataOrderAndDualBindsColonLiterals()
    {
        await Assert.That(FilterCompare.Apply(FieldValueData.NewBool(true), CompareOp.Equal, FieldValueData.NewU64(1)))
            .IsTrue();
        await Assert.That(FilterCompare.Compare(FieldValueData.NewF64(double.NaN), FieldValueData.NewI64(-1)))
            .IsEqualTo(FieldValueData.NewF64(double.NaN).CompareTo(FieldValueData.NewI64(-1)));

        FieldValueData macLit = LiteralParser.Parse(new FilterLexer("00:11:22:33:44:55").Tokenize().Value[0]).Value;
        await Assert.That(new ComparePredicate(CompareOp.Equal, macLit).Test(
            FieldValueData.NewBytes([0x00, 0x11, 0x22, 0x33, 0x44, 0x55]))).IsTrue();

        FieldValueData hex8 = LiteralParser.Parse(new FilterLexer("01:02:03:04:05:06:07:08").Tokenize().Value[0]).Value;
        ComparePredicate eq8 = new(CompareOp.Equal, hex8);
        await Assert.That(eq8.Test(FieldValueData.NewEui64(new Eui64(0x0102030405060708UL)))).IsTrue();
        await Assert.That(eq8.Test(FieldValueData.NewIPv6(new IPv6Address(0x0001000200030004UL, 0x0005000600070008UL))))
            .IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-ACCESSORS")]
    public async Task AccessorsSliceBigEndianComputeUtf8LengthsAndHandleFaultingStrings()
    {
        ValueAccessor slice = ValueAccessor.Slice([], 0, 2);
        await Assert.That(
            slice.TryTransform(FieldValueData.NewIPv4(new IPv4Address(0xC0A80101u)), out FieldValueData s)).IsTrue();
        _ = s.TryGetAsBytes(out ReadOnlyMemory<byte> sliceBytes);
        await Assert.That(sliceBytes.ToArray()).IsEquivalentTo([(byte)0xC0, (byte)0xA8]);

        ValueAccessor len = ValueAccessor.Length([]);
        await Assert.That(len.TryTransform(FieldValueData.NewString("héllo"), out FieldValueData l)).IsTrue();
        _ = l.TryGetAsU64(out ulong utf8Len);
        await Assert.That(utf8Len).IsEqualTo(6UL);

        ValueAccessor oob = ValueAccessor.Slice([], 4, 7);
        await Assert.That(oob.TryTransform(FieldValueData.NewIPv4(new IPv4Address(0x01020304u)), out _)).IsFalse();
    }

    [Test]
    [Property("Card", "TEST-FILTER-EVAL-TREE")]
    public async Task EvalTreeShortCircuitsFaultsAndMatchesAliases()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter alias = FilterTestHelper.CompileOrThrow("udp.port == 53", stack);
        Packet pkt = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1234, 53), 0);
        await Assert.That(alias.TryIsMatch(pkt, out bool matched, out _)).IsTrue();
        await Assert.That(matched).IsTrue();

        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        FaultingInfoProtocol proto = new();
        ProtocolId pid = builder.RegisterProtocol(proto);
        using Stack faultStack = builder.Build();
        Filter shortCircuit = FilterTestHelper.CompileOrThrow("false && packet.info == \"x\"", faultStack);
        Frame frame = Frame.Create(
            0, Timestamp.FromSecs(1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
            faultStack.FrameInterfaceRegistry).Value;
        ParseOptions opts = new(FieldTreeMode.Build, firstProtocol: pid);
        _ = Packet.TryParse(0, faultStack, frame, in opts, out Packet? faultPkt, out _);
        await Assert.That(shortCircuit.TryIsMatch(faultPkt!, out bool scMatch, out FilterError? scErr)).IsTrue();
        await Assert.That(scMatch).IsFalse();
        await Assert.That(scErr).IsNull();
    }

    [Test]
    [Property("Card", "TEST-FILTER-SCOPE-EVAL")]
    public async Task ScopeEvalMatchesBfsAnchorAndIsolatesSubtree()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Packet pkt = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53), 0);
        Filter hit = FilterTestHelper.CompileOrThrow("$udp[0] { udp.srcport == 1000 && udp.dstport == 53 }", stack);
        Filter miss = FilterTestHelper.CompileOrThrow("$udp[1] { udp.dstport == 53 }", stack);

        await Assert.That(hit.TryIsMatch(pkt, out bool m0, out _)).IsTrue();
        await Assert.That(m0).IsTrue();
        await Assert.That(miss.TryIsMatch(pkt, out bool m1, out _)).IsTrue();
        await Assert.That(m1).IsFalse();
    }

    [Test]
    [Property("Card", "TEST-FILTER-FLANK-EVAL")]
    public async Task FlankEvalEnforcesArmedTransitionsBackwardsTimestampsAndDeltaOverflow()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter armed = FilterTestHelper.CompileOrThrow("flank(ip.ttl, from: 10, to: 20, within: 5packets)", stack);

        Packet p0 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 10), 0);
        Packet p1 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 15), 1);
        Packet p2 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 20), 2);
        Packet p3 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 20), 3);

        await Assert.That(armed.TryIsMatch(p0, out bool r0, out _) && !r0).IsTrue();
        await Assert.That(armed.TryIsMatch(p1, out bool r1, out _) && !r1).IsTrue();
        await Assert.That(armed.TryIsMatch(p2, out bool r2, out _) && r2).IsTrue();
        await Assert.That(armed.TryIsMatch(p3, out bool r3, out _) && !r3).IsTrue();

        // Duplicate PacketId returns cached first verdict without re-advancing state.
        await Assert.That(armed.TryIsMatch(p2, out bool dup2, out _) && dup2).IsTrue();

        // Pairwise by: + when: gate + backwards timestamp handling.
        Filter gatedPairwise = FilterTestHelper.CompileOrThrow(
            "flank(ip.ttl, by: >= 5, within: 2s, when: udp.dstport == 53)", stack);
        Packet g0 = FilterTestHelper.Parse(
            stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 10), 0, 10_000_000_000L);
        Packet gIgnored = FilterTestHelper.Parse(
            stack, FilterTestHelper.BuildUdpFrame(1000, 80, timeToLive: 100), 1, 11_000_000_000L);
        Packet gBackwards = FilterTestHelper.Parse(
            stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 20), 2, 5_000_000_000L);
        Packet gForward = FilterTestHelper.Parse(
            stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 26), 3, 6_000_000_000L);

        await Assert.That(gatedPairwise.TryIsMatch(g0, out bool gr0, out _) && !gr0).IsTrue();
        await Assert.That(gatedPairwise.TryIsMatch(gIgnored, out bool gr1, out _) && !gr1).IsTrue();
        await Assert.That(gatedPairwise.TryIsMatch(gBackwards, out bool gr2, out _) && !gr2).IsTrue();
        await Assert.That(gatedPairwise.TryIsMatch(gForward, out bool gr3, out _) && gr3).IsTrue();

        // Armed window expiry (2-packet window expires at packet 3).
        Filter armedExpiry = FilterTestHelper.CompileOrThrow("flank(ip.ttl, from: 10, to: 20, within: 2packets)", stack);
        Packet e0 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 10), 0);
        Packet e1 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 15), 1);
        Packet e2 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 15), 2);
        Packet e3 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 20), 3);
        await Assert.That(armedExpiry.TryIsMatch(e0, out bool er0, out _) && !er0).IsTrue();
        await Assert.That(armedExpiry.TryIsMatch(e1, out bool er1, out _) && !er1).IsTrue();
        await Assert.That(armedExpiry.TryIsMatch(e2, out bool er2, out _) && !er2).IsTrue();
        await Assert.That(armedExpiry.TryIsMatch(e3, out bool er3, out _) && !er3).IsTrue();

        // Armed expiry, promotion, and 2-slot cap: pkt 0 fills Arm, pkt 1 fills Next, pkt 2 is dropped by the 2-slot
        // cap. At pkt 3 (within: 2packets) pkt 0 expires and pkt 1 promotes to Arm (firing on TTL 40 with by: >= 20).
        // When pkt 3 does not fire, pkt 1 expires at pkt 4 and pkt 4 does NOT fire because pkt 2 was dropped.
        Filter promotedFire = FilterTestHelper.CompileOrThrow(
            "flank(ip.ttl, from: <= 30, to: 40, by: >= 20, within: 2packets)", stack);
        Packet s0 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 10), 0);
        Packet s1 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 20), 1);
        Packet s2 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 25), 2);
        Packet s3Fire = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 40), 3);
        await Assert.That(promotedFire.TryIsMatch(s0, out bool pr0, out _) && !pr0).IsTrue();
        await Assert.That(promotedFire.TryIsMatch(s1, out bool pr1, out _) && !pr1).IsTrue();
        await Assert.That(promotedFire.TryIsMatch(s2, out bool pr2, out _) && !pr2).IsTrue();
        await Assert.That(promotedFire.TryIsMatch(s3Fire, out bool pr3, out _) && pr3).IsTrue();

        Filter capDropped = FilterTestHelper.CompileOrThrow(
            "flank(ip.ttl, from: <= 30, to: 45, by: >= 20, within: 2packets)", stack);
        Packet s3NoFire = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 35), 3);
        Packet s4 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 45), 4);
        await Assert.That(capDropped.TryIsMatch(s0, out bool crA0, out _) && !crA0).IsTrue();
        await Assert.That(capDropped.TryIsMatch(s1, out bool crA1, out _) && !crA1).IsTrue();
        await Assert.That(capDropped.TryIsMatch(s2, out bool crA2, out _) && !crA2).IsTrue();
        await Assert.That(capDropped.TryIsMatch(s3NoFire, out bool crA3, out _) && !crA3).IsTrue();
        await Assert.That(capDropped.TryIsMatch(s4, out bool crA4, out _) && !crA4).IsTrue();

        // Pairwise changed, arrival (to: alone — outside -> inside), and departure (from: alone — inside -> outside).
        Filter changedFilter = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 5packets)", stack);
        await Assert.That(changedFilter.TryIsMatch(p0, out bool cr0, out _) && !cr0).IsTrue();
        await Assert.That(changedFilter.TryIsMatch(p1, out bool cr1, out _) && cr1).IsTrue();

        Filter departure = FilterTestHelper.CompileOrThrow("flank(ip.ttl, from: 10, within: 5packets)", stack);
        await Assert.That(departure.TryIsMatch(p0, out bool dep0, out _) && !dep0).IsTrue();
        await Assert.That(departure.TryIsMatch(p1, out bool dep1, out _) && dep1).IsTrue();
        await Assert.That(departure.TryIsMatch(p2, out bool dep2, out _) && !dep2).IsTrue();

        Filter arrival = FilterTestHelper.CompileOrThrow("flank(ip.ttl, to: 20, within: 5packets)", stack);
        await Assert.That(arrival.TryIsMatch(p1, out bool arr0, out _) && !arr0).IsTrue();
        await Assert.That(arrival.TryIsMatch(p2, out bool arr1, out _) && arr1).IsTrue();
        await Assert.That(arrival.TryIsMatch(p3, out bool arr2, out _) && !arr2).IsTrue();

        // Faulting when: gate propagates RuntimeError and poisons the filter.
        using SettingsManager faultWhenSettings = new();
        StackBuilder faultWhenBuilder = new(faultWhenSettings, new());
        FaultingInfoProtocol faultWhenProto = new();
        ProtocolId faultWhenPid = faultWhenBuilder.RegisterProtocol(faultWhenProto);
        faultWhenProto.RegisterFields(faultWhenBuilder, faultWhenPid);
        using Stack faultWhenStack = faultWhenBuilder.Build();
        Filter faultingWhen = FilterTestHelper.CompileOrThrow(
            "flank(faultinfo.val, changed, within: 5packets, when: packet.info == \"ok\")", faultWhenStack);
        Frame fwFrame = Frame.Create(
            0, Timestamp.FromSecs(1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
            faultWhenStack.FrameInterfaceRegistry).Value;
        ParseOptions fwOpts = new(FieldTreeMode.Build, firstProtocol: faultWhenPid);
        _ = Packet.TryParse(0, faultWhenStack, fwFrame, in fwOpts, out Packet? fwPkt, out _);
        await Assert.That(faultingWhen.TryIsMatch(fwPkt!, out _, out FilterError? fwErr)).IsFalse();
        await Assert.That(fwErr!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(faultingWhen.IsPoisoned).IsTrue();

        // Signed 64-bit delta overflow (long.MinValue -> long.MaxValue) evaluates safely without OverflowException.
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        SignedDeltaProtocol deltaProto = new();
        ProtocolId deltaPid = builder.RegisterProtocol(deltaProto);
        deltaProto.RegisterFields(builder, deltaPid);
        using Stack deltaStack = builder.Build();
        Filter deltaFilter = FilterTestHelper.CompileOrThrow("flank(sdelta.val, by: >= 1, within: 5packets)", deltaStack);

        Packet MakeDelta(int id, long val)
        {
            deltaProto.NextValue = val;
            Frame frame = Frame.Create(
                id, Timestamp.FromSecs(id + 1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
                deltaStack.FrameInterfaceRegistry).Value;
            ParseOptions opts = new(FieldTreeMode.Build, firstProtocol: deltaPid);
            _ = Packet.TryParse(id, deltaStack, frame, in opts, out Packet? pkt, out _);
            return pkt!;
        }

        await Assert.That(deltaFilter.TryIsMatch(MakeDelta(0, long.MinValue), out bool d0, out FilterError? d0Err)
            && !d0 && d0Err is null).IsTrue();
        await Assert.That(deltaFilter.TryIsMatch(MakeDelta(1, long.MaxValue), out bool d1, out FilterError? d1Err)
            && !d1 && d1Err is null).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-MATCH-CACHE")]
    public async Task MatchCacheServesStatefulRequeriesDisablesAllocationAndClearsOnReset()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter stateful = FilterTestHelper.CompileOrThrow(
            "flank(ip.ttl, from: 10, to: 20, within: 5packets)", stack);
        Packet p0 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 10), 0);
        Packet p1 = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(1000, 53, timeToLive: 20), 1);

        _ = stateful.TryIsMatch(p0, out _, out _);
        _ = stateful.TryIsMatch(p1, out bool m1, out _);
        bool requery = stateful.TryIsMatch(p0, out bool cached0, out _);

        await Assert.That(m1).IsTrue();
        await Assert.That(requery).IsTrue();
        await Assert.That(cached0).IsFalse();
        await Assert.That(stateful.EvaluatedCount).IsEqualTo(2L);

        stateful.ResetState();
        await Assert.That(stateful.EvaluatedCount).IsEqualTo(0L);

        Filter uncached = Filter.Compile(
            "udp.dstport == 53", stack, new FilterCompileOptions { EnableMatchCache = false }).Value;
        _ = uncached.TryIsMatch(p0, out bool um, out _);
        await Assert.That(um).IsTrue();
        await Assert.That(uncached.EvaluatedCount).IsEqualTo(0L);
    }

    [Test]
    [Property("Card", "TEST-FILTER-OBSERVER")]
    public async Task ObserverCompilesMatchesTreeVerdictsAndRefusesScopesAndMultiFlank()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        await Assert.That(Filter.Compile("$udp { udp.dstport == 53 }", stack, FilterObserverOptions.Default).Error.Kind)
            .IsEqualTo(FilterErrorKind.NeedsFieldTree);
        await Assert.That(Filter.Compile(
            "flank(ip.ttl, changed, within: 1s) && flank(udp.srcport, changed, within: 1s)",
            stack, FilterObserverOptions.Default).Error.Kind).IsEqualTo(FilterErrorKind.SyntaxError);

        FilterObserver observer = Filter.Compile("udp.port == 53", stack, FilterObserverOptions.Default).Value;
        Frame frame = Frame.Create(
            0, Timestamp.FromSecs(1), FilterTestHelper.BuildUdpFrame(1234, 53), LinkType.Ethernet,
            FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        ParseObserver[] obs = [new() { Observer = observer, Watch = observer.ExtractionWatch }];
        ParseOptions opts = new(FieldTreeMode.Skip, observers: obs);
        _ = Packet.TryParse(0, stack, frame, in opts, out _, out _);
        await Assert.That(observer.TryReadMatch(out bool matched, out _)).IsTrue();
        await Assert.That(matched).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-LIFECYCLE-GUARDS")]
    public async Task LifecycleEnforcesAlwaysMatchGuardsPoisoningAndDerive()
    {
        await Assert.That(Filter.Compile("   ").Value.IsAlwaysMatch).IsTrue();
        await Assert.That(Filter.Compile("tcp").Error.Kind).IsEqualTo(FilterErrorKind.StackRequired);

        using Stack stackA = FilterTestHelper.BuildStack();
        using Stack stackB = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", stackA);

        Packet foreign = FilterTestHelper.Parse(stackB, FilterTestHelper.BuildUdpFrame(1000, 53), 0);
        await Assert.That(filter.TryIsMatch(foreign, out _, out FilterError? foreignErr)).IsFalse();
        await Assert.That(foreignErr!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(filter.IsPoisoned).IsFalse();

        Frame skipFrame = Frame.Create(
            0, Timestamp.FromSecs(1), FilterTestHelper.BuildUdpFrame(1000, 53), LinkType.Ethernet,
            FrameInterfaceId.Invalid, stackA.FrameInterfaceRegistry).Value;
        ParseOptions skipOpts = new(FieldTreeMode.Skip);
        _ = Packet.TryParse(0, stackA, skipFrame, in skipOpts, out Packet? skipPkt, out _);
        await Assert.That(filter.TryIsMatch(skipPkt!, out _, out FilterError? skipErr)).IsFalse();
        await Assert.That(skipErr!.Kind).IsEqualTo(FilterErrorKind.NoFieldTree);
        await Assert.That(filter.IsPoisoned).IsFalse();

        // Trigger OutOfOrder poison, then derive cleanly onto stackB.
        Packet p2 = FilterTestHelper.Parse(stackA, FilterTestHelper.BuildUdpFrame(1000, 53), 1);
        _ = filter.TryIsMatch(p2, out _, out _);
        Packet p0 = FilterTestHelper.Parse(stackA, FilterTestHelper.BuildUdpFrame(1000, 53), 0);
        await Assert.That(filter.TryIsMatch(p0, out _, out FilterError? ooo)).IsFalse();
        await Assert.That(ooo!.Kind).IsEqualTo(FilterErrorKind.OutOfOrder);
        await Assert.That(filter.IsPoisoned).IsTrue();

        await Assert.That(filter.TryDerive(stackB, out Filter? derived, out _)).IsTrue();
        await Assert.That(derived!.IsPoisoned).IsFalse();
        await Assert.That(filter.IsPoisoned).IsTrue();

        // ResetState clears poison and cached state; invalid PacketId on stateful filter poisons with RuntimeError.
        filter.ResetState();
        await Assert.That(filter.IsPoisoned).IsFalse();
        await Assert.That(filter.EvaluatedCount).IsEqualTo(0L);

        Packet invalidPkt = FilterTestHelper.Parse(stackA, FilterTestHelper.BuildUdpFrame(1000, 53), 2);
        System.Reflection.MethodInfo idSetter = typeof(Packet).GetProperty(nameof(Packet.Id))!
            .GetSetMethod(nonPublic: true)!; // Non-null: Packet.Id has a private setter.
        _ = idSetter.Invoke(invalidPkt, [PacketId.Invalid]);
        await Assert.That(filter.TryIsMatch(invalidPkt, out _, out FilterError? invalidErr)).IsFalse();
        await Assert.That(invalidErr!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(filter.IsPoisoned).IsTrue();

        // TryDerive onto an incompatible stack missing ip.ttl fails with UnknownField without altering source filter.
        using SettingsManager emptySettings = new();
        using Stack incompatibleStack = new StackBuilder(emptySettings, new()).Build();
        await Assert.That(filter.TryDerive(incompatibleStack, out Filter? missingDerived, out FilterError? deriveErr))
            .IsFalse();
        await Assert.That(missingDerived).IsNull();
        await Assert.That(deriveErr!.Kind).IsEqualTo(FilterErrorKind.UnknownField);
        await Assert.That(filter.IsPoisoned).IsTrue();
    }

    [Test]
    [Property("Card", "TEST-FILTER-PRECHECK-BRIDGE")]
    public async Task PrecheckBridgeAllowsLinearMatchesRefusesBacktrackingAndProtectsVerdicts()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter linear = FilterTestHelper.CompileOrThrow("dns.qry.name matches \"^api\\\\.\"", stack);
        Filter backtracking = FilterTestHelper.CompileOrThrow("dns.qry.name matches \"(?=a)a\"", stack);
        Filter stateful = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", stack);
        Filter scoped = FilterTestHelper.CompileOrThrow("$udp { udp.dstport == 53 }", stack);

        await Assert.That(linear.CreatePrecheckObserver()).IsNotNull();
        await Assert.That(backtracking.CreatePrecheckObserver()).IsNull();
        await Assert.That(stateful.CreatePrecheckObserver()).IsNull();
        await Assert.That(scoped.CreatePrecheckObserver()).IsNull();
        await Assert.That(Filter.AlwaysMatch.CreatePrecheckObserver()).IsNull();

        linear.RecordVerdict(PacketId.Invalid, matched: true);
        await Assert.That(linear.EvaluatedCount).IsEqualTo(0L);
        linear.RecordVerdict(new PacketId(3), matched: false);
        linear.RecordVerdict(new PacketId(3), matched: true);
        await Assert.That(linear.TryGetCachedVerdict(new PacketId(3), out bool v)).IsTrue();
        await Assert.That(v).IsFalse();
        await Assert.That(() => stateful.RecordVerdict(new PacketId(1), matched: true))
            .Throws<InvalidOperationException>();
        await Assert.That(() => Filter.AlwaysMatch.RecordVerdict(new PacketId(1), matched: true))
            .Throws<InvalidOperationException>();

        // Poisoned stateless filter ignores RecordVerdict.
        using SettingsManager faultSettings = new();
        StackBuilder faultBuilder = new(faultSettings, new());
        FaultingInfoProtocol faultProto = new();
        ProtocolId faultPid = faultBuilder.RegisterProtocol(faultProto);
        using Stack faultStack = faultBuilder.Build();
        Filter statelessPoison = FilterTestHelper.CompileOrThrow("packet.info == \"ok\"", faultStack);
        Frame faultFrame = Frame.Create(
            0, Timestamp.FromSecs(1), new byte[4], LinkType.Ethernet, FrameInterfaceId.Invalid,
            faultStack.FrameInterfaceRegistry).Value;
        ParseOptions faultOpts = new(FieldTreeMode.Build, firstProtocol: faultPid);
        _ = Packet.TryParse(0, faultStack, faultFrame, in faultOpts, out Packet? faultPkt, out _);
        _ = statelessPoison.TryIsMatch(faultPkt!, out _, out _);
        await Assert.That(statelessPoison.IsPoisoned).IsTrue();
        statelessPoison.RecordVerdict(new PacketId(9), matched: true);
        await Assert.That(statelessPoison.EvaluatedCount).IsEqualTo(0L);
    }

    [Test]
    [Property("Card", "TEST-FILTER-COMPLETIONS")]
    public async Task CompletionsReturnAccurateCandidatesAndExcludeNestedFlankInWhen()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompletions midWord = Filter.GetCompletions("udp.sr && tcp", 6, stack);
        await Assert.That(midWord.ReplaceStart).IsEqualTo(0);
        await Assert.That(midWord.ReplaceLength).IsEqualTo(6);
        await Assert.That(midWord.Prefix).IsEqualTo("udp.sr");
        await Assert.That(midWord.Items.Any(static i => i.Text == "udp.srcport")).IsTrue();

        FilterCompletions inWhen = Filter.GetCompletions("flank(ip.ttl, within: 1s, when: ", 32, stack);
        await Assert.That(inWhen.Items.Any(static i => i.Text == "flank")).IsFalse();
        await Assert.That(inWhen.Items.Any(static i => i.Text == "udp.srcport")).IsTrue();

        FilterCompletions inStr = Filter.GetCompletions("dns.qry.name == \"ud", 19, stack);
        await Assert.That(inStr.Items.Count).IsEqualTo(0);
    }

    [Test]
    [Property("Card", "TEST-FILTER-AGENT-CALLS")]
    public async Task AgentGuideWorkedCallsExecuteWithDocumentedOutcomes()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        PacketIndex index = new(stack);
        Frame frame = Frame.Create(
            0, Timestamp.FromSecs(1), FilterTestHelper.BuildUdpFrame(1234, 53, timeToLive: 64),
            LinkType.Ethernet, FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        ParseOptions treeOpts = new(FieldTreeMode.Build, index: index);
        _ = Packet.TryParse(0, stack, frame, in treeOpts, out Packet? packet, out _);

        // 1. Field-tree filter + presence pruning.
        await Assert.That(Filter.TryCompile("udp.port == 53", stack, out Filter? filter, out FilterError? err)).IsTrue();
        await Assert.That(err).IsNull();
        await Assert.That(filter!.TryIsPresenceCandidate(index, 0u, out bool candidate) && candidate).IsTrue();
        await Assert.That(filter.TryIsMatch(packet!, index, out bool matched, out _) && matched).IsTrue();

        // 2. Skip-parse FilterObserver via ParseDemand.
        await Assert.That(Filter.TryCompile(
            "ip.ttl == 64 && udp.dstport == 53", stack, FilterObserverOptions.Default,
            out FilterObserver? observer, out _)).IsTrue();
        await Assert.That(ParsePlan.TryCreate(stack, [observer!.ParseDemand], out ParsePlan? plan, out _)).IsTrue();
        ParseOptions skipOpts = plan!.Options;
        _ = Packet.TryParse(0, stack, frame, in skipOpts, out _, out _);
        await Assert.That(observer.TryReadMatch(out bool obsMatched, out _) && obsMatched).IsTrue();

        // 3. Editor completions.
        FilterCompletions completions = Filter.GetCompletions("udp.sr", 6, stack);
        await Assert.That(completions.ReplaceStart).IsEqualTo(0);
        await Assert.That(completions.ReplaceLength).IsEqualTo(6);
        await Assert.That(completions.Prefix).IsEqualTo("udp.sr");
        await Assert.That(completions.Items.Any(static i => i.Text == "udp.srcport")).IsTrue();
    }

    #endregion

    #region Helpers

    private static void _ApplyLimit(SettingsManager settings, string key, LimitValue value)
    {
        Setting setting = settings.GetSetting(key)!;
        setting.SetPendingValue(SettingValue.Limit(value));
        setting.Apply();
    }

    private sealed class SyntheticProtocol : IProtocol
    {
        public string Name => "synth";
        public string UiName => "Synthetic";
        private FieldId _Port;

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId) =>
            _Port = builder.RegisterField(protocolId, "synth.port", "Port", FieldType.U64);

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            _ = parentField.Append(_Port, FieldValue.NewU64(443));
            return data.Length;
        }
    }

    private sealed class FaultingInfoProtocol : IProtocol
    {
        public string Name => "faultinfo";
        public string UiName => "Fault Info";
        private FieldId _Val;

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId) =>
            _Val = builder.RegisterField(protocolId, "faultinfo.val", "Val", FieldType.U64);

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            if (_Val.IsValid)
            {
                _ = parentField.Append(_Val, FieldValue.NewU64(1));
            }

            parentField.SetPacketInfo(LazyString.Lazy(static () => throw new FormatException("formatter failure")));
            return data.Length;
        }
    }

    private sealed class CustomInfoProtocol : IProtocol
    {
        public string Name => "cinfo";
        public string UiName => "Custom Info";
        public string NextInfo { get; set; } = string.Empty;

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            parentField.SetPacketInfo(NextInfo);
            return data.Length;
        }
    }

    private sealed class SignedDeltaProtocol : IProtocol
    {
        public string Name => "sdelta";
        public string UiName => "Signed Delta";
        private FieldId _Val;
        public long NextValue { get; set; }

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId) =>
            _Val = builder.RegisterField(protocolId, "sdelta.val", "Value", FieldType.I64);

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            _ = parentField.Append(_Val, FieldValue.NewI64(NextValue));
            return data.Length;
        }
    }

    #endregion
}
