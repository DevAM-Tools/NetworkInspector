// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Tests;

/// <summary>Covers runtime failures: regex timeouts, throwing backends and failed rebinding.</summary>
internal sealed class FilterFailureTests
{
    #region Fakes

    /// <summary>A backend whose compiled program throws on every packet.</summary>
    private sealed class ThrowingCodegen(bool stateful) : IFilterCodegen
    {
        /// <inheritdoc />
        public FilterResult<CompiledFilterProgram> Compile(
            FilterProgram program,
            SymbolResolver resolver,
            FilterCompileOptions? options)
        {
            FlankRuntime[] flanks = stateful
                ?
                [
                    new FlankRuntime(
                        ValueAccessor.Direct([new FieldId(1)]),
                        from: null,
                        to: null,
                        by: null,
                        isAnyChange: true,
                        FlankWindow.FromNanoseconds(1_000_000_000L)),
                ]
                : [];
            return new CompiledFilterProgram(
                static _ => throw new InvalidOperationException("boom"),
                flanks);
        }
    }

    #endregion

    #region Regex timeout

    [Test]
    public async Task Match_RegexTimeout_PoisonsWithRuntimeError()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { RegexTimeout = TimeSpan.FromTicks(1) };
        FilterResult<Filter> compiled = Filter.Compile("dns.qry.name matches \"(?=^(a+)+$)\"", stack, options);
        await Assert.That(compiled.IsSuccess).IsTrue();

        Packet packet = FilterTestHelper.Parse(
            stack,
            FilterTestHelper.BuildDnsQueryFrame(label: new string('a', 60)));

        bool produced = compiled.Value.TryIsMatch(packet, out bool matched, out FilterError? failure);

        await Assert.That(produced).IsFalse();
        await Assert.That(matched).IsFalse();
        await Assert.That(failure!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(compiled.Value.IsPoisoned).IsTrue();
    }

    [Test]
    public async Task Match_NestedQuantifierWithoutLookaround_RunsLinearAndNeverTimesOut()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { RegexTimeout = TimeSpan.FromTicks(1) };
        Filter filter = Filter.Compile("dns.qry.name matches \"^(a+)+$\"", stack, options).Value;
        Packet packet = FilterTestHelper.Parse(
            stack,
            FilterTestHelper.BuildDnsQueryFrame(label: new string('a', 60) + "b"));

        bool produced = filter.TryIsMatch(packet, out bool matched, out FilterError? failure);

