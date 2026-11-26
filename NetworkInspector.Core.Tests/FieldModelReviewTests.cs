// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information.

namespace NetworkInspector.Core.Tests;

/// <summary>
/// Tests for the field model of <see cref="Packet"/>: the lazy populator registry under growth, populators that ask for all fields,
/// tombstones, failing deferred texts, values after the seal, handles across a recycle, deferred cache texts, ownership of a
/// parent after the seal, failed chunk appends, and the row limit of the value cache. One test double drives all of them.
/// </summary>
internal sealed class FieldModelReviewTests
{
    #region Test double and helpers

    /// <summary>A script that fills the container of <see cref="ScriptProtocol"/>.</summary>
    /// <param name="container">The container field appended by the protocol.</param>
    private delegate void FieldScript(in MutField container);

    /// <summary>Appends one container (a field without value) and runs the script on it.</summary>
    private sealed class ScriptProtocol : IProtocol
    {
        public FieldId Container { get; private set; }

        public FieldId Item { get; private set; }

        public FieldScript? Script { get; set; }

        public string Name => "fm.script";

        public string UiName => "Field Model Script";

        public void RegisterFields(StackBuilder builder, ProtocolId protocolId)
        {
            Container = builder.RegisterField(protocolId, "fm.script.container", "Container", FieldType.None);
            Item = builder.RegisterField(protocolId, "fm.script.item", "Item", FieldType.U64);
        }

        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            MutField container = parentField.Append(Container, FieldValue.None);
            Script?.Invoke(in container);
            return data.Length;
        }
    }

    /// <summary>A mutable text source whose deferred text reads it at the first read, to model a text that a dissector completes late.</summary>
    private sealed class LateText
    {
        /// <summary>The text a read returns; changed after the append.</summary>
        public string Text { get; set; } = "?";
    }

    private static (Stack Stack, ScriptProtocol Protocol, ProtocolId Id) _BuildStack(SettingsManager? manager = null)
    {
        SettingsManager used = manager ?? new SettingsManager();
        try
        {
            StackBuilder builder = new(used, new FrameInterfaceRegistry());
            ScriptProtocol protocol = new();
            ProtocolId id = builder.RegisterProtocol(protocol);
            protocol.RegisterFields(builder, id);
            return (builder.Build(), protocol, id);
        }
        finally
        {
            if (manager is null)
            {
                used.Dispose();
            }
        }
    }

    private static Frame _Frame(Stack stack, int id) => Frame.Create(
        id, Timestamp.FromSecs(id), new byte[] { 0x01 }, LinkType.Ethernet,
        FrameInterfaceId.Invalid, stack.FrameInterfaceRegistry).Value;

    private static Packet _Parse(Stack stack, ProtocolId id, ValueCache? cache = null)
    {
        ParseOptions options = new(FieldTreeMode.Build, cache, firstProtocol: id);
        if (!Packet.TryParse(0, stack, _Frame(stack, 0), in options, out Packet? packet, out ParseFailure failure))
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet!;
    }

    private static Packet _Recycle(Packet packet, Stack stack, ProtocolId id, int packetId)
    {
        ParseOptions options = new(FieldTreeMode.Build, null, firstProtocol: id);
        if (!Packet.TryParse(packet, packetId, stack, _Frame(stack, packetId), in options, out ParseFailure failure))
        {
            throw new InvalidOperationException(failure.ToString());
        }

        return packet;
    }

    private static T _Read<T>(object instance, string name)
        where T : struct
    {
        System.Reflection.FieldInfo field = instance.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!;
        return (T)field.GetValue(instance)!;
    }

    /// <summary>Sets a private field of a class, or of a struct that the class embeds, by boxing the struct and storing it back.</summary>
    private static void _SetEmbedded(object owner, string embeddedField, string name, object value)
    {
        System.Reflection.FieldInfo embedded = owner.GetType().GetField(embeddedField, BindingFlags.NonPublic | BindingFlags.Instance)!;
        object boxed = embedded.GetValue(owner)!;
        boxed.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(boxed, value);
        embedded.SetValue(owner, boxed);
    }

    private static void _SetPrivate(object owner, string name, object value) =>
        owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(owner, value);

    #endregion

    [Test]
    public async Task DefaultAndTemporarySkipCursorsNeverExposeAnUnrelatedBody()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            Field escaped = default;
            Field unretained = default;
            bool storableRead = false;
            bool valueRefused = false;
            bool writeRefused = false;
            ulong before = 0;
            ulong after = 0;
            ulong nested = 0;
            protocol.Script = (in MutField root) =>
            {
                MutField skipped = root.AppendLazy(protocol.Container, FieldValue.None, static (in MutField _) => 0);
                skipped.AppendLazy(protocol.Item, FieldValue.NewU64(11), (in MutField outer) =>
                {
                    _ = outer.Value.Data.TryGetAsU64(out before);
                    escaped = outer.AsField();
                    MutField child = outer.Append(protocol.Item, FieldValue.NewU64(22));
                    unretained = child.AsField();
                    storableRead = escaped.TryGetValue(out _) || unretained.TryGetCustomText(out _);
                    try
                    {
                        _ = child.Value;
                    }
                    catch (InvalidOperationException)
                    {
                        valueRefused = true;
                    }
                    try
                    {
                        child.SetValue(FieldValue.NewU64(99));
                    }
                    catch (InvalidOperationException)
                    {
                        writeRefused = true;
                    }
                    child.AppendLazy(protocol.Item, FieldValue.NewU64(33), (in MutField inner) =>
                    {
                        _ = inner.Value.Data.TryGetAsU64(out nested);
                        return 0;
                    });
                    _ = outer.Value.Data.TryGetAsU64(out after);
                    return 0;
                });
            };
            ParseOptions options = new(FieldTreeMode.Skip, firstProtocol: id);
            bool parsed = Packet.TryParse(0, stack, _Frame(stack, 0), in options, out Packet? packet, out _);
            await Assert.That(parsed && packet!.RootField().TryGetValue(out _)).IsTrue();
            await Assert.That((before, nested, after)).IsEqualTo((11UL, 33UL, 11UL));
            await Assert.That(valueRefused && writeRefused).IsTrue();
            await Assert.That(storableRead).IsFalse();
            foreach (Field field in new Field[] { default, escaped, unretained })
            {
                await Assert.That(field.TryGetValue(out _) || field.TryGetCustomText(out _)).IsFalse();
            }
        }
    }

    [Test]
    [Arguments(FieldTreeMode.Build)]
    [Arguments(FieldTreeMode.Skip)]
    public async Task DelayedAndStartedFieldViewsStopAfterExclusiveRecycle(FieldTreeMode nextMode)
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            protocol.Script = (in MutField c) => c.Append(protocol.Item, FieldValue.None);
            Packet packet = _Parse(stack, id);
            FieldChildEnumerable children = packet.RootField().Children(true);
            FieldDescendantEnumerable descendants = packet.RootField().Descendants(true);
            FieldChildEnumerator child = children.GetEnumerator();
            FieldDescendantEnumerator descendant = descendants.GetEnumerator();
            using IEnumerator<Field> boxedChild = ((IEnumerable<Field>)children).GetEnumerator();
            using IEnumerator<Field> boxedDescendant = ((IEnumerable<Field>)descendants).GetEnumerator();
            bool started = child.MoveNext() && descendant.MoveNext() && boxedChild.MoveNext() && boxedDescendant.MoveNext();
            ParseOptions options = new(nextMode, firstProtocol: id);
            bool recycled = Packet.TryParse(packet, 1, stack, _Frame(stack, 1), in options, out _);
            bool moved = child.MoveNext() || descendant.MoveNext() || boxedChild.MoveNext() || boxedDescendant.MoveNext();
            bool current = child.Current.IsValid || descendant.Current.IsValid || boxedChild.Current.IsValid || boxedDescendant.Current.IsValid;
            bool delayed = children.GetEnumerator().MoveNext() || descendants.GetEnumerator().MoveNext();
            boxedChild.Reset();
            boxedDescendant.Reset();
            bool reset = boxedChild.MoveNext() || boxedDescendant.MoveNext();
            bool invalid = new FieldChildEnumerable(packet, 60_000, true).GetEnumerator().MoveNext();
            await Assert.That(started && recycled).IsTrue();
            await Assert.That(moved || current || reset || delayed || invalid || children.Any() || descendants.Any()).IsFalse();
        }
    }

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task MaterializingDescendantViewsVisitNewIndependentSiblings(int path)
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            List<FieldId> seen = [];
            protocol.Script = (in MutField root) =>
            {
                root.AppendLazy(protocol.Container, FieldValue.None, (in MutField outer) =>
                {
                    outer.InsertAfterLazy(protocol.Container, FieldValue.None, (in MutField sibling) =>
                    {
                        sibling.Append(protocol.Item, FieldValue.None);
                        return 0;
                    });
                    return 0;
                });
                if (path == 0)
                {
                    foreach (MutField f in root.Descendants(true))
                    {
                        seen.Add(f.FieldId);
                    }
                }
                else if (path == 1)
                {
                    foreach (Field f in root.AsField().Descendants(true))
                    {
                        seen.Add(f.FieldId);
                    }
                }
                else
                {
                    seen.AddRange(root.AsField().Descendants(true).Select(f => f.FieldId));
                }
            };
            _Parse(stack, id);
            await Assert.That(seen.SequenceEqual([protocol.Container, protocol.Container, protocol.Item])).IsTrue();
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AFullTreeRecordsTheOriginalCallbackCauseOnce(bool throwing)
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet packet = new(0, stack, _Frame(stack, 0));
            MutField root = packet.RootFieldMut();
            Field outer = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField _) =>
            {
                if (throwing)
                {
                    throw new InvalidOperationException("original cause");
                }
                return ParseError.Custom("review", "original cause");
            }).AsField();
            while (packet.FieldCount(false) < FieldBody.SkipStorageIndex - 1)
            {
                root.Append(protocol.Item, FieldValue.None);
            }
            packet.Seal();
            Field diagnostic = outer.Children(true).Single();
            await Assert.That(diagnostic.FieldId).IsEqualTo(stack.PacketErrorFieldId);
            await Assert.That(diagnostic.Value.ToString(null, CultureInfo.InvariantCulture)).Contains("original cause");
            await Assert.That(packet.ErrorCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task EachRealOuterGetsOneSlotThroughTheLastEncodableSlot()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet packet = new(0, stack, _Frame(stack, 0));
            MutField root = packet.RootFieldMut();
            int calls = 0;
            LazyPopulator count = (in MutField _) => ++calls;
            Field last = default;
            for (int i = 1; i < FieldBody.LazyIndexMaterializingBit; i++)
            {
                last = root.AppendLazy(protocol.Container, FieldValue.None, count).AsField();
            }
            Field refused = root.AppendLazy(protocol.Container, FieldValue.None, count).AsField();
            packet.Seal();
            _ = last.ChildCount(true);
            Field error = refused.Children(true).Single();
            await Assert.That(error.Value.ToString(null, CultureInfo.InvariantCulture)).Contains("maximum slot count");
            await Assert.That(calls).IsEqualTo(1);
            await Assert.That(packet.ErrorCount).IsEqualTo(1);
            packet.MaterializeAll();
            await Assert.That(calls).IsEqualTo(FieldBody.LazyIndexMaterializingBit - 1);
        }
    }

    [Test]
    public async Task AnActiveNeighbourCannotWriteToTheClaimOrItsNewChild()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        using (ManualResetEventSlim ready = new())
        using (ManualResetEventSlim release = new())
        {
            Packet packet = new(0, stack, _Frame(stack, 0));
            MutField root = packet.RootFieldMut();
            Field neighbour = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
            {
                c.Append(protocol.Item, FieldValue.NewU64(1));
                ready.Set();
                if (!release.Wait(TimeSpan.FromSeconds(10)))
                {
                    throw new TimeoutException();
                }
                return 0;
            }).AsField();
            int refused = 0;
            Field other = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
            {
                if (!c.TryGetPrev(out MutField sibling) || !sibling.TryGetFirstChild(out MutField leaf, false))
                {
                    return 0;
                }
                try
                {
                    sibling.Append(protocol.Item, FieldValue.None);
                }
                catch (FieldAppendException)
                {
                    refused++;
                }
                try
                {
                    leaf.Append(protocol.Item, FieldValue.None);
                }
                catch (FieldAppendException)
                {
                    refused++;
                }
                try
                {
                    c.AppendToPacketInfo("changed");
                }
                catch (InvalidOperationException)
                {
                    refused++;
                }
                return 0;
            }).AsField();
            root.SetPacketInfo("original");
            packet.Seal();
            Task owner = Task.Run(() => neighbour.ChildCount(true));
            try
            {
                await Assert.That(ready.Wait(TimeSpan.FromSeconds(10))).IsTrue();
                _ = other.ChildCount(true);
            }
            finally
            {
                release.Set();
                await owner.WaitAsync(TimeSpan.FromSeconds(10));
            }
            await Assert.That(refused).IsEqualTo(3);
            await Assert.That(packet.Info).IsEqualTo("original");
            await Assert.That(neighbour.Descendants(true).Count()).IsEqualTo(1);
        }
    }

    [Test]
    public async Task SuccessfulFailureMarkerTextAndFailureStateRoundTripSeparately()
    {
        LazyString[] texts = [new(LazyString.FormatFailedText), LazyString.Lazy(() => LazyString.FormatFailedText)];
        int failed = 0;
        Parallel.For(0, 16, i =>
        {
            if (!texts[i % 2].TryGetString(out string result) || result != LazyString.FormatFailedText)
            {
                Interlocked.Increment(ref failed);
            }
        });
        LazyString fault = LazyString.Lazy(() => throw new InvalidOperationException("cause"));
        bool first = fault.TryGetString(out string shown, out LazyStringError cause);
        bool second = LazyString.FromRawValue(fault.RawValue).TryGetString(out _);
        await Assert.That(failed).IsEqualTo(0);
        await Assert.That(first || second).IsFalse();
        await Assert.That(shown).IsEqualTo(LazyString.FormatFailedText);
        await Assert.That(cause.Message).IsEqualTo("cause");
    }

    [Test]
    public async Task MixedFieldValuesHaveATransitiveSortOrder()
    {
        const ulong pivot = 1UL << 53;
        FieldValueData[] values =
        [
            FieldValueData.NewF64(double.NaN), FieldValueData.NewF64(double.NegativeInfinity),
            FieldValueData.NewF64(Math.BitDecrement((double)long.MinValue)), FieldValueData.NewI64(long.MinValue),
            FieldValueData.NewF64(long.MinValue), FieldValueData.NewI64(long.MinValue + 1),
            FieldValueData.NewF64(-0.5), FieldValueData.NewU64(0), FieldValueData.NewI64((long)pivot),
            FieldValueData.NewU64(pivot), FieldValueData.NewF64(pivot), FieldValueData.NewU64(pivot + 1),
            FieldValueData.NewI64(long.MaxValue), FieldValueData.NewF64((double)long.MaxValue), FieldValueData.NewU64(ulong.MaxValue),
            FieldValueData.NewF64((double)ulong.MaxValue), FieldValueData.NewF64(double.PositiveInfinity),
            FieldValueData.NewEui64(new Eui64(1)), FieldValueData.NewMacAddress(new MacAddress(2)), FieldValueData.NewIPv4(new IPv4Address(0))
        ];
        // The list is in expected sorted order. Equal neighbors must have the same order against every third value.
        foreach (FieldValueData a in values)
        {
            foreach (FieldValueData b in values)
            {
                int ab = Math.Sign(a.CompareTo(b));
                await Assert.That(ab).IsEqualTo(-Math.Sign(b.CompareTo(a)));
                foreach (FieldValueData c in values)
                {
                    if (ab <= 0 && b.CompareTo(c) <= 0)
                    {
                        await Assert.That(a.CompareTo(c)).IsLessThanOrEqualTo(0);
                    }
                }
            }
        }
        await Assert.That(values.SequenceEqual(values.Order())).IsTrue();
        await Assert.That(FieldValueData.NewU64(pivot + 1).CompareTo(FieldValueData.NewF64(pivot))).IsGreaterThan(0);
    }

    [Test]
    public async Task ExactLookupIncludesForeignOutputAndSkipsAKnownDisjointContainer()
    {
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        ScriptProtocol protocol = new();
        ProtocolId id = builder.RegisterProtocol(protocol);
        protocol.RegisterFields(builder, id);
        builder.DeclareProtocolLocalLazyContainer(protocol.Container);
        using Stack stack = builder.Build();
        Packet packet = new(0, stack, _Frame(stack, 0));
        int unrelated = 0;
        int foreign = 0;
        FieldId wanted = stack.PacketChoiceFieldId;
        MutField root = packet.RootFieldMut();
        root.AppendLazy(protocol.Container, FieldValue.None, (in MutField _) => ++unrelated);
        root.AppendLazy(protocol.Item, FieldValue.None, (in MutField container) =>
        {
            foreign++;
            container.Append(wanted, FieldValue.NewU64(42));
            return 0;
        });
        packet.Seal();
        bool eager = packet.TryGetFieldValue(wanted, out _, false);
        bool found = packet.TryGetFieldValue(wanted, out FieldValue lazy, true);
        int selected = unrelated;
        packet.MaterializeAll();
        bool expanded = packet.TryGetFieldValue(wanted, out FieldValue complete, true);
        await Assert.That(eager).IsFalse();
        await Assert.That(found && expanded && lazy.Equals(complete)).IsTrue();
        await Assert.That(selected).IsEqualTo(0);
        await Assert.That((unrelated, foreign)).IsEqualTo((1, 1));
    }

    [Test]
    public async Task MissingChunksAreSkippedByReentrantBulkLookupAndCachePull()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet packet = new(0, stack, _Frame(stack, 0));
            MutField root = packet.RootFieldMut();
            root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
            {
                c.Packet.MaterializeAll();
                return 0;
            });
            root.Append(protocol.Item, FieldValue.NewU64(9));
            // Fill every addressable slot, then model the ordered publication of a failed first extension chunk.
            while (packet.FieldCount(false) < FieldStorage.FirstChunkSize)
            {
                root.Append(protocol.Container, FieldValue.None);
            }
            _SetEmbedded(packet, "_Fields", "_ChunkFailure", 1);
            _SetPrivate(packet, "_AllocatedFieldCount", FieldStorage.FirstChunkSize + 1);
            _SetPrivate(packet, "_FieldCount", FieldStorage.FirstChunkSize + 1);
            packet.Seal();
            bool found = packet.TryGetFieldValue(stack.PacketChoiceFieldId, out _, true);
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(protocol.Item)]);
            cache.RecordPacket(packet);
            await Assert.That(found).IsFalse();
            await Assert.That(packet.HasUnpopulatedLazyFields).IsFalse();
            await Assert.That(packet.ErrorCount).IsEqualTo(0);
            await Assert.That(cache.GetSeries<ulong>(protocol.Item).Count).IsEqualTo(1);
        }
    }

    private sealed class ExpandOnError : IFieldObserver
    {
        public void BeginPacket(PacketId id, Timestamp timestamp) { }
        public void OnField(in FieldVisit visit) => visit.Field.Packet.MaterializeAll();
        public void EndPacket(PacketId id, bool complete) { }
    }

    private sealed class OnAnnouncement(Action<Field> action) : IFieldObserver
    {
        public void BeginPacket(PacketId id, Timestamp timestamp) { }
        public void OnField(in FieldVisit visit) => action(visit.Field);
        public void EndPacket(PacketId id, bool complete) { }
    }

    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task ReentrantObserverSeesTheNewLazyBoundaryAtEveryInsertionPosition(int position)
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            Field earlier = default;
            List<string> calls = [];
            protocol.Script = (in MutField root) =>
            {
                // The earlier callback runs from OnField while the parser is still inserting the new sibling.
                MutField sibling = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField current) =>
                {
                    bool found = position == 1
                        ? current.TryGetPrev(out MutField newSibling)
                        : current.TryGetNext(out newSibling);
                    if (!found)
                    {
                        throw new InvalidOperationException("The observed sibling is missing.");
                    }
                    MutField group = newSibling.Append(protocol.Container, FieldValue.None);
                    group.AppendLazy(protocol.Container, FieldValue.None, (in MutField nested) =>
                    {
                        calls.Add("nested");
                        nested.Append(protocol.Container, FieldValue.None);
                        return 0;
                    });
                    calls.Add("nested returned");
                    return 0;
                });
                earlier = sibling.AsField();
                LazyPopulator complete = (in MutField outer) =>
                {
                    calls.Add("outer");
                    outer.Append(protocol.Container, FieldValue.None);
                    return 0;
                };
                switch (position)
                {
                    case 0:
                        root.AppendLazy(protocol.Item, FieldValue.NewU64(1), complete);
                        break;
                    case 1:
                        root.PrependLazy(protocol.Item, FieldValue.NewU64(1), complete);
                        break;
                    default:
                        sibling.InsertAfterLazy(protocol.Item, FieldValue.NewU64(1), complete);
                        break;
                }
            };
            ushort childrenDuringVisit = 0;
            OnAnnouncement observer = new(announced =>
            {
                calls.Add("observer");
                _ = earlier.ChildCount(materialize: true);
                childrenDuringVisit = announced.ChildCount(materialize: true);
                calls.Add("observer returned");
            });
            ParseObserver[] observers = [new() { Observer = observer, Watch = FieldWatch.Only(stack, protocol.Item) }];
            ParseOptions options = new(FieldTreeMode.Build, null, observers: observers, firstProtocol: id);
            bool parsed = Packet.TryParse(0, stack, _Frame(stack, 0), in options, out Packet? packet, out _);
            await Assert.That(parsed).IsTrue();
            await Assert.That(packet!.ErrorCount).IsEqualTo(0);
            await Assert.That(string.Join(",", calls)).IsEqualTo("observer,nested,nested returned,outer,observer returned");
            await Assert.That(childrenDuringVisit).IsEqualTo((ushort)2);
            await Assert.That(_ReadAllocated(packet)).IsEqualTo(2);
            await Assert.That(packet.HasUnpopulatedLazyFields).IsFalse();
        }
    }

    [Test]
    public async Task CachedPacketInfoCanMaterializeChildrenWithoutExposingAnUnfinishedSlot()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId infoId = stack.GetFieldId("packet.info")!.Value;
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(infoId)]);
            FieldLookupCookie infoCookie = FieldLookupCookie.Start;
            int before = 0;
            int during = 0;
            bool sawInfoDuringFormatter = false;
            int innerChildren = 0;
            int childTotal = FieldStorage.FirstChunkSize + 3;
            protocol.Script = (in MutField parent) =>
            {
                Field deferred = parent.AppendLazy(protocol.Container, FieldValue.None, (in MutField fields) =>
                {
                    MutField first = fields.Prepend(protocol.Item, FieldValue.NewU64(1));
                    first.InsertAfter(protocol.Item, FieldValue.NewU64(2));
                    for (int i = 2; i < childTotal; i++)
                    {
                        fields.Append(protocol.Item, FieldValue.NewU64((ulong)i + 1));
                    }
                    return 0;
                }).AsField();
                parent.SetPacketInfo(LazyString.Lazy(() =>
                {
                    Packet packet = deferred.Packet;
                    before = packet.FieldCount(materialize: false);
                    innerChildren = deferred.ChildCount(materialize: true);
                    during = packet.FieldCount(materialize: false);
                    sawInfoDuringFormatter = packet.TryGetNextField(infoId, ref infoCookie, out _, materialize: false);
                    return "expanded";
                }));
            };

            Packet result = _Parse(stack, id, cache);
            await Assert.That(result.ErrorCount).IsEqualTo(0);
            await Assert.That(innerChildren).IsEqualTo(childTotal);
            await Assert.That(during).IsEqualTo(before + childTotal);
            await Assert.That(sawInfoDuringFormatter).IsFalse();
            await Assert.That(result.FieldCount(materialize: false)).IsEqualTo(during + 1);
            await Assert.That(result.TryGetNextField(infoId, ref infoCookie, out _, materialize: false)).IsTrue();
            await Assert.That(result.IterFieldsFlat(false).Count(f => f.FieldId == protocol.Item)).IsEqualTo(childTotal);
            await Assert.That(result.IterFieldsDfs(false).Count(f => f.FieldId == protocol.Item)).IsEqualTo(childTotal);
            await Assert.That(cache.GetSeries<string>(infoId)[0].Value).IsEqualTo("expanded");
        }
    }

    [Test]
    public async Task ReentrantTextDrainKeepsNewRowsInEmissionOrder()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(protocol.Item, RecordValue: false, RecordCustomText: true)]);
            protocol.Script = (in MutField root) =>
            {
                root.AppendWithCustomText(protocol.Item, FieldValue.None, LazyString.Lazy(() => throw new InvalidOperationException("expected")));
                root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
                {
                    c.AppendWithCustomText(protocol.Item, FieldValue.None, LazyString.Lazy(() => "during the error observer"));
                    return 0;
                });
                // Isolate the drain while a container is still pending. The normal end-of-parse demand pass now preselects
                // unknown producers, so that independent improvement cannot mask a regression in reentrant list draining.
                typeof(Packet).GetMethod("_RecordDeferredCacheTexts", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(root.Packet, [cache]);
            };
            ParseObserver[] observers = [new() { Observer = new ExpandOnError(), Watch = FieldWatch.Only(stack, stack.PacketErrorFieldId) }];
            ParseOptions options = new(FieldTreeMode.Build, cache, observers: observers, firstProtocol: id);
            bool parsed = Packet.TryParse(0, stack, _Frame(stack, 0), in options, out Packet? packet, out _);
            await Assert.That(parsed).IsTrue();
            await Assert.That(packet!.ErrorCount).IsEqualTo(1);
            ValueCacheSeries<string> texts = cache.GetCustomTextSeries(protocol.Item);
            await Assert.That(texts.Count).IsEqualTo(1);
            await Assert.That(texts[0].Value).IsEqualTo("during the error observer");
        }
    }

    #region Lazy populator table growth (E1, E17)

    [Test]
    [Category("Slow")]
    public async Task ConcurrentReadersFillEveryDescendantWithoutGrowingTheRegistry()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId container = protocol.Container;

            // Only the 64 outer containers occupy registry slots, including after eight readers finish.
            protocol.Script = (in MutField root) =>
            {
                for (int outer = 0; outer < 64; outer++)
                {
                    _ = root.AppendLazy(container, FieldValue.None, (in MutField c) =>
                    {
                        for (int nested = 0; nested < 4; nested++)
                        {
                            _ = c.AppendLazy(container, FieldValue.None, static (in MutField _) => 0);
                        }

                        return 0;
                    });
                }
            };

            for (int round = 0; round < 300; round++)
            {
                Packet packet = _Parse(stack, id);
                int before = packet.FieldCount(materialize: false);
                Task[] readers = Enumerable.Range(0, 8).Select(_ => Task.Run(packet.MaterializeAll)).ToArray();

                await Task.WhenAll(readers).WaitAsync(TimeSpan.FromSeconds(10));

                await Assert.That(packet.HasUnpopulatedLazyFields).IsFalse();
                await Assert.That(_ReadAllocated(packet)).IsEqualTo(64);
                await Assert.That(packet.FieldCount(materialize: false)).IsEqualTo(before + 64 * 4);
            }
        }
    }

    [Test]
    public async Task ARefusedReRegistrationReservesNoSlotAndKeepsNoPopulator()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId container = protocol.Container;
            Packet? seen = null;
            protocol.Script = (in MutField root) =>
            {
                _ = root.AppendLazy(container, FieldValue.None, (in MutField c) =>
                {
                    // Re-registering the container that is being populated is refused with an error under it.
                    c.Packet.RegisterLazyPopulator(c.FieldId, c.StorageIndex, FieldValue.None, default, static (in MutField _) => 0);
                    seen = c.Packet;
                    return 0;
                });
            };
            Packet packet = _Parse(stack, id);

            packet.MaterializeAll();

            // One slot was reserved: the registration of the container itself. The refused one reserved none.
            await Assert.That(seen).IsNotNull();
            await Assert.That(_ReadAllocated(packet)).IsEqualTo(1);
            await Assert.That(packet.ErrorCount).IsEqualTo(1);
        }
    }

    [Test]
    [Arguments(FieldTreeMode.Build)]
    [Arguments(FieldTreeMode.Skip)]
    public async Task DescendantsRunInlineAndAnOuterSiblingStaysIndependent(FieldTreeMode mode)
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            List<string> events = [];
            FieldId group = protocol.Container;
            FieldId item = protocol.Item;
            LazyPopulator fill = (in MutField c) =>
            {
                _ = c.Value.Data.TryGetAsU64(out ulong value);
                events.Add(Invariant($"{c.CustomText.AsString}:{value}"));
                _ = c.Append(item, FieldValue.NewU64(value));
                return 0;
            };

            protocol.Script = (in MutField root) =>
            {
                MutField outer = root.AppendLazy(group, FieldValue.None, (in MutField c) =>
                {
                    events.Add("outer");
                    MutField child = c.Prepend(group, FieldValue.None);
                    _ = child.InsertAfterLazyWithCustomText(group, FieldValue.NewU64(7), new LazyString("sibling"), fill);
                    events.Add("outer done");
                    return 0;
                });
                MutField ordinary = outer.Append(group, FieldValue.None);
                _ = ordinary.PrependLazyWithCustomText(group, FieldValue.NewU64(3), new LazyString("nested"), fill);
                _ = outer.InsertAfterLazy(group, FieldValue.None, (in MutField _) =>
                {
                    events.Add("independent");
                    return 0;
                });
                events.Add("parse done");
            };

            // Skip with no subscriber drops outer callbacks. A nested request through a retained cursor
            // still fills its own logical subtree inline and sees the value/text of its own scratch body.
            ParseOptions options = new(mode, firstProtocol: id);
            bool parsed = Packet.TryParse(0, stack, _Frame(stack, 0), in options, out Packet? packet, out _);
            string before = string.Join(",", events);
            packet!.MaterializeAll();

            await Assert.That(parsed).IsTrue();
            await Assert.That(before).IsEqualTo("nested:3,parse done");
            if (mode == FieldTreeMode.Build)
            {
                await Assert.That(string.Join(",", events)).IsEqualTo("nested:3,parse done,outer,sibling:7,outer done,independent");
                await Assert.That(_ReadAllocated(packet)).IsEqualTo(2);
            }
            else
            {
                await Assert.That(string.Join(",", events)).IsEqualTo(before);
                await Assert.That(_ReadAllocated(packet)).IsEqualTo(0);
            }
            await Assert.That(packet.ErrorCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task NavigatingBackToAnExpandedOuterFieldPreservesItsLazyBoundary()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            int calls = 0;
            protocol.Script = (in MutField parent) =>
            {
                MutField outer = parent.AppendLazy(protocol.Container, FieldValue.None, static (in MutField _) => 0);
                outer.MaterializeIfLazy();
                if (parent.TryGetFirstChild(out MutField again, materialize: false))
                {
                    MutField group = again.Append(protocol.Container, FieldValue.None);
                    _ = group.AppendLazy(protocol.Item, FieldValue.NewU64(9), (in MutField _) => ++calls);
                }
            };
            Packet packet = _Parse(stack, id);

            await Assert.That(calls).IsEqualTo(1);
            await Assert.That(packet.HasUnpopulatedLazyFields).IsFalse();
            await Assert.That(_ReadAllocated(packet)).IsEqualTo(1);
        }
    }

    [Test]
    public async Task ConfiguredCachePullWaitsForAClaimedContainer()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        using (ManualResetEventSlim claimed = new())
        using (ManualResetEventSlim resume = new())
        using (ManualResetEventSlim recording = new())
        {
            protocol.Script = (in MutField root) => root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
            {
                claimed.Set();
                if (!resume.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException();
                }
                _ = c.Append(protocol.Item, FieldValue.NewU64(42));
                return 0;
            });
            Packet packet = _Parse(stack, id);
            ValueCache cache = new(stack, [], options: new ValueCacheBuildOptions { RecordAllFields = true });
            Task materializer = Task.Run(packet.MaterializeAll);
            try
            {
                await Assert.That(claimed.Wait(TimeSpan.FromSeconds(5))).IsTrue();
                Task pull = Task.Run(() =>
                {
                    recording.Set();
                    cache.RecordPacket(packet);
                });
                await Assert.That(recording.Wait(TimeSpan.FromSeconds(5))).IsTrue();
                bool joined = SpinWait.SpinUntil(() => packet.ActiveLazyMaterializations >= 3, TimeSpan.FromSeconds(4));
                resume.Set();
                await Task.WhenAll(materializer, pull).WaitAsync(TimeSpan.FromSeconds(5));
                await Assert.That(joined).IsTrue();
                await Assert.That(cache.GetSeries<ulong>(protocol.Item).Count).IsEqualTo(1);
                await Assert.That(cache.IsMaterializationIncomplete).IsFalse();
            }
            finally
            {
                resume.Set();
                await materializer.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
    }

    [Test]
    public async Task MaterializingAChildFoundByFlatLookupWaitsForItsOuterCallback()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        using (ManualResetEventSlim linked = new())
        using (ManualResetEventSlim resume = new())
        using (ManualResetEventSlim reading = new())
        {
            protocol.Script = (in MutField root) => root.AppendLazy(protocol.Container, FieldValue.None, (in MutField outer) =>
            {
                MutField inner = outer.Append(protocol.Item, FieldValue.NewU64(1));
                linked.Set();
                if (!resume.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException();
                }
                _ = inner.Append(protocol.Item, FieldValue.NewU64(2));
                return 0;
            });
            Packet packet = _Parse(stack, id);
            Task writer = Task.Run(packet.MaterializeAll);
            try
            {
                await Assert.That(linked.Wait(TimeSpan.FromSeconds(5))).IsTrue();
                FieldLookupCookie cookie = FieldLookupCookie.Start;
                bool found = packet.TryGetNextField(protocol.Item, ref cookie, out Field inner, materialize: false);
                await Assert.That(found).IsTrue();
                await Assert.That(inner.ChildCount(materialize: false)).IsEqualTo((ushort)0);
                Task<ushort> reader = Task.Run(() =>
                {
                    reading.Set();
                    return inner.ChildCount(materialize: true);
                });
                await Assert.That(reading.Wait(TimeSpan.FromSeconds(5))).IsTrue();
                bool joined = SpinWait.SpinUntil(() => packet.ActiveLazyMaterializations >= 3, TimeSpan.FromSeconds(4));
                resume.Set();
                ushort count = await reader.WaitAsync(TimeSpan.FromSeconds(5));
                await Assert.That(joined).IsTrue();
                await Assert.That(count).IsEqualTo((ushort)1);
            }
            finally
            {
                resume.Set();
                await writer.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ParseTimeMaterializationIncludesNewIndependentSiblings(bool targeted)
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            bool found = false;
            protocol.Script = (in MutField root) =>
            {
                _ = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField outer) =>
                {
                    _ = outer.InsertAfterLazy(protocol.Container, FieldValue.None, (in MutField sibling) =>
                    {
                        _ = sibling.Append(protocol.Item, FieldValue.NewU64(5));
                        return 0;
                    });
                    return 0;
                });
                if (!targeted)
                {
                    root.Packet.MaterializeAll();
                }
                found = root.Packet.TryGetFieldValue(protocol.Item, out _, materialize: targeted);
            };
            Packet packet = _Parse(stack, id);
            await Assert.That(found).IsTrue();
            await Assert.That(packet.HasUnpopulatedLazyFields).IsFalse();
            await Assert.That(packet.ErrorCount).IsEqualTo(0);
        }
    }

    private static int _ReadAllocated(Packet packet)
    {
        object registry = packet.GetType().GetField("_Lazy", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(packet)!;
        return _Read<int>(registry, "_AllocatedCount");
    }

    #endregion

    #region A populator that asks for all fields (E2)

    [Test]
    public async Task APopulatorThatAsksForAllFieldsBeforeSealReturnsTheFieldsLinkedSoFar()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet packet = new(0, stack, _Frame(stack, 0), FieldTreeMode.Build);
            int seen = -1;
            FieldId item = protocol.Item;
            MutField box = packet.RootFieldMut().AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
            {
                _ = c.Append(item, FieldValue.NewU64(1));

                // Before the seal the container of this populator is pending and in progress; waiting for it would never end.
                seen = c.Packet.FieldCount(materialize: true);
                return 0;
            });

            ushort boxIndex = box.StorageIndex;
            Task<bool> run = Task.Run(() => packet.MaterializeLazyField(boxIndex));

            bool populated = await run.WaitAsync(TimeSpan.FromSeconds(5));

            await Assert.That(populated).IsTrue();
            await Assert.That(seen).IsEqualTo(packet.FieldCount(materialize: false));
        }
    }

    [Test]
    public async Task MaterializeAllBeforeSealOutsideAPopulatorStillExpandsNestedFields()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet packet = new(0, stack, _Frame(stack, 0), FieldTreeMode.Build);
            FieldId container = protocol.Container;
            FieldId item = protocol.Item;
            _ = packet.RootFieldMut().AppendLazy(container, FieldValue.None, (in MutField outer) =>
            {
                _ = outer.AppendLazy(container, FieldValue.None, (in MutField inner) =>
                {
                    _ = inner.Append(item, FieldValue.NewU64(1));
                    return 0;
                });
                return 0;
            });

            packet.MaterializeAll();

            await Assert.That(packet.HasUnpopulatedLazyFields).IsFalse();
            await Assert.That(packet.FieldCount(materialize: false)).IsEqualTo(4);
        }
    }

    #endregion

    #region Tombstones (E3)

    [Test]
    public async Task ErrorLookupAfterAFailedInsertReturnsTheRecordedMessageAndFlatReadersSkipTheTombstone()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId item = protocol.Item;
            ValueCache cache = new(stack, [], options: new ValueCacheBuildOptions { RecordAllFields = true });

            // The cache is evicted after two children, so the third append throws between reservation and publication.
            protocol.Script = (in MutField c) =>
            {
                _ = c.Append(item, FieldValue.NewU64(1));
                _ = c.Append(item, FieldValue.NewU64(2));
                cache.Abandon();
                _ = c.Append(item, FieldValue.NewU64(3));
            };
            Packet packet = _Parse(stack, id, cache);

            bool found = packet.TryGetFieldValue(stack.PacketErrorFieldId, out FieldValue value, materialize: false);
            bool isText = value.Data.TryGetAsString(out string message);
            int tombstones = 0;
            for (int i = 0; i < packet.FieldCount(materialize: false); i++)
            {
                if (packet.IsTombstone(i))
                {
                    tombstones++;
                }
            }

            int orphans = 0;
            int flat = 0;
            foreach (Field field in packet.IterFieldsFlat(materialize: false))
            {
                flat++;

                // Every flat field but the root hangs in the tree; a tombstone would show up here as a field without a parent.
                if (!field.IsRoot && !field.TryGetParent(out _))
                {
                    orphans++;
                }
            }

            await Assert.That(found).IsTrue();
            await Assert.That(isText).IsTrue();
            await Assert.That(message.Length).IsGreaterThan(0);
            await Assert.That(tombstones).IsGreaterThanOrEqualTo(1);
            await Assert.That(orphans).IsEqualTo(0);
            await Assert.That(flat).IsEqualTo(packet.FieldCount(materialize: false) - tombstones);
            await Assert.That(packet.IsTombstone(0)).IsFalse();
        }
    }

    #endregion

    #region Display paths contain a formatter fault (E4)

    [Test]
    public async Task DisplayLineOfAThrowingDeferredTextIsTheMarkerAndStaysStable()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId item = protocol.Item;
            protocol.Script = (in MutField c) =>
                _ = c.AppendWithCustomText(
                    item, FieldValue.NewU64(1), LazyString.Lazy(static () => throw new FormatException("bad")));
            Packet packet = _Parse(stack, id);
            FieldLookupCookie cookie = default;
            _ = packet.TryGetNextField(item, ref cookie, out Field field, materialize: false);

            string first = field.ToString(null, CultureInfo.InvariantCulture);
            string second = field.ToString(null, CultureInfo.InvariantCulture);
            char[] buffer = new char[LazyString.FormatFailedText.Length];
            bool formatted = field.TryFormat(buffer, out int written, default, null);

            await Assert.That(first).IsEqualTo(LazyString.FormatFailedText);
            await Assert.That(second).IsEqualTo(first);
            await Assert.That(formatted).IsTrue();
            await Assert.That(new string(buffer, 0, written)).IsEqualTo(LazyString.FormatFailedText);
        }
    }

    [Test]
    public async Task ValueAndInfoReadsOfAThrowingDeferredTextDoNotThrow()
    {
        (Stack stack, ScriptProtocol _, ProtocolId _) = _BuildStack();
        using (stack)
        {
            FieldValue value = FieldValue.NewU64(1, LazyString.Lazy(static () => throw new FormatException("bad")));
            Packet packet = new(0, stack, _Frame(stack, 0), FieldTreeMode.Build);
            packet.InfoLazy = LazyString.Lazy(static () => throw new FormatException("bad"));

            string valueText = value.ToString(null, CultureInfo.InvariantCulture);
            string info = packet.Info;

            await Assert.That(valueText).IsEqualTo(LazyString.FormatFailedText);
            await Assert.That(info).IsEqualTo(LazyString.FormatFailedText);
        }
    }

    #endregion

    #region Try members report the fault that the display paths contain (E4)

    [Test]
    public async Task TryGetStringStillReportsAFaultThatAnEarlierContainedReadHid()
    {
        LazyString text = LazyString.Lazy(static () => throw new FormatException("bad"));

        string contained = text.AsString; // A UI list reads first and gets the marker.
        bool ok = text.TryGetString(out string result, out LazyStringError error);

        await Assert.That(contained).IsEqualTo(LazyString.FormatFailedText);
        await Assert.That(ok).IsFalse();
        await Assert.That(result).IsEqualTo(LazyString.FormatFailedText);
        await Assert.That(error.Code).IsEqualTo(LazyStringErrorCode.FactoryFaulted);
        await Assert.That(error.Message).IsNotEmpty();
    }

    [Test]
    public async Task TryGetAsStringOfAFieldValueReportsTheFaultOfADeferredStringAndNothingForOtherTypes()
    {
        FieldValueData failing = FieldValueData.NewLazyString(LazyString.Lazy(static () => throw new FormatException("bad")));
        FieldValueData fine = FieldValueData.NewLazyString(LazyString.Lazy(static () => "ok"));
        FieldValueData number = FieldValueData.NewU64(7);

        bool failingOk = failing.TryGetAsString(out string failingText, out LazyStringError failingError);
        bool fineOk = fine.TryGetAsString(out string fineText, out LazyStringError fineError);
        bool numberOk = number.TryGetAsString(out string numberText, out LazyStringError numberError);

        await Assert.That(failingOk).IsFalse();
        await Assert.That(failingText).IsEqualTo(LazyString.FormatFailedText);
        await Assert.That(failingError.Message).Contains("bad");
        await Assert.That(fineOk).IsTrue();
        await Assert.That(fineText).IsEqualTo("ok");
        await Assert.That(fineError.Code).IsEqualTo(LazyStringErrorCode.None);
        await Assert.That(numberOk).IsFalse();
        await Assert.That(numberText).IsEqualTo(string.Empty);
        await Assert.That(numberError.Code).IsEqualTo(LazyStringErrorCode.None);
    }

    [Test]
    public async Task TryGetInfoReportsAFaultOfTheInfoTextAndReadsAWorkingOne()
    {
        (Stack stack, ScriptProtocol _, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet failing = new(0, stack, _Frame(stack, 0), FieldTreeMode.Build);
            failing.InfoLazy = LazyString.Lazy(static () => throw new FormatException("bad info"));
            Packet working = new(1, stack, _Frame(stack, 1), FieldTreeMode.Build);
            working.InfoLazy = "summary";
            Packet none = new(2, stack, _Frame(stack, 2), FieldTreeMode.Build);

            bool failingOk = failing.TryGetInfo(out string failingInfo, out LazyStringError failingError);
            bool workingOk = working.TryGetInfo(out string workingInfo, out LazyStringError workingError);
            bool noneOk = none.TryGetInfo(out string noneInfo, out LazyStringError noneError);

            await Assert.That(failingOk).IsFalse();
            await Assert.That(failingInfo).IsEqualTo(LazyString.FormatFailedText);
            await Assert.That(failingError.Message).Contains("bad info");
            await Assert.That(workingOk).IsTrue();
            await Assert.That(workingInfo).IsEqualTo("summary");
            await Assert.That(workingError.Code).IsEqualTo(LazyStringErrorCode.None);
            await Assert.That(noneOk).IsTrue();
            await Assert.That(noneInfo).IsEqualTo(string.Empty);
            await Assert.That(noneError.Code).IsEqualTo(LazyStringErrorCode.None);
        }
    }

    #endregion

    #region SetValue after the seal (E5)

    [Test]
    public async Task SetValueInAPostSealPopulatorThrowsAndTheValueStays()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            Exception? caught = null;
            FieldId item = protocol.Item;
            protocol.Script = (in MutField root) =>
                _ = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
                {
                    MutField child = c.Append(item, FieldValue.NewU64(1));
                    try
                    {
                        child.SetValue(FieldValue.NewU64(2));
                    }
                    catch (InvalidOperationException ex)
                    {
                        caught = ex;
                    }

                    return 0;
                });
            Packet packet = _Parse(stack, id);

            packet.MaterializeAll();

            _ = packet.TryGetFieldValue(item, out FieldValue value, materialize: false);
            bool isU64 = value.Data.TryGetAsU64(out ulong number);
            await Assert.That(caught).IsNotNull();
            await Assert.That(caught!.Message).Contains("sealed");
            await Assert.That(isU64).IsTrue();
            await Assert.That(number).IsEqualTo(1UL);
        }
    }

    [Test]
    public async Task SetValueBeforeTheSealChangesTheValue()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId _) = _BuildStack();
        using (stack)
        {
            Packet packet = new(0, stack, _Frame(stack, 0), FieldTreeMode.Build);
            MutField child = packet.RootFieldMut().Append(protocol.Item, FieldValue.NewU64(1));

            child.SetValue(FieldValue.NewU64(7));

            _ = packet.TryGetFieldValue(protocol.Item, out FieldValue value, materialize: false);
            bool isU64 = value.Data.TryGetAsU64(out ulong number);
            await Assert.That(isU64).IsTrue();
            await Assert.That(number).IsEqualTo(7UL);
        }
    }

    #endregion

    #region Handles across a recycle (E6)

    [Test]
    public async Task AFieldOfAnEarlierParseIsRefusedAfterTheRecycle()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            protocol.Script = (in MutField c) => _ = c.Append(protocol.Item, FieldValue.NewU64(5));
            Packet packet = _Parse(stack, id);
            Field kept = packet.RootField();
            kept.TryGetFirstChild(out Field keptChild, materialize: false);
            Field fresh;

            _ = _Recycle(packet, stack, id, 1);
            fresh = packet.RootField();

            bool hasParent = keptChild.TryGetParent(out _);
            bool hasValue = kept.TryGetValue(out _);
            bool hasText = kept.TryGetCustomText(out _);
            bool hasFirst = kept.TryGetFirstChild(out _, materialize: false);
            bool hasNext = kept.TryGetNext(out _);
            int children = 0;
            foreach (Field _ in kept.Children(materialize: false))
            {
                children++;
            }

            int descendants = 0;
            foreach (Field _ in kept.Descendants(materialize: false))
            {
                descendants++;
            }

            char[] buffer = new char[8];
            bool formatted = kept.TryFormat(buffer, out int written, default, null);
            Exception? valueThrown = null;
            try
            {
                _ = kept.Value.Type;
            }
            catch (InvalidOperationException ex)
            {
                valueThrown = ex;
            }

            await Assert.That(kept.IsValid).IsFalse();
            await Assert.That(fresh.IsValid).IsTrue();
            await Assert.That(kept == fresh).IsFalse();
            await Assert.That(kept.GetHashCode() == fresh.GetHashCode()).IsFalse();
            await Assert.That(valueThrown).IsNotNull();
            await Assert.That(hasParent).IsFalse();
            await Assert.That(hasValue).IsFalse();
            await Assert.That(hasText).IsFalse();
            await Assert.That(hasFirst).IsFalse();
            await Assert.That(hasNext).IsFalse();
            await Assert.That(kept.HasChildren(materialize: false)).IsFalse();
            await Assert.That(kept.ChildCount(materialize: false)).IsEqualTo((ushort)0);
            await Assert.That(children).IsEqualTo(0);
            await Assert.That(descendants).IsEqualTo(0);
            await Assert.That(kept.ToString(null, CultureInfo.InvariantCulture)).IsEqualTo(string.Empty);
            await Assert.That(formatted).IsTrue();
            await Assert.That(written).IsEqualTo(0);
            await Assert.That(fresh.HasChildren(materialize: false)).IsTrue();
        }
    }

    [Test]
    public async Task AFieldOfTheCurrentParseStaysValidAcrossReads()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            protocol.Script = (in MutField c) => _ = c.Append(protocol.Item, FieldValue.NewU64(5));
            Packet packet = _Parse(stack, id);

            Field root = packet.RootField();

            await Assert.That(root.IsValid).IsTrue();
            await Assert.That(root.Value.Type).IsEqualTo(FieldType.None);
            await Assert.That(root.HasChildren(materialize: false)).IsTrue();
            await Assert.That(default(Field).IsValid).IsFalse();
        }
    }

    [Test]
    public async Task EveryRecycleStartsANewGenerationThatWrapsAfter32768()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            protocol.Script = (in MutField c) => _ = c.Append(protocol.Item, FieldValue.NewU64(5));
            Packet packet = _Parse(stack, id);
            Field kept = packet.RootField();

            // The wrap-around is the documented residual risk: a handle kept across exactly 32 768 recycles matches again.
            for (int i = 1; i <= 32_768; i++)
            {
                _ = _Recycle(packet, stack, id, i);
                if (i == 1)
                {
                    await Assert.That(kept.IsValid).IsFalse();
                }
            }

            await Assert.That(kept.IsValid).IsTrue();
        }
    }

    #endregion

    #region Deferred cache representation (E7)

    [Test]
    public async Task ADeferredRepresentationCompletedLaterInTheParseIsRecordedComplete()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(protocol.Item, RecordValue: false, RecordCustomRepresentation: true)]);
            LateText late = new();
            protocol.Script = (in MutField c) =>
            {
                _ = c.Append(protocol.Item, FieldValue.NewU64(1, LazyString.FormatLazy(late, static s => s.Text)));

                // The dissector learns the final text after the append, like a SOME/IP array that counts its elements last.
                late.Text = "3 items";
            };

            _ = _Parse(stack, id, cache);

            ValueCacheSeries<string> series = cache.GetCustomRepresentationSeries(protocol.Item);
            await Assert.That(series.Count).IsEqualTo(1);
            await Assert.That(series[0].Value).IsEqualTo("3 items");
        }
    }

    [Test]
    public async Task AThrowingDeferredRepresentationIsAPacketErrorAndTheFieldStays()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(protocol.Item, RecordValue: false, RecordCustomRepresentation: true)]);
            protocol.Script = (in MutField c) =>
                _ = c.Append(protocol.Item, FieldValue.NewU64(1, LazyString.FormatLazy(0, static _ => throw new InvalidOperationException("boom"))));

            Packet packet = _Parse(stack, id, cache);

            bool hasItem = packet.TryGetFieldValue(protocol.Item, out _, materialize: false);
            bool hasError = packet.TryGetFieldValue(stack.PacketErrorFieldId, out FieldValue error, materialize: false);
            await Assert.That(hasItem).IsTrue();
            await Assert.That(hasError).IsTrue();
            await Assert.That(error.ToString(null, CultureInfo.InvariantCulture)).Contains("boom");
            await Assert.That(cache.GetCustomRepresentationSeries(protocol.Item).Count).IsEqualTo(0);
            await Assert.That(packet.FieldCount(materialize: false)).IsEqualTo(
                packet.IterFieldsFlat(materialize: false).Count());
        }
    }

    [Test]
    public async Task APlainRepresentationIsStillRecordedAtAppend()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(protocol.Item, RecordValue: false, RecordCustomRepresentation: true)]);
            protocol.Script = (in MutField c) => _ = c.Append(protocol.Item, FieldValue.NewU64(1, "one"));

            _ = _Parse(stack, id, cache);

            ValueCacheSeries<string> series = cache.GetCustomRepresentationSeries(protocol.Item);
            await Assert.That(series.Count).IsEqualTo(1);
            await Assert.That(series[0].Value).IsEqualTo("one");
        }
    }

    #endregion

    #region Ownership of a parent after the seal (E10)

    [Test]
    public async Task PostSealAppendUnderASealedParentThrowsAndAppendsUnderOwnFieldsWork()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            Exception? refused = null;
            Exception? own = null;
            FieldId item = protocol.Item;
            protocol.Script = (in MutField root) =>
                _ = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
                {
                    try
                    {
                        // The parent of the container belongs to the sealed tree and nobody is populating it.
                        if (c.TryGetParent(out MutField parent))
                        {
                            _ = parent.Append(item, FieldValue.NewU64(9));
                        }
                    }
                    catch (FieldAppendException ex)
                    {
                        refused = ex;
                    }

                    try
                    {
                        MutField child = c.Append(protocol.Container, FieldValue.None);
                        _ = child.Append(item, FieldValue.NewU64(1));
                    }
                    catch (FieldAppendException ex)
                    {
                        own = ex;
                    }

                    return 0;
                });
            Packet packet = _Parse(stack, id);
            int before = packet.FieldCount(materialize: false);

            packet.MaterializeAll();

            await Assert.That(refused).IsNotNull();
            await Assert.That(refused!.Message).Contains("own container");
            await Assert.That(own).IsNull();
            await Assert.That(packet.FieldCount(materialize: false)).IsEqualTo(before + 2);
        }
    }

    [Test]
    public async Task PostSealDepthLimitAttachesTheErrorToTheRefusedDescendant()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId container = protocol.Container;
            FieldId item = protocol.Item;

            // A chain deeper than the default limit of 128 levels; the item sits at the bottom.
            LazyPopulator Nest(int levels) => (in MutField c) =>
            {
                if (levels > 1)
                {
                    _ = c.AppendLazy(container, FieldValue.None, Nest(levels - 1));
                }
                else
                {
                    _ = c.Append(item, FieldValue.NewU64(1));
                }

                return 0;
            };
            protocol.Script = (in MutField c) => _ = c.AppendLazy(container, FieldValue.None, Nest(150));
            Packet packet = _Parse(stack, id);
            int before = packet.FieldCount(materialize: false);

            bool found = packet.TryGetFieldValue(item, out _, materialize: true);
            bool hasErrorField = packet.TryGetFieldValue(stack.PacketErrorFieldId, out _, materialize: false);

            await Assert.That(found).IsFalse();
            await Assert.That(packet.ErrorCount).IsEqualTo(1);
            await Assert.That(hasErrorField).IsTrue();
            await Assert.That(packet.FieldCount(materialize: false)).IsGreaterThanOrEqualTo(before);
        }
    }

    #endregion

    #region Failed chunk appends (E9)

    [Test]
    public async Task AWaiterOfAChunkThatItsOwnerCouldNotAddStopsWithAnException()
    {
        FieldStorage storage = default;
        storage.Initialize();
        object boxed = storage;
        typeof(FieldStorage).GetField("_ChunkFailure", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(boxed, 1);
        storage = (FieldStorage)boxed;

        // A slot that is not the first of its chunk waits for the owner; the owner of a later chunk waits for the earlier one.
        FieldAppendException waiter = Assert.Throws<FieldAppendException>(() => storage.EnsureSlot(FieldStorage.FirstChunkSize + 1, postSeal: true));
        FieldAppendException owner = Assert.Throws<FieldAppendException>(
            () => storage.EnsureSlot(FieldStorage.FirstChunkSize + FieldStorage.ChunkSize, postSeal: true));

        await Assert.That(storage.HasChunkFailure).IsTrue();
        await Assert.That(waiter.ParseError.Message).Contains("chunk could not be added");
        await Assert.That(owner.ParseError.Message).Contains("chunk could not be added");
    }

    [Test]
    public async Task AResetClearsTheChunkFailureAndSlotsOfMissingChunksAreNotAddressable()
    {
        FieldStorage storage = default;
        storage.Initialize();
        int firstFollowUp = FieldStorage.FirstChunkSize;
        bool beforeAppend = storage.IsAddressable(firstFollowUp + 1);

        storage.EnsureSlot(firstFollowUp, postSeal: false);
        bool afterAppend = storage.IsAddressable(firstFollowUp + 1);
        bool firstChunk = storage.IsAddressable(0);
        bool laterChunk = storage.IsAddressable(firstFollowUp + FieldStorage.ChunkSize);
        object boxed = storage;
        typeof(FieldStorage).GetField("_ChunkFailure", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(boxed, 1);
        storage = (FieldStorage)boxed;
        bool flagged = storage.HasChunkFailure;
        storage.ResetForReuse(1);

        await Assert.That(beforeAppend).IsFalse();
        await Assert.That(afterAppend).IsTrue();
        await Assert.That(firstChunk).IsTrue();
        await Assert.That(laterChunk).IsFalse();
        await Assert.That(flagged).IsTrue();
        await Assert.That(storage.HasChunkFailure).IsFalse();
    }

    [Test]
    public async Task ACountThatCoversAFailedChunkMovesOnAndTheSlotCountsAsATombstone()
    {
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack();
        using (stack)
        {
            FieldId item = protocol.Item;
            int index = FieldStorage.FirstChunkSize + 1;
            FieldAppendException? failure = null;
            protocol.Script = (in MutField root) =>
                _ = root.AppendLazy(protocol.Container, FieldValue.None, (in MutField c) =>
                {
                    // Simulate the state after an owner failed: the chunk of `index` was never added, the owner's own slot
                    // (the one before) published its tombstone, so the count stands right below this slot.
                    _SetEmbedded(c.Packet, "_Fields", "_ChunkFailure", 1);
                    _SetPrivate(c.Packet, "_AllocatedFieldCount", index);
                    _SetPrivate(c.Packet, "_FieldCount", index);
                    try
                    {
                        _ = c.Append(item, FieldValue.NewU64(1));
                    }
                    catch (FieldAppendException ex)
                    {
                        failure = ex;
                    }

                    return 0;
                });
            Packet packet = _Parse(stack, id);

            Task materialize = Task.Run(packet.MaterializeAll);
            await materialize.WaitAsync(TimeSpan.FromSeconds(5));

            await Assert.That(failure).IsNotNull();
            await Assert.That(packet.FieldCount(materialize: false)).IsEqualTo(index + 1);
            await Assert.That(packet.IsTombstone(index)).IsTrue();
        }
    }

    #endregion

    #region Row limit of the value cache (E12)

    [Test]
    public async Task AValueThatIsNotRecordedDoesNotCountTowardTheRowLimit()
    {
        using SettingsManager manager = new();
        (Stack stack, ScriptProtocol protocol, ProtocolId id) = _BuildStack(manager);
        using (stack)
        {
            Setting setting = manager.GetSetting(CoreLimits.MaxValueCacheRows.Key)!;
            setting.SetPendingValue(SettingValue.Limit(LimitValue.Of(1)));
            setting.Apply();
            ValueCache cache = new(stack, [new ValueCacheFieldConfig(protocol.Item, ValueCaptureMode.AllOccurrences)]);

            // The first value is a string in a U64 series: it is skipped. The second one is recorded and is the one row allowed.
            protocol.Script = (in MutField c) =>
            {
                _ = c.Append(protocol.Item, FieldValue.NewString("not a number"));
                _ = c.Append(protocol.Item, FieldValue.NewU64(2));
            };

            _ = _Parse(stack, id, cache);

            ValueCacheSeries<ulong> series = cache.GetSeries<ulong>(protocol.Item);
            await Assert.That(series.Count).IsEqualTo(1);
            await Assert.That(series[0].Value).IsEqualTo(2UL);
            await Assert.That(cache.IsRecordingIncomplete).IsFalse();
        }
    }

    #endregion

    #region Store and series (E8, E11, S1)

    [Test]
    public async Task APreparedSlotChangesNothingAndTheNextAppendUsesIt()
    {
        ChunkedGrowOnlyStore<int> store = new(chunkShift: 4);

        store.PrepareNextSlot();
        store.PrepareNextSlot();
        await Assert.That(store.Count).IsEqualTo(0);

        store.AppendOwned(5);
        await Assert.That(store.Count).IsEqualTo(1);
        await Assert.That(store.Get(0)).IsEqualTo(5);

        // Across a chunk boundary: after 16 rows the next slot lies in the next chunk; preparing it publishes nothing.
        for (int i = 1; i < 16; i++)
        {
            store.AppendOwned(i + 5);
        }

        store.PrepareNextSlot();
        await Assert.That(store.Count).IsEqualTo(16);
        store.AppendOwned(100);
        await Assert.That(store.Get(16)).IsEqualTo(100);
    }

    [Test]
    public async Task AClearThatOverlapsARecordThrowsAndTheStoreStaysUsable()
    {
        EffectStore<int> store = new();
        store.Record(1, 10, 100);
        _SetPrivate(store, "_RecordGate", 1); // A Record is running right now.

        InvalidOperationException clearRefused = Assert.Throws<InvalidOperationException>(store.Clear);
        InvalidOperationException recordRefused = Assert.Throws<InvalidOperationException>(() => store.Record(2, 10, 200));
        _SetPrivate(store, "_RecordGate", 0);
        bool stillThere = store.TryGet(1, 10, out int effect);
        store.Clear();
        bool gone = store.TryGet(1, 10, out _);

        await Assert.That(clearRefused.Message).Contains("Clear must not overlap Record");
        await Assert.That(recordRefused.Message).Contains("Concurrent Record");
        await Assert.That(stillThere).IsTrue();
        await Assert.That(effect).IsEqualTo(100);
        await Assert.That(gone).IsFalse();
    }

    #endregion
}
