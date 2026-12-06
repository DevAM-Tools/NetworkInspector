// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using BindingFlags = System.Reflection.BindingFlags;

namespace NetworkInspector.Protocols.Tests.Infrastructure;

/// <summary>Checks the actual callback and state retained by a protocol before any reader materializes it.</summary>
internal static class LazyRegistrationProbe
{
    #region Expected state classification

    /// <summary>Expected shape of the shared state retained by a lazy registration.</summary>
    internal enum State
    {
        /// <summary>No shared object is retained.</summary>
        None,

        /// <summary>A reusable <see cref="SomeIpMemberInfo"/> descriptor is retained.</summary>
        Member,

        /// <summary>A per-packet <c>HttpBodyState</c> wrapper is retained for a decoded HTTP body.</summary>
        DecodedHttp,
    }

    #endregion

    #region Private storage inspection

    /// <summary>Reads test-only storage outside the measured interval. The public field API intentionally hides
    /// deferred state.</summary>
    private static (LazyPopulator Callback, FieldValue Input, object? Shared) _Read(Packet packet, Type protocol,
        string? containerField)
    {
        const BindingFlags privateField = BindingFlags.Instance | BindingFlags.NonPublic;
        object registry = typeof(Packet).GetField("_Lazy", privateField)!.GetValue(
            packet)!; // Invariant: Packet declares private _Lazy struct field.
        if (containerField is not null)
        {
            FieldId field = packet.Stack.GetFieldId(containerField)!
                .Value; // Invariant: test passes a registered container field name.
            object? callbacksValue = registry.GetType().GetField("_Callbacks", privateField)!.GetValue(
                registry); // Invariant: _Callbacks exists.
            if (callbacksValue is LazyPopulator?[] callbacks
                && packet.TryGetFieldValue(field, out FieldValue value, materialize: false))
            {
                foreach (LazyPopulator? callback in callbacks)
                {
                    if (callback?.Target?.GetType() == protocol)
                    {
                        return (callback, value, null);
                    }
                }
            }
            throw new InvalidOperationException(Invariant($"Missing callback for {containerField} of {protocol.Name}."));
        }
        Array entries = (Array?)registry.GetType().GetField("_Entries", privateField)!.GetValue(
            registry) // Invariant: LazyPopulatorRegistry declares _Entries.
            ?? throw new InvalidOperationException(Invariant($"Missing explicit-input table for {protocol.Name}."));
        foreach (object entry in entries)
        {
            Type type = entry.GetType();
            if (type.GetField("Populator", privateField)!.GetValue(
                entry) is LazyPopulator callback // Invariant: LazyEntry declares Populator.
                && callback.Target?.GetType() == protocol)
            {
                FieldValue input = (FieldValue)type.GetField("Input", privateField)!.GetValue(
                    entry)!; // Invariant: LazyEntry declares non-null struct Input.
                return (callback, input, type.GetField("Shared", privateField)!.GetValue(
                    entry)); // Invariant: LazyEntry declares Shared.
            }
        }
        throw new InvalidOperationException(Invariant($"Missing pending callback of {protocol.Name}."));
    }

    #endregion

    #region Isolated registration probe

    /// <summary>A recycled Build parse repeats the captured insert in isolation from framing, display formatters and
    /// body decoding.</summary>
    private sealed class InsertProbe(LazyPopulator callback, FieldValue input, object? shared, bool useContainerValue)
        : IProtocol
    {
        /// <inheritdoc/>
        public string Name => "insertprobe";

        /// <inheritdoc/>
        public string UiName => "Lazy insertion allocation probe";

        /// <summary>Registered field identifier for the synthetic container.</summary>
        internal FieldId Field { get; set; }

        /// <summary>Bytes allocated by the most recent <c>AppendLazy</c> call.</summary>
        internal long Bytes { get; private set; }

        /// <summary>Total number of parses observed by this probe.</summary>
        internal int Runs { get; private set; }

        /// <inheritdoc/>
        public ParseResult Parse(in MutField parentField, ReadOnlyMemory<byte> data, in ParseContext context)
        {
            Runs++;
            long start = GC.GetAllocatedBytesForCurrentThread();
            if (useContainerValue)
            {
                parentField.AppendLazy(Field, input, callback);
            }
            else
            {
                parentField.AppendLazy(Field, FieldValue.None, callback, input, shared);
            }
            Bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            return 0;
        }
    }

    #endregion

    #region Verification entry point

    /// <summary>Checks reuse across two real parses and measures the registration of the same callback, input and state
    /// after warm-up.</summary>
    internal static async Task Check(Packet packet, Type protocol, State state, string? containerField = null)
    {
        (LazyPopulator Callback, FieldValue Input, object? Shared) first = _Read(packet, protocol, containerField);
        ParseOptions replay = new();
        bool parsed = Packet.TryParse(packet, packet.Id, packet.Stack, packet.Frame, in replay,
            out ParseFailure failure);
        await Assert.That(parsed).IsTrue();
        await Assert.That(failure).IsEqualTo(ParseFailure.None);
        (LazyPopulator Callback, FieldValue Input, object? Shared) second = _Read(packet, protocol, containerField);
        await Assert.That(second.Callback).IsSameReferenceAs(first.Callback);
        switch (state)
        {
            case State.None:
                await Assert.That(first.Shared).IsNull();
                await Assert.That(second.Shared).IsNull();
                break;
            case State.Member:
                await Assert.That(first.Shared is SomeIpMemberInfo).IsTrue();
                await Assert.That(second.Shared).IsSameReferenceAs(first.Shared);
                break;
            case State.DecodedHttp:
                await Assert.That(first.Shared?.GetType().Name).IsEqualTo("HttpBodyState");
                Type expectedType = first.Shared!
                    .GetType(); // Invariant: previous assertion proved first.Shared is non-null.
                await Assert.That(second.Shared?.GetType()).IsEqualTo(expectedType);
                await Assert.That(ReferenceEquals(first.Shared, second.Shared)).IsFalse();
                break;
        }

        using SettingsManager settings = new();
        StackBuilder builder = new(settings, new FrameInterfaceRegistry());
        InsertProbe probe = new(second.Callback, second.Input, second.Shared, containerField is not null);
        FieldType type = containerField is null
            ? FieldType.None
            : second.Input.Type;
        ProtocolId id = builder.RegisterProtocol(probe, (b, p, _) => probe.Field = b.RegisterField(p, "insertprobe.field", "Field", type));
        using Stack stack = builder.Build();
        Frame frame = Frame.Create(0, Timestamp.FromSecs(0), new byte[1], LinkType.Ethernet, FrameInterfaceId.Invalid,
            stack.FrameInterfaceRegistry).Value;
        ParseOptions options = new(firstProtocol: id);
        bool started = Packet.TryParse(0, stack, frame, in options, out Packet? warm, out _);
        await Assert.That(started).IsTrue();

        // Measure multiple recycled rounds and assert on the minimum so transient JIT/runtime bookkeeping cannot flake
        // the check.
        const int rounds = 5;
        long minBytes = long.MaxValue;
        for (int round = 0; round < rounds; round++)
        {
            bool recycled = Packet.TryParse(warm!, 0, stack, frame, in options,
                out _); // Invariant: started is true so warm is non-null.
            await Assert.That(recycled).IsTrue();
            await Assert.That(warm!.ErrorCount).IsEqualTo(0); // Invariant: started is true so warm is non-null.
            minBytes = Math.Min(minBytes, probe.Bytes);
        }

        await Assert.That(probe.Runs).IsEqualTo(1 + rounds);
        await Assert.That(minBytes).IsEqualTo(0L);
    }

    #endregion
}
