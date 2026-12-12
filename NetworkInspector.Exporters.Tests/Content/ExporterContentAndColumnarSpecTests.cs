// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Exporters.Tests.Content;

/// <summary>
/// Spec and code tests for <see cref="FieldSelection"/> sanitization, <see cref="RowFieldStage"/> deferred strings and
/// state guards, <see cref="PreviousFieldValueStore"/> bogus-flag fixes,
/// <see cref="ColumnarFeed"/> rollback, and <see cref="ColumnarPacketBatch"/> limits/estimates/ordering/depth.
/// </summary>
internal sealed class ExporterContentAndColumnarSpecTests
{
    [Test]
    [Property("Card", "TEST-EXPORTERS-CONTENT-SHAPES")]
    public async Task ContentSanitizationRowStageAndPreviousStoreHonorAllInvariants()
    {
        // 1. FieldSelection sanitizes hostile names (32 scalars + ellipsis, control/bidi -> U+FFFD)
        Stack stack = TestHarness.GetStack();
        string hostile = "eth.\u001b[31m\r\n\u2028\u2029\u202E" + new string('x', 60);
        bool ok = FieldSelection.TryCreate(
            stack,
            [new FieldRequest(hostile)],
            Occurrences.All,
            out _,
            out FieldSelectionError err);

        await Assert.That(ok).IsFalse();
        await Assert.That(err.Code).IsEqualTo(FieldSelectionErrorCode.UnknownField);
        await Assert.That(err.Message).DoesNotContain("\u001b");
        await Assert.That(err.Message).DoesNotContain("\r");
        await Assert.That(err.Message).DoesNotContain("\n");
        await Assert.That(err.Message).DoesNotContain("\u2028");
        await Assert.That(err.Message).DoesNotContain("\u2029");
        await Assert.That(err.Message).DoesNotContain("\u202E");
        await Assert.That(err.Message).Contains("\uFFFD");
        await Assert.That(err.Message).Contains("…");
        await Assert.That(err.FieldName.EnumerateRunes().Count()).IsEqualTo(ExportErrorText.MaxEchoScalars + 1);

        // 2. RowFieldStage rejects AddValue / ReplaceLastValue outside StageState.Open
        using RowFieldStage stage = new();
        FieldValueData sampleVal = FieldValueData.NewU64(42);
        await Assert.That(() => stage.AddValue(1, 0, in sampleVal, default, default))
            .Throws<InvalidOperationException>();
        await Assert.That(() => stage.ReplaceLastValue(1, in sampleVal, default, default))
            .Throws<InvalidOperationException>();

        // 3. RowFieldStage settles deferred FieldType.String (packet.info) during EndPacket and fails cleanly on fault
        Packet dummyPacket = PacketGenerators.CreateEthernetUdpPackets(1)[0];
        FieldId infoFieldId = stack.GetFieldId("packet.info")!.Value;
        FieldValueData deferredInfoVal = default;
        FieldTreeCursor cursor = new(dummyPacket.RootField());
        while (cursor.MoveNext())
        {
            if (!cursor.Leaving && cursor.Node.FieldId == infoFieldId)
            {
                deferredInfoVal = cursor.Node.Value.Data;
                break;
            }
        }
        await Assert.That(deferredInfoVal.Type).IsEqualTo(FieldType.String);
        stage.BeginPacket(dummyPacket.Id.Value, 1_000L);
        stage.AddValue(infoFieldId.Value, 0, in deferredInfoVal, default, default);
        stage.EndPacket(complete: true);
        await Assert.That(stage.Entries[0].Value.TryGetAsString(out string settledText, out _)).IsTrue();
        await Assert.That(settledText.Length).IsGreaterThan(0);

        LazyString deferredBoom = LazyString.FormatLazy(0, static _ => throw new InvalidOperationException("boom"));
        stage.BeginPacket(dummyPacket.Id.Value, 2_000L);
        stage.AddValue(1, 0, in sampleVal, default, deferredBoom);
        stage.EndPacket(complete: true);
        bool committed = stage.TryCommit(dummyPacket, out ExportErrorKind failKind, out string? failMsg);
        await Assert.That(committed).IsFalse();
        await Assert.That(failKind).IsEqualTo(ExportErrorKind.SerializationError);
        await Assert.That(failMsg).Contains("boom");

        // 4. PreviousFieldValueStore never emits bogus SameFlags for absent texts or FieldType.None containers
        PreviousFieldValueStore prevStore = new(64);
        FieldValueData noneData = default;
        _ = prevStore.CompareAndUpdate(5, false, in noneData, null, null);
        uint noneFlags = prevStore.CompareAndUpdate(5, false, in noneData, null, null);
        await Assert.That(noneFlags).IsEqualTo(0u);

        FieldValueData uData = FieldValueData.NewU64(7);
        _ = prevStore.CompareAndUpdate(6, true, in uData, null, null);
        uint absentTextFlags = prevStore.CompareAndUpdate(6, true, in uData, null, null);
        await Assert.That(absentTextFlags).IsEqualTo(SameFlags.FieldSameValue);
    }

