// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Core.Tests;

/// <summary>
/// Parity and edge-case tests for <c>NetworkInspector.Core</c>: description validation, strict extraction watches with
/// per-container declared lazy groups, auto-assigned field index groups, 64-bit reassembly counters, nested lazy
/// refusal, interface limit ceiling, and IEEE-754 U64/F64 boundary ordering.
/// </summary>
internal sealed class CoreParityTests
{
    #region Description validation

    [Test]
    public async Task IsValidDescription_AcceptsMultilineUnicodeAndRejectsOtherControls()
    {
        await Assert.That(NameValidation.IsValidDescription("")).IsTrue();
        await Assert.That(NameValidation.IsValidDescription("Line 1\nLine 2\r\n% & 日本語")).IsTrue();
        await Assert.That(NameValidation.IsValidDescription("has\ttab")).IsFalse();
        await Assert.That(NameValidation.IsValidDescription("has\0nul")).IsFalse();
        await Assert.That(NameValidation.IsValidDescription("has\u001Besc")).IsFalse();
        await Assert.That(NameValidation.IsValidDescription("has\u007Fdel")).IsFalse();
        await Assert.That(NameValidation.IsValidDescription("has\u0085nel")).IsFalse();
    }

    [Test]
    public async Task StackBuilderAndInterfaceRegistryRejectInvalidDescriptionsWithoutMutatingState()
    {
        using SettingsManager settings = new();
        FrameInterfaceRegistry registry = new();
        StackBuilder builder = new(settings, registry);
        ProtocolId goodProto = builder.RegisterProtocol(new DescProto("desc.good", "Good", "Line 1\nLine 2"));
        FieldId goodField = builder.RegisterField(goodProto, "desc.good.a", "A", FieldType.U64, "Valid\r\ndesc");

        int protoCountBefore = builder.ProtocolCount;
        int fieldCountBefore = builder.FieldCount;
        int aliasCountBefore = builder.FieldAliasGroupCount;
        int tableCountBefore = builder.ProtocolTableCount;
        int postCountBefore = builder.PostParserCount;
        int heurCountBefore = builder.HeuristicProtocolTableCount;

        await Assert.That(() => builder.RegisterProtocol(new DescProto("desc.bad", "Bad", "bad\tdesc")))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.RegisterField(goodProto, "desc.bad.f", "Bad", FieldType.U64, "bad\0desc"))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.RegisterFieldAliasGroup(goodProto, "desc.bad.alias", "bad\u001Bdesc", [goodField]))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.RegisterProtocolTable("desc.bad.tbl", "Bad", ProtocolTableKeyType.U64, "bad\u007F"))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.RegisterPostParser(goodProto, 0, "bad\u0085desc"))
            .Throws<ArgumentException>();
        await Assert.That(() => builder.RegisterHeuristicProtocolTable(goodProto, "desc.bad.ht", "Bad", "bad\tdesc"))
            .Throws<ArgumentException>();

        await Assert.That(builder.ProtocolCount).IsEqualTo(protoCountBefore);
        await Assert.That(builder.FieldCount).IsEqualTo(fieldCountBefore);
        await Assert.That(builder.FieldAliasGroupCount).IsEqualTo(aliasCountBefore);
        await Assert.That(builder.ProtocolTableCount).IsEqualTo(tableCountBefore);
        await Assert.That(builder.PostParserCount).IsEqualTo(postCountBefore);
        await Assert.That(builder.HeuristicProtocolTableCount).IsEqualTo(heurCountBefore);

        using NullSource source = new();
        FrameSourceId sourceId = registry.RegisterSource(source);
        await Assert.That(() => registry.Register(sourceId, "eth0", "bad\tdesc")).Throws<ArgumentException>();
        await Assert.That(registry.Count).IsEqualTo(0);
        await Assert.That(() => new FrameInterfaceInfo(new FrameInterfaceId(0), sourceId, "eth0", "bad\0desc", null))
            .Throws<ArgumentException>();

        FrameInterfaceId okIface = registry.Register(sourceId, "eth0", "Multi\nline");
        await Assert.That(registry.Get(okIface)!.Description).IsEqualTo("Multi\nline");
    }

    #endregion

    #region Strict extraction watch, declared lazy groups, and auto-assigned index groups

    [Test]
    public async Task RegisterField_WithoutExplicitGroup_AutoAssignsFieldNamedIndexGroup()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        ProtocolId protoId = builder.RegisterProtocol(new DescProto("auto.grp", "Auto Group", null));
        FieldId fieldId = builder.RegisterField(protoId, "auto.grp.val", "Val", FieldType.U64);
        using Stack stack = builder.Build();

        IndexGroupId groupId = stack.GetFieldIndexGroup(fieldId);
        IndexGroupInfo? groupInfo = stack.GetIndexGroup(groupId);
        IndexGroupId errorGroup = stack.GetFieldIndexGroup(stack.PacketErrorFieldId);
        IndexGroupId choiceGroup = stack.GetFieldIndexGroup(stack.PacketChoiceFieldId);

        await Assert.That(groupId.IsValid).IsTrue();
        await Assert.That(groupInfo?.Name).IsEqualTo("auto.grp.val");
        await Assert.That(stack.GetIndexGroup(errorGroup)?.Name).IsEqualTo("packet.error");
        await Assert.That(stack.GetIndexGroup(choiceGroup)?.Name).IsEqualTo("packet.choice");
    }

    [Test]
    [Property("Card", "TEST-FIELD-WATCH-SHAPES")]
    public async Task ForExtraction_AcceptsStrictlyRequestedFieldsAndRespectsDeclaredLazyGroups()
    {
        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        DeclaredGroupsProtocol proto = new();
        ProtocolId protoId = builder.RegisterProtocol(proto);
        proto.RegisterFields(builder, protoId);
        using Stack stack = builder.Build();

        FieldWatch watch = FieldWatch.ForExtraction(stack, proto.FieldA);
        await Assert.That(watch.Accepts(proto.FieldA)).IsTrue();
        await Assert.That(watch.Accepts(proto.SiblingEager)).IsFalse();
        await Assert.That(watch.Accepts(proto.FieldB)).IsFalse();
        await Assert.That(watch.Accepts(proto.ContainerA)).IsFalse();
        await Assert.That(watch.Accepts(proto.ContainerB)).IsFalse();

        // In Skip mode, ForExtraction(FieldA) delivers ONLY FieldA, expands ContainerA (declares GroupA),
        // and leaves ContainerB (declares GroupB, same protocol!) completely closed.
        ListWatch recorder = new();
        ParseObserver[] observers = [new() { Observer = recorder, Watch = watch }];
        ParseOptions skipOptions = new(FieldTreeMode.Skip, observers: observers, firstProtocol: protoId);
        Frame frame = Frame.Create(0, Timestamp.FromSecs(0), new byte[4], LinkType.Ethernet,
            FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;

        bool parsed = Packet.TryParse(0, stack, frame, in skipOptions, out _, out _);

        await Assert.That(parsed).IsTrue();
        await Assert.That(recorder.Ids.ToArray()).IsEquivalentTo(new[] { proto.FieldA });
        await Assert.That(proto.ContainerACalls).IsEqualTo(1);
        await Assert.That(proto.ContainerBCalls).IsEqualTo(0);

        // In Build mode, targeted TryGetFieldValue(FieldB, materialize: true) expands ONLY ContainerB.
        proto.ResetCalls();
        ParseOptions buildOptions = new(FieldTreeMode.Build, firstProtocol: protoId);
        Frame frame1 = Frame.Create(1, Timestamp.FromSecs(1), new byte[4], LinkType.Ethernet,
            FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;
        bool built = Packet.TryParse(1, stack, frame1, in buildOptions, out Packet? packet, out _);

        await Assert.That(built).IsTrue();
        await Assert.That(packet!.TryGetFieldValue(proto.FieldB, out FieldValue valB, materialize: true)).IsTrue();
        await Assert.That(valB.Data.TryGetAsU64(out ulong numB) && numB == 202UL).IsTrue();
        await Assert.That(proto.ContainerACalls).IsEqualTo(0);
        await Assert.That(proto.ContainerBCalls).IsEqualTo(1);
    }

    #endregion

    #region 64-bit counters and limits parity

    [Test]
    public async Task ReassemblyCountersAre64BitAndSaturatingInterlockedLongSaturates()
    {
        await Assert.That(typeof(SequenceStreamBuffer)
            .GetProperty(nameof(SequenceStreamBuffer.BufferedLength))!.PropertyType).IsEqualTo(typeof(long));
        await Assert.That(typeof(FragmentReassembler<int>)
            .GetProperty(nameof(FragmentReassembler<int>.ReassembledCount))!.PropertyType).IsEqualTo(typeof(long));
        await Assert.That(typeof(FragmentReassembler<int>)
            .GetProperty(nameof(FragmentReassembler<int>.EvictedCount))!.PropertyType).IsEqualTo(typeof(long));

        long counter = long.MaxValue - 1;
        await Assert.That(Concurrency.SaturatingInterlocked.Increment(ref counter)).IsEqualTo(long.MaxValue);
        await Assert.That(Concurrency.SaturatingInterlocked.Increment(ref counter)).IsEqualTo(long.MaxValue);
        await Assert.That(counter).IsEqualTo(long.MaxValue);
    }

    [Test]
    public async Task CoreLimitsCatalog_MaxInterfacesAndHitFormattingMatchParityContract()
    {
        await Assert.That(CoreLimits.MaxInterfaces.Maximum).IsEqualTo(536_870_908L);
        await Assert.That(CoreLimits.All.Count).IsEqualTo(10);
        await Assert.That(CoreLimits.All.Any(static d => d.Key == "packet.maxLazyDepth")).IsFalse();

        string hit = CoreLimits.MaxValueCacheRows.HitMessage(
            "Cache reached 1000000 rows", LimitValue.Of(1_000_000));
        await Assert.That(hit).Contains("Limit: 1000000 (setting valuecache.maxRows).");
    }

    #endregion

    #region U64 vs F64 IEEE-754 boundary ordering

    [Test]
    [Property("Card", "TEST-FIELD-VALUE-COMPARE")]
    public async Task FieldValueData_U64VsF64_OrdersExactAtLargestFiniteDoubleBelow2To64()
    {
        // 18446744073709549568.0 is 2^64 - 2048, the largest IEEE-754 double strictly below 2^64.
        // 18446744073709551615.0 rounds in IEEE-754 to 2^64 (18446744073709551616.0).
        const ulong exactInteger = 18_446_744_073_709_549_568UL;
        const double largestBelow2To64 = 18446744073709549568.0;
        const double roundedTo2To64 = 18446744073709551616.0;

        FieldValueData uMax = FieldValueData.NewU64(ulong.MaxValue);
        FieldValueData uExact = FieldValueData.NewU64(exactInteger);
        FieldValueData uAbove = FieldValueData.NewU64(exactInteger + 1UL);
        FieldValueData dMaxBelow = FieldValueData.NewF64(largestBelow2To64);
        FieldValueData d2To64 = FieldValueData.NewF64(roundedTo2To64);

        await Assert.That(uExact.CompareTo(dMaxBelow)).IsEqualTo(0);
        await Assert.That(dMaxBelow.CompareTo(uExact)).IsEqualTo(0);
        await Assert.That(uAbove.CompareTo(dMaxBelow)).IsGreaterThan(0);
        await Assert.That(dMaxBelow.CompareTo(uAbove)).IsLessThan(0);
        await Assert.That(uMax.CompareTo(dMaxBelow)).IsGreaterThan(0);
        await Assert.That(dMaxBelow.CompareTo(uMax)).IsLessThan(0);
        await Assert.That(uMax.CompareTo(d2To64)).IsLessThan(0);
        await Assert.That(d2To64.CompareTo(uMax)).IsGreaterThan(0);
    }

    #endregion

    #region Helpers

    private sealed class DescProto(string name, string uiName, string? description) : IProtocol
    {
        public string Name => name;
        public string UiName => uiName;
        public string? Description => description;
        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context) =>
            data.Length;
    }

    private sealed class DeclaredGroupsProtocol : IProtocol
    {
        public FieldId SiblingEager { get; private set; }
        public FieldId ContainerA { get; private set; }
        public FieldId ContainerB { get; private set; }
        public FieldId FieldA { get; private set; }
        public FieldId FieldB { get; private set; }
        public int ContainerACalls { get; private set; }
        public int ContainerBCalls { get; private set; }

        public string Name => "declgrp";
        public string UiName => "Declared Groups";

        public void ResetCalls()
        {
            ContainerACalls = 0;
            ContainerBCalls = 0;
        }

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId)
        {
            SiblingEager = builder.RegisterField(protocolId, "declgrp.sibling", "Sibling", FieldType.U64);
            ContainerA = builder.RegisterField(protocolId, "declgrp.ca", "Container A", FieldType.None);
            ContainerB = builder.RegisterField(protocolId, "declgrp.cb", "Container B", FieldType.None);
            FieldA = builder.RegisterFieldInGroup(protocolId, "declgrp.a", "Field A", FieldType.U64, "declgrp.ga");
            FieldB = builder.RegisterFieldInGroup(protocolId, "declgrp.b", "Field B", FieldType.U64, "declgrp.gb");

            builder.DeclareLazyProducedGroups(ContainerA, builder.GetOrCreateIndexGroup("declgrp.ga"));
            builder.DeclareLazyProducedGroups(ContainerB, builder.GetOrCreateIndexGroup("declgrp.gb"));
        }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            _ = parentField.Append(SiblingEager, FieldValue.NewU64(999));
            _ = parentField.AppendLazy(ContainerA, FieldValue.None, (in LazyContext ctx) =>
            {
                ContainerACalls++;
                _ = ctx.Container.Append(FieldA, FieldValue.NewU64(101));
                return 0;
            });
            _ = parentField.AppendLazy(ContainerB, FieldValue.None, (in LazyContext ctx) =>
            {
                ContainerBCalls++;
                _ = ctx.Container.Append(FieldB, FieldValue.NewU64(202));
                return 0;
            });
            return data.Length;
        }
    }

    private sealed class NullSource : IFrameSource
    {
        public string UiName => "null";
        public string? Description => null;
        public int? EstimatedFrameCount => null;
        public bool IsRunning => false;
        public void Start(FrameSourceId sourceId, FrameInterfaceRegistry registry)
        {
        }
        public Frame? NextFrame(CancellationToken cancellationToken = default) => null;
        public void Stop() => _ = UiName;
        public void Dispose()
        {
        }
    }

    #endregion
}
