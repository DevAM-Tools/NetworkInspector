// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Stacks;

/// <summary>
/// The stack layout a created stack reads once (header sum, MTU, depth, fragmentability, active post-fix phases):
/// every library layer declares the phases it acts in and acts in no other, so skipping the other walks keeps
/// the frame bytes; and the builds that cannot use a precomputed layout (a <c>default</c> created stack, a per-build
/// value override) read it from their values and emit the same frames.
/// </summary>
/// <remarks>
/// The phase declaration is internal to the library, so the first two tests reach it by reflection.  Host effect:
/// contained (in-process, a few kilobytes).
/// </remarks>
internal sealed class StackLayoutTests
{
    #region Configuration and state

    /// <summary>Destination MAC of the test frames.</summary>
    private static readonly MacAddress _DstMac = MacAddress.FromBytes([0x02, 0, 0, 0, 0, 0x01]);

    /// <summary>Source MAC of the test frames.</summary>
    private static readonly MacAddress _SrcMac = MacAddress.FromBytes([0x02, 0, 0, 0, 0, 0x02]);

    /// <summary>IPv4 source address.</summary>
    private static readonly IPv4Address _SrcIp4 = new(0x0A000001);

    /// <summary>IPv4 destination address.</summary>
    private static readonly IPv4Address _DstIp4 = new(0x0A000002);

    /// <summary>The library assembly whose layers are checked.</summary>
    private static readonly Assembly _Library = typeof(FrameStack).Assembly;

    /// <summary>The internal phase declaration interface, looked up by name.</summary>
    private static readonly Type? _Participant = _Library.GetType("NetworkInspector.FrameBuilder.IFixPhaseParticipant");

    /// <summary>Byte every probe frame starts with, so any write shows.</summary>
    private const byte _FrameFill = 0xA5;

    #endregion

    #region Phase declarations

    /// <summary>Every layer type of the library declares its post-fix phases; none falls back to every phase.</summary>
    [Test]
    public async Task EveryLibraryLayerDeclaresItsFixPhases()
    {
        Type[] layers = _LibraryLayers();
        string[] undeclared = [.. layers.Where(static t => _Participant is null || !_Participant.IsAssignableFrom(t))
            .Select(static t => t.Name)];

        await Assert.That(_Participant).IsNotNull();
        await Assert.That(layers).Contains(typeof(UdpLayer));
        await Assert.That(undeclared).IsEmpty();
    }

    /// <summary>
    /// A library layer changes no frame byte and no context member in a phase outside its declaration, so the
    /// engine may skip the walk of a phase in which no layer of the stack acts.
    /// </summary>
    [Test]
    public async Task LibraryLayersActOnlyInTheirDeclaredFixPhases()
    {
        MethodInfo? declared = _Participant?.GetMethod("FixPhases");
        MethodInfo probe =
            typeof(StackLayoutTests).GetMethod(nameof(_ActsOutsideDeclaredPhases), BindingFlags.NonPublic | BindingFlags
                .Static)!; // Invariant: declared below.
        List<string> violations = [];
        foreach (Type layer in _LibraryLayers())
        {
            object? mask = declared?.Invoke(Activator.CreateInstance(layer), null);
            int bits = Convert.ToInt32(mask, CultureInfo.InvariantCulture);
            if (probe.MakeGenericMethod(layer).Invoke(null, [bits]) is string violation)
            {
                violations.Add(violation);
            }
        }

        await Assert.That(declared).IsNotNull();
        await Assert.That(violations).IsEmpty();
    }

    /// <summary>Returns the value types of the library that are protocol layers.</summary>
    /// <returns>Every non-generic layer struct of the library.</returns>
    private static Type[] _LibraryLayers()
        => [.. _Library.GetTypes().Where(static t => t.IsValueType && !t.IsGenericTypeDefinition
            && typeof(IProtocolLayer).IsAssignableFrom(t))];