    [Test]
    [Property("Card", "TEST-EXPORTERS-COLUMNAR-BATCH")]
    public async Task ColumnarBatchHonorsLimitsOffExplicitPrecedenceTopologyEstimatesSortedIdsAndRollback()
    {
        Packet pkt = PacketGenerators.CreateEthernetUdpPackets(1)[0];

        // 1. LimitValue.Off disables flushing (never falls back to default) and explicit overrides live
        LimitWriter livePackets = new(ExporterLimits.BatchPackets);
        await Assert.That(livePackets.TrySet(LimitValue.Off, out _)).IsTrue();
        LimitWriter liveBytes = new(ExporterLimits.BatchBytes);
        await Assert.That(liveBytes.TrySet(LimitValue.Off, out _)).IsTrue();
        ExporterLimits offLimits = new(packets: livePackets.Limit, bytes: liveBytes.Limit);

        using (ColumnarPacketBatch offBatch = new(
            ExportContents.Hierarchy(),
            BatchLimits.DefaultPacketsPerBatch,
            BatchLimits.DefaultBytesPerBatch,
            isTimestampSorted: false,
            limits: offLimits))
        {
            bool flush = offBatch.AddPacket(pkt);
            await Assert.That(flush).IsFalse();
            await Assert.That(offBatch.ShouldFlush).IsFalse();
            await Assert.That(offBatch.EstimatedSizeBytes).IsGreaterThan(0L);
            await Assert.That(offBatch.Topology.Count).IsGreaterThan(0);

            // Ascending FieldId ordering
            FieldCatalogEntry[] sortedCatalog = offBatch.GetSortedCatalogEntries();
            for (int i = 1; i < sortedCatalog.Length; i++)
            {
                await Assert.That(sortedCatalog[i].FieldIdValue)
                    .IsGreaterThan(sortedCatalog[i - 1].FieldIdValue);
            }

            FieldColumnBag[] sortedBags = offBatch.GetSortedFieldBags();
            for (int i = 1; i < sortedBags.Length; i++)
            {
                await Assert.That(sortedBags[i].FieldIdValue).IsGreaterThan(sortedBags[i - 1].FieldIdValue);
            }
        }

        // Explicit builder override (1 packet) beats live Off limit
        using (ColumnarPacketBatch explicitBatch = new(
            ExportContents.Hierarchy(),
            maxPacketsPerBlock: 1,
            maxBlockSize: BatchLimits.DefaultBytesPerBatch,
            isTimestampSorted: false,
            limits: offLimits,
            explicitMaxPackets: LimitValue.Of(1)))
        {
            bool flush = explicitBatch.AddPacket(pkt);
            await Assert.That(flush).IsTrue();
        }

        // 2. Iterative export.maxNestingDepth bounds deep hierarchy trees and rolls back in strict mode
        LimitWriter depthWriter = new(ExporterLimits.NestingDepth);
        await Assert.That(depthWriter.TrySet(LimitValue.Of(1), out _)).IsTrue();
        ExporterLimits depthLimits = new(depth: depthWriter.Limit);

        using (ColumnarPacketBatch tolerantBatch = new(
            ExportContents.Hierarchy(),
            BatchLimits.DefaultPacketsPerBatch,
            BatchLimits.DefaultBytesPerBatch,
            isTimestampSorted: false,
            limits: depthLimits))
        {
            _ = tolerantBatch.AddPacket(pkt, rollbackOnNestingTruncation: false);
            await Assert.That(tolerantBatch.PacketCount).IsEqualTo(1);
            await Assert.That(tolerantBatch.LastTruncatedFieldCount).IsGreaterThan(0);
            await Assert.That(tolerantBatch.LastTruncatedAtDepth).IsEqualTo(1);
        }

        using (ColumnarPacketBatch strictBatch = new(
            ExportContents.Hierarchy(),
            BatchLimits.DefaultPacketsPerBatch,
            BatchLimits.DefaultBytesPerBatch,
            isTimestampSorted: false,
            limits: depthLimits))
        {
            _ = strictBatch.AddPacket(pkt, rollbackOnNestingTruncation: true);
            await Assert.That(strictBatch.PacketCount).IsEqualTo(0);
            await Assert.That(strictBatch.Topology.Count).IsEqualTo(0);
            await Assert.That(strictBatch.LastTruncatedFieldCount).IsGreaterThan(0);
        }

        // 3. ColumnarFeed rolls back open staging on exception
        using (ColumnarPacketBatch batch = new(
            ExportContents.AllFields(),
            BatchLimits.DefaultPacketsPerBatch,
            BatchLimits.DefaultBytesPerBatch,
            isTimestampSorted: false))
        {
            batch.BeginPacket(pkt.Id.Value, pkt.Timestamp.AsNanos);
            FieldValueData badVal = FieldValueData.NewU64(1);
            batch.AddValue(999_999, 0, in badVal, default, default);
            // Force failure on Commit while open -> Discard must leave batch clean
            bool added = ColumnarFeed.TryAdd(batch, collector: null, pkt, out ExportErrorKind kind, out _);
            await Assert.That(added).IsFalse();
            await Assert.That(kind).IsEqualTo(ExportErrorKind.SerializationError);
            await Assert.That(batch.StagedPacketId).IsEqualTo(-1);
            await Assert.That(batch.PacketCount).IsEqualTo(0);
        }
    }
}