        await Assert.That(produced).IsTrue();
        await Assert.That(failure).IsNull();
        await Assert.That(matched).IsFalse();
        await Assert.That(filter.IsPoisoned).IsFalse();
    }

    #endregion

    #region Regex timeout option

    [Test]
    [Arguments(0L, "(?=a)a")]
    [Arguments(-20_000L, "(?=a)a")]
    [Arguments(21_474_836_470_000L, "(?=a)a")]
    [Arguments(0L, "a+")]
    public async Task CompileRejectsOutOfRangeRegexTimeoutAsOptionError(long ticks, string pattern)
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { RegexTimeout = TimeSpan.FromTicks(ticks) };

        FilterResult<Filter> compiled = Filter.Compile(Invariant($"dns.qry.name matches \"{pattern}\""), stack, options);

        await Assert.That(compiled.IsSuccess).IsFalse();
        await Assert.That(compiled.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(compiled.Error.Message).Contains("RegexTimeout");
        await Assert.That(compiled.Error.Message).Contains("2147483646");
        await Assert.That(compiled.Error.Message).DoesNotContain("Invalid regular expression");
    }

    [Test]
    public async Task TryParseRejectsOutOfRangeRegexTimeoutAsOptionError()
    {
        FilterCompileOptions options = new() { RegexTimeout = TimeSpan.Zero };

        bool parsed = Filter.TryParse("dns.qry.name matches \"(?=a)a\"", options, out FilterError? failure);

        await Assert.That(parsed).IsFalse();
        await Assert.That(failure!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(failure.Message).Contains("RegexTimeout");
    }

    [Test]
    [Arguments("")]
    [Arguments("   \t\r\n  ")]
    [Property("Card", "TEST-FILTER-LIMIT-REGEX-TIMEOUT")]
    public async Task BlankExpressionsValidateRegexTimeoutAcrossAllEntryPoints(string blank)
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions bad = new() { RegexTimeout = TimeSpan.Zero };
        FilterCompileOptions infinite = new()
        {
            RegexTimeout = System.Text.RegularExpressions.Regex.InfiniteMatchTimeout,
        };

        FilterResult<Filter> compileBad = Filter.Compile(blank, stack, bad);
        await Assert.That(compileBad.IsSuccess).IsFalse();
        await Assert.That(compileBad.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);

        FilterResult<FilterObserver> observerBad = Filter.Compile(
            blank, stack, new FilterObserverOptions { Compile = bad });
        await Assert.That(observerBad.IsSuccess).IsFalse();
        await Assert.That(observerBad.Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);

        bool parseBad = Filter.TryParse(blank, bad, out FilterError? parseErr);
        await Assert.That(parseBad).IsFalse();
        await Assert.That(parseErr!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);

        // Infinite timeout remains accepted and returns the shared AlwaysMatch instances.
        FilterResult<Filter> compileOk = Filter.Compile(blank, stack, infinite);
        await Assert.That(compileOk.IsSuccess).IsTrue();
        await Assert.That(ReferenceEquals(compileOk.Value, Filter.AlwaysMatch)).IsTrue();

        FilterResult<FilterObserver> observerOk = Filter.Compile(blank, stack,
            new FilterObserverOptions { Compile = infinite });
        await Assert.That(observerOk.IsSuccess).IsTrue();
        await Assert.That(ReferenceEquals(observerOk.Value, FilterObserver.AlwaysMatch)).IsTrue();

        await Assert.That(Filter.TryParse(blank, infinite, out _)).IsTrue();
    }

    [Test]
    public async Task FailedIndexBindUnbindsPacketAndAllowsSubsequentReuse()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = Filter.Compile("dns.qry.name == \"example.com\"", stack).Value;
        Packet firstPacket = FilterTestHelper.Parse(stack, FilterTestHelper.BuildDnsQueryFrame(label: "example"));
        ThrowingStackIndex badIndex = new();

        await Assert.That(() => filter.TryIsMatch(firstPacket, badIndex, out _, out _))
            .Throws<InvalidOperationException>();

        // Filter remains healthy and reusable for a subsequent packet without pinning the failed bind.
        Packet secondPacket = FilterTestHelper.Parse(stack, FilterTestHelper.BuildDnsQueryFrame(label: "other"));
        bool ok = filter.TryIsMatch(secondPacket, out bool matched, out FilterError? error);
        await Assert.That(ok).IsTrue();
        await Assert.That(matched).IsFalse();
        await Assert.That(error).IsNull();
    }

    /// <summary>Custom index whose <see cref="Stack"/> getter throws during <c>FilterEvalContext.Bind</c>.</summary>
    private sealed class ThrowingStackIndex : IPacketIndexReader
    {
        public Stack Stack => throw new InvalidOperationException("index stack boom");
        public int GroupCount => 0;
        public int ProtocolCount => 0;
        public PresenceQuery Query() => throw new NotSupportedException();
        public ReadOnlyRoaringBitmap GetGroupBitmap(IndexGroupId groupId) => default;
        public ReadOnlyRoaringBitmap GetProtocolBitmap(ProtocolId protocolId) => default;
        public ReadOnlyRoaringBitmap GetFieldBitmap(FieldId fieldId) => default;
        public long GroupCardinality(IndexGroupId groupId) => 0;
        public long ProtocolCardinality(ProtocolId protocolId) => 0;
        public bool TryGetGroupBitmap(IndexGroupId groupId, out ReadOnlyRoaringBitmap bitmap)
        {
            bitmap = default;
            return false;
        }
        public bool TryGetProtocolBitmap(ProtocolId protocolId, out ReadOnlyRoaringBitmap bitmap)
        {
            bitmap = default;
            return false;
        }
        public bool TryGetFieldBitmap(FieldId fieldId, out ReadOnlyRoaringBitmap bitmap)
        {
            bitmap = default;
            return false;
        }
        public bool TryGroupCardinality(IndexGroupId groupId, out long count)
        {
            count = 0;
            return false;
        }
        public bool TryProtocolCardinality(ProtocolId protocolId, out long count)
        {
            count = 0;
            return false;
        }
    }

    [Test]
    public async Task ObserverCompileRejectsOutOfRangeRegexTimeoutAsOptionError()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterObserverOptions options = new() { Compile = new FilterCompileOptions { RegexTimeout = TimeSpan.Zero } };

        bool compiled = Filter.TryCompile("dns.qry.name matches \"(?=a)a\"", stack, in options, out _, out FilterError? failure);

        await Assert.That(compiled).IsFalse();
        await Assert.That(failure!.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        await Assert.That(failure.Message).Contains("RegexTimeout");
    }

    [Test]
    [Arguments(1L)]
    [Arguments(-10_000L)]
    [Arguments(21_474_836_460_000L)]
    public async Task CompileAcceptsBoundaryRegexTimeouts(long ticks)
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { RegexTimeout = TimeSpan.FromTicks(ticks) };

        FilterResult<Filter> compiled = Filter.Compile("dns.qry.name matches \"(?=a)a\"", stack, options);

        await Assert.That(compiled.IsSuccess).IsTrue();
    }

    [Test]
    public async Task TryBuildRegexRejectsOutOfRangeTimeoutAsCallerBug()
    {
        await Assert.That(() => FilterBinder.TryBuildRegex("(?=a)a", TimeSpan.Zero, out _))
            .Throws<ArgumentOutOfRangeException>();
    }

    #endregion

    #region Throwing backend

    [Test]
    public async Task Match_EvaluationThrows_Stateful_PoisonsWithRuntimeError()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { Codegen = new ThrowingCodegen(stateful: true) };
        Filter filter = Filter.Compile("udp", stack, options).Value;
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024));

        await Assert.That(filter.IsStateful).IsTrue();

        bool produced = filter.TryIsMatch(packet, out bool matched, out FilterError? failure);

        await Assert.That(produced).IsFalse();
        await Assert.That(matched).IsFalse();
        await Assert.That(failure!.Kind).IsEqualTo(FilterErrorKind.RuntimeError);
        await Assert.That(failure.Message).Contains("InvalidOperationException");
        await Assert.That(filter.IsPoisoned).IsTrue();
    }

    [Test]
    public async Task Match_EvaluationThrows_Stateless_Propagates()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { Codegen = new ThrowingCodegen(stateful: false) };
        Filter filter = Filter.Compile("udp", stack, options).Value;
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024));

        await Assert.That(filter.IsStateful).IsFalse();
        await Assert.That(() => filter.TryIsMatch(packet, out _, out _))
            .Throws<InvalidOperationException>()
            .WithMessage("boom");
        await Assert.That(filter.IsPoisoned).IsFalse();

        // Unbind must have run: a second eval rebinds cleanly and still surfaces the bug.
        await Assert.That(() => filter.TryIsMatch(packet, out _, out _))
            .Throws<InvalidOperationException>()
            .WithMessage("boom");
        await Assert.That(filter.IsPoisoned).IsFalse();
    }

    #endregion

    #region Derive failure

    [Test]
    public async Task TryDerive_StackWithoutTheField_ReportsError()
    {
        using Stack full = FilterTestHelper.BuildStack();
        using Stack ethernetOnly = FilterTestHelper.BuildEthernetOnlyStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", full);

        bool derived = filter.TryDerive(ethernetOnly, out Filter? clone, out FilterError? failure);

        await Assert.That(derived).IsFalse();
        await Assert.That(clone).IsNull();
        await Assert.That(failure!.Kind).IsEqualTo(FilterErrorKind.UnknownField);
    }

    #endregion
}
