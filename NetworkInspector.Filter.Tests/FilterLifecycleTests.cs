// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Tests;

/// <summary>Covers the match cache, poisoning, state reset and stack rebinding.</summary>
internal sealed class FilterLifecycleTests
{
    #region Match cache

    [Test]
    public async Task Cache_RecordsEvaluatedAndMatchedPackets()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", stack);
        Packet match = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        Packet miss = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(99, 1024), 1);

        await Assert.That(FilterTestHelper.MatchOrThrow(filter, match)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, miss)).IsFalse();

        await Assert.That(filter.EvaluatedCount).IsEqualTo(2L);
        await Assert.That(filter.EvaluatedPackets.Contains(0)).IsTrue();
        await Assert.That(filter.EvaluatedPackets.Contains(1)).IsTrue();
        await Assert.That(filter.MatchedPackets.Contains(0)).IsTrue();
        await Assert.That(filter.MatchedPackets.Contains(1)).IsFalse();
    }

    [Test]
    public async Task Cache_ReQuery_ReusesStoredVerdict()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", stack);
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);

        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();

        await Assert.That(filter.EvaluatedCount).IsEqualTo(1L);
    }

    [Test]
    public async Task Cache_UnidentifiedPacket_IsEvaluatedButNotCached()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("eth", stack);
        // TryParse rejects PacketId.Invalid. The cache still ignores a negative id, so a
        // parsed packet's id is replaced after the field tree exists.
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        System.Reflection.MethodInfo setter = typeof(Packet).GetProperty(nameof(Packet.Id))!
            .GetSetMethod(nonPublic: true)!;
        setter.Invoke(packet, [PacketId.Invalid]);

        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();

        await Assert.That(filter.EvaluatedCount).IsEqualTo(0L);
    }

    [Test]
    public async Task Cache_ReQueryOfStatefulFilter_DoesNotAdvanceState()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", stack);
        Packet first = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 64), 0);
        Packet second = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 63), 1);

        _ = FilterTestHelper.MatchOrThrow(filter, first);
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, second)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, second)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, first)).IsFalse();

        await Assert.That(filter.IsPoisoned).IsFalse();
    }

    [Test]
    public async Task Cache_ResetState_ClearsVerdicts()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", stack);
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);

        _ = FilterTestHelper.MatchOrThrow(filter, packet);
        filter.ResetState();

        await Assert.That(filter.EvaluatedCount).IsEqualTo(0L);
        await Assert.That(filter.EvaluatedPackets.IsEmpty).IsTrue();
        await Assert.That(filter.MatchedPackets.IsEmpty).IsTrue();
    }

    [Test]
    public async Task Cache_Disabled_DoesNotStoreVerdicts()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { EnableMatchCache = false };
        Filter filter = Filter.Compile("udp.srcport == 53", stack, options).Value;
        Packet packet = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);

        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, packet)).IsTrue();
        await Assert.That(filter.EvaluatedCount).IsEqualTo(0L);
    }

    [Test]
    public async Task Cache_DisabledOnStatefulFilter_IsStillUsed()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { EnableMatchCache = false };
        Filter filter = Filter.Compile("flank(ip.ttl, changed, within: 1s)", stack, options).Value;
        Packet first = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 64), 0, 0);
        Packet second = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 63), 1, 1_000_000L);
        Packet third = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 63), 2, 2_000_000L);

        _ = FilterTestHelper.MatchOrThrow(filter, first);
        bool once = FilterTestHelper.MatchOrThrow(filter, second);
        bool twice = FilterTestHelper.MatchOrThrow(filter, second);
        bool next = FilterTestHelper.MatchOrThrow(filter, third);

        await Assert.That(once).IsTrue();
        await Assert.That(twice).IsTrue();
        await Assert.That(next).IsFalse();
        await Assert.That(filter.EvaluatedCount).IsEqualTo(3L);
    }

    [Test]
    public async Task Cache_DisabledOnDerivedStatefulFilter_IsStillUsed()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        using Stack other = FilterTestHelper.BuildStack();
        FilterCompileOptions options = new() { EnableMatchCache = false };
        Filter source = Filter.Compile("flank(ip.ttl, changed, within: 1s)", stack, options).Value;
        _ = source.TryDerive(other, out Filter? derived, out _);
        Packet packet = FilterTestHelper.Parse(other, FilterTestHelper.BuildUdpFrame(53, 1024, 64), 0, 0);

        _ = FilterTestHelper.MatchOrThrow(derived!, packet);

        await Assert.That(derived!.EvaluatedCount).IsEqualTo(1L);
    }

    [Test]
    public async Task TryIsMatch_NullPacket_Throws()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp", stack);

        await Assert.That(() => filter.TryIsMatch(null!, out _, out _)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Poison

    [Test]
    public async Task Poison_OutOfOrderPacketOnStatefulFilter()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", stack);
        Packet later = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 64), 0);
        Packet earlier = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 63), 1);

        _ = FilterTestHelper.MatchOrThrow(filter, earlier);
        bool produced = filter.TryIsMatch(later, out bool matched, out FilterError? failure);

        await Assert.That(produced).IsFalse();
        await Assert.That(matched).IsFalse();
        await Assert.That(failure!.Kind).IsEqualTo(FilterErrorKind.OutOfOrder);
        await Assert.That(filter.IsPoisoned).IsTrue();
        await Assert.That(filter.PoisonError).IsNotNull();
    }

    [Test]
    public async Task Poison_StaysPoisonedUntilReset()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", stack);
        Packet later = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 64), 0);
        Packet earlier = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 63), 1);
        Packet fresh = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024, 62), 2);

        _ = FilterTestHelper.MatchOrThrow(filter, earlier);
        _ = filter.TryIsMatch(later, out _, out _);

        await Assert.That(filter.TryIsMatch(fresh, out _, out FilterError? stillFailing)).IsFalse();
        await Assert.That(stillFailing).IsNotNull();

        filter.ResetState();

        await Assert.That(filter.IsPoisoned).IsFalse();
        await Assert.That(filter.PoisonError).IsNull();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, fresh)).IsFalse();
    }

    [Test]
    public async Task Poison_StatelessFilter_AcceptsOutOfOrderPackets()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", stack);
        Packet later = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        Packet earlier = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 1);

        await Assert.That(FilterTestHelper.MatchOrThrow(filter, earlier)).IsTrue();
        await Assert.That(FilterTestHelper.MatchOrThrow(filter, later)).IsTrue();
        await Assert.That(filter.IsPoisoned).IsFalse();
    }

    #endregion

    #region Derive

    [Test]
    public async Task TryDerive_ProducesIndependentFilterOnNewStack()
    {
        using Stack first = FilterTestHelper.BuildStack();
        using Stack second = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", first);
        Packet packet = FilterTestHelper.Parse(first, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        _ = FilterTestHelper.MatchOrThrow(filter, packet);

        bool derived = filter.TryDerive(second, out Filter? clone, out FilterError? failure);

        await Assert.That(derived).IsTrue();
        await Assert.That(failure).IsNull();
        await Assert.That(clone!.Expression).IsEqualTo(filter.Expression);
        await Assert.That(clone.Stack).IsSameReferenceAs(second);
        await Assert.That(clone.EvaluatedCount).IsEqualTo(0L);

        Packet onSecond = FilterTestHelper.Parse(second, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        await Assert.That(FilterTestHelper.MatchOrThrow(clone, onSecond)).IsTrue();
    }

    [Test]
    public async Task TryDerive_ClearsPoison()
    {
        using Stack first = FilterTestHelper.BuildStack();
        using Stack second = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", first);
        Packet later = FilterTestHelper.Parse(first, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        Packet earlier = FilterTestHelper.Parse(first, FilterTestHelper.BuildUdpFrame(53, 1024), 1);
        _ = FilterTestHelper.MatchOrThrow(filter, earlier);
        _ = filter.TryIsMatch(later, out _, out _);

        bool derived = filter.TryDerive(second, out Filter? clone, out _);

        await Assert.That(derived).IsTrue();
        await Assert.That(filter.IsPoisoned).IsTrue();
        await Assert.That(clone!.IsPoisoned).IsFalse();
    }

    [Test]
    public async Task TryDerive_NullStack_Throws()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp", stack);

        await Assert.That(() => filter.TryDerive(null!, out _, out _)).Throws<ArgumentNullException>();
    }

    #endregion

    #region Pre-check support

    [Test]
    [Arguments("udp.srcport == 53", true)]
    [Arguments("udp && udp.dstport in 1024..2048", true)]
    [Arguments("!(eth.type == 2048) || eth.src == 66:77:88:99:aa:bb", true)]
    [Arguments("flank(ip.ttl, changed, within: 1s)", false)]
    [Arguments("udp && flank(udp.srcport, changed, within: 4packets)", false)]
    [Arguments("$udp { udp.srcport == 53 }", false)]
    [Arguments("dns.qry.name matches \"^a\"", true)]
    [Arguments("udp && !(dns.qry.name matches \"^a\")", true)]
    [Arguments("dns.qry.name matches \"(?=a)a\"", false)]
    [Arguments("udp && !(dns.qry.name matches \"(a)\\\\1\")", false)]
    public async Task CreatePrecheckObserverOnlyForStatelessUnscopedFiltersWithoutBacktrackingRegex(string expression,
        bool eligible)
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow(expression, stack);

        FilterObserver? observer = filter.CreatePrecheckObserver();

        await Assert.That(observer is not null).IsEqualTo(eligible);
    }

    [Test]
    public async Task CreatePrecheckObserverAlwaysMatchReturnsNull()
    {
        await Assert.That(Filter.AlwaysMatch.CreatePrecheckObserver()).IsNull();
    }

    [Test]
    public async Task RecordVerdictIsServedByTheCacheLikeAnEvaluatedVerdict()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = FilterTestHelper.CompileOrThrow("udp.srcport == 53", stack);
        bool knownBefore = filter.TryGetCachedVerdict(0, out _);

        filter.RecordVerdict(0, matched: false);
        filter.RecordVerdict(1, matched: true);
        bool knownZero = filter.TryGetCachedVerdict(0, out bool zero);
        bool knownOne = filter.TryGetCachedVerdict(1, out bool one);

        // A recorded non-match is authoritative for a later TryIsMatch of the same id, as a stored verdict is.
        Packet matching = FilterTestHelper.Parse(stack, FilterTestHelper.BuildUdpFrame(53, 1024), 0);
        bool evaluated = filter.TryIsMatch(matching, out bool matched, out _);

        await Assert.That(knownBefore).IsFalse();
        await Assert.That(knownZero).IsTrue();
        await Assert.That(zero).IsFalse();
        await Assert.That(knownOne).IsTrue();
        await Assert.That(one).IsTrue();
        await Assert.That(evaluated).IsTrue();
        await Assert.That(matched).IsFalse();
        await Assert.That(filter.EvaluatedCount).IsEqualTo(2L);
    }

    [Test]
    public async Task TryGetCachedVerdictWithoutMatchCacheKnowsNothing()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter filter = Filter.Compile("udp.srcport == 53", stack, new FilterCompileOptions { EnableMatchCache = false }).Value;

        filter.RecordVerdict(0, matched: false);

        await Assert.That(filter.TryGetCachedVerdict(0, out _)).IsFalse();
    }

    [Test]
    public async Task RecordVerdictOnStatefulOrAlwaysMatchThrows()
    {
        using Stack stack = FilterTestHelper.BuildStack();
        Filter stateful = FilterTestHelper.CompileOrThrow("flank(ip.ttl, changed, within: 1s)", stack);

        await Assert.That(() => stateful.RecordVerdict(0, matched: false)).Throws<InvalidOperationException>();
        await Assert.That(() => Filter.AlwaysMatch.RecordVerdict(0, matched: false))
            .Throws<InvalidOperationException>();
    }

    #endregion
}