    /// <summary>
    /// Runs every phase outside <paramref name="declared"/> on <c>default(<typeparamref name="TLayer"/>)</c> over a
    /// filled frame and context and reports the first phase that changed either.
    /// </summary>
    /// <typeparam name="TLayer">Layer type under test.</typeparam>
    /// <param name="declared">Declared phase bits (<c>1 &lt;&lt; phase</c>).</param>
    /// <returns>The violation, or <see langword="null"/> when every undeclared phase is a no-op.</returns>
    private static string? _ActsOutsideDeclaredPhases<TLayer>(int declared)
        where TLayer : struct, IProtocolLayer
    {
        TLayer layer = default;
        for (int phase = (int)FixPhase.Length; phase <= (int)FixPhase.Trailer; phase++)
        {
            if ((declared & (1 << phase)) != 0)
            {
                continue;
            }

            byte[] frame = new byte[256];
            byte[] source = new byte[16];
            byte[] destination = new byte[16];
            Array.Fill(frame, _FrameFill);
            Array.Fill(source, (byte)0x11);
            Array.Fill(destination, (byte)0x22);
            PostFixContext ctx = new()
            {
                PseudoSrcIp = source,
                PseudoDstIp = destination,
                PseudoIpLength = 4,
                PseudoProtocol = 17,
                TransportOffset = 3,
                TransportEnd = 9,
                TotalLength = frame.Length,
            };

            layer.ApplyPostFix((FixPhase)phase, frame, 0, frame.Length, ref ctx);

            bool untouched = Array.TrueForAll(frame, static b => b == _FrameFill)
                && Array.TrueForAll(source, static b => b == 0x11)
                && Array.TrueForAll(destination, static b => b == 0x22)
                && ctx.Status == BuildStatus.Success
                && ctx.PseudoIpLength == 4
                && !ctx.PseudoIsIPv6
                && ctx.PseudoProtocol == 17
                && ctx.TransportOffset == 3
                && ctx.TransportEnd == 9
                && ctx.PseudoSrcIp.Length == 16
                && ctx.PseudoDstIp.Length == 16;
            if (!untouched)
            {
                return Invariant($"{typeof(TLayer).Name} acts in undeclared phase {(FixPhase)phase}.");
            }
        }

        return null;
    }

    #endregion

    #region Builds without a precomputed layout

    /// <summary>
    /// A <c>default</c> created stack has no precomputed layout: it reads it from its default layer values and emits
    /// the frame a created stack of the same values emits, with the IPv4 and UDP lengths and checksums filled.
    /// </summary>
    [Test]
    public async Task DefaultCreatedStackBuildsLikeACreatedStackOfDefaultValues()
    {
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StackEnd>>, NoTrailer, NoInterceptor> unset =
            default;
        CreatedStack<StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StackEnd>>, NoTrailer, NoInterceptor> created =
            FrameStack.Start(default(IPv4Layer)).Then(default(UdpLayer)).CreateWithFixedValues();
        byte[] payload = [1, 2, 3, 4];

        (BuildStatus unsetStatus, byte[] unsetFrame) = _BuildOne(in unset, payload);
        (BuildStatus createdStatus, byte[] createdFrame) = _BuildOne(in created, payload);

        await Assert.That(unsetStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(createdStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(Convert.ToHexString(unsetFrame)).IsEqualTo(Convert.ToHexString(createdFrame));
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(unsetFrame.AsSpan(2))).IsEqualTo((ushort)32);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(unsetFrame.AsSpan(24))).IsEqualTo((ushort)12);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(unsetFrame.AsSpan(10))).IsNotEqualTo((ushort)0);
    }

    /// <summary>
    /// A per-build value override uses the header size of its own DNS layer, not the one stored at creation, and
    /// emits the frame a created stack of the overriding values emits.
    /// </summary>
    [Test]
    public async Task ValueOverrideUsesTheOverridingHeaderSize()
    {
        StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer,
            StackEnd>>>> stored =
            _DnsStack(DnsLayer.BuildQuery(1, "a.example", DnsLayer.DnsType.A), maxFrameSize: 1518);
        StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer,
            StackEnd>>>> other =
            _DnsStack(DnsLayer.BuildQuery(1, "longer.example.org", DnsLayer.DnsType.A), maxFrameSize: 1518);
        CreatedStack<StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer,
            StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> created = FrameStack.CreateWithFixedValues(in stored);
        CreatedStack<StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer,
            StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> reference = FrameStack.CreateWithFixedValues(in other);

        (BuildStatus status, byte[] frame) = _BuildOverride(in created, in other, []);
        (_, byte[] expected) = _BuildOne(in reference, []);

        await Assert.That(status).IsEqualTo(BuildStatus.Success);
        await Assert.That(frame.Length).IsEqualTo(reference.HeaderSize);
        await Assert.That(frame.Length).IsGreaterThan(created.HeaderSize);
        await Assert.That(Convert.ToHexString(frame)).IsEqualTo(Convert.ToHexString(expected));
    }

    /// <summary>
    /// A per-build value override uses the MTU of its own Ethernet layer: a frame that fits the stored MTU but not the
    /// overriding one (with IPv4 DontFragment) reports <see cref="BuildStatus.FragmentationRequired"/>.
    /// </summary>
    [Test]
    public async Task ValueOverrideUsesTheOverridingMtu()
    {
        StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer,
            StackEnd>>>> stored =
            _DnsStack(DnsLayer.BuildQuery(1, "a.example", DnsLayer.DnsType.A), maxFrameSize: 1518);
        StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer, StatelessStack<EthernetLayer,
            StackEnd>>>> small =
            _DnsStack(DnsLayer.BuildQuery(1, "a.example", DnsLayer.DnsType.A), maxFrameSize: 60);
        CreatedStack<StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer,
            StatelessStack<EthernetLayer, StackEnd>>>>,
            NoTrailer, NoInterceptor> created = FrameStack.CreateWithFixedValues(in stored);
        byte[] payload = new byte[100];

        (BuildStatus storedStatus, _) = _BuildOne(in created, payload);
        (BuildStatus overrideStatus, byte[] overrideFrame) = _BuildOverride(in created, in small, payload);

        await Assert.That(storedStatus).IsEqualTo(BuildStatus.Success);
        await Assert.That(overrideStatus).IsEqualTo(BuildStatus.FragmentationRequired);
        await Assert.That(overrideFrame.Length).IsEqualTo(0);
    }

    /// <summary>Composes Ethernet → IPv4 (DontFragment) → UDP → <paramref name="dns"/>.</summary>
    /// <param name="dns">DNS message layer.</param>
    /// <param name="maxFrameSize">Ethernet MTU in bytes.</param>
    /// <returns>The stack values.</returns>
    private static StatelessStack<DnsLayer, StatelessStack<UdpLayer, StatelessStack<IPv4Layer,
        StatelessStack<EthernetLayer, StackEnd>>>> _DnsStack(
        DnsLayer dns, ushort maxFrameSize)
        => FrameStack.Start(new EthernetLayer(_DstMac, _SrcMac, maxFrameSize: maxFrameSize))
            .Then(new IPv4Layer(_SrcIp4, _DstIp4)).Then(new UdpLayer(5353, 53)).Then(dns);

    /// <summary>Builds the first frame of <paramref name="stack"/>.</summary>
    /// <typeparam name="TStack">Stateless cons-list.</typeparam>
    /// <param name="stack">Created stack.</param>
    /// <param name="payload">Payload.</param>
    /// <returns>The status after the first <c>MoveNext</c> and the frame (empty when none was written).</returns>
    private static (BuildStatus Status, byte[] Frame) _BuildOne<TStack>(
        in CreatedStack<TStack, NoTrailer, NoInterceptor> stack, byte[] payload)
        where TStack : struct, IStackNode, IStatelessStack
    {
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build(payload);
        byte[] buffer = new byte[2048];
        bool wrote = sequence.MoveNext(buffer, out int written);
        return (sequence.Status, wrote
            ? buffer[..written]
            : []);
    }

    /// <summary>Builds the first frame of <paramref name="stack"/> with <paramref name="values"/> overriding its
    /// values.</summary>
    /// <typeparam name="TStack">Stateless cons-list.</typeparam>
    /// <param name="stack">Created stack.</param>
    /// <param name="values">Overriding layer values.</param>
    /// <param name="payload">Payload.</param>
    /// <returns>The status after the first <c>MoveNext</c> and the frame (empty when none was written).</returns>
    private static (BuildStatus Status, byte[] Frame) _BuildOverride<TStack>(
        in CreatedStack<TStack, NoTrailer, NoInterceptor> stack, in TStack values, byte[] payload)
        where TStack : struct, IStackNode, IStatelessStack
    {
        using FrameSequence<TStack, NoTrailer, NoInterceptor> sequence = stack.Build(in values, payload);
        byte[] buffer = new byte[2048];
        bool wrote = sequence.MoveNext(buffer, out int written);
        return (sequence.Status, wrote
            ? buffer[..written]
            : []);
    }

    #endregion
}
