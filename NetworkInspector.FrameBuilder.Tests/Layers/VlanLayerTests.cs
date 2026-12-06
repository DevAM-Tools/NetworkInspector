// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.FrameBuilder.Tests.Layers;

/// <summary>
/// Entry validation of <see cref="VlanLayer"/>: VLAN id, PCP and DEI that do not fit their 12/3/1-bit TCI
/// fields are rejected at construction with an <see cref="ArgumentOutOfRangeException"/> naming the
/// parameter, for both constructors, and the largest valid values are written unmasked.
/// </summary>
internal sealed class VlanLayerTests
{
    /// <summary>
    /// Asserts that <paramref name="create"/> throws an <see cref="ArgumentOutOfRangeException"/> for
    /// <paramref name="paramName"/>.
    /// </summary>
    /// <param name="create">Constructor call under test.</param>
    /// <param name="paramName">Expected parameter name in the exception.</param>
    /// <returns>A task that completes when the assertion ran.</returns>
    private static async Task _AssertRejects(Func<object> create, string paramName)
    {
        ArgumentOutOfRangeException? error = await Assert.That(create).Throws<ArgumentOutOfRangeException>();
        await Assert.That(error?.ParamName).IsEqualTo(paramName);
    }

    /// <summary>VLAN id 4095, PCP 7 and DEI 1 fill the TCI with 0xFFFF on both constructors.</summary>
    [Test]
    public async Task MaximumFieldsWriteTciFFFF()
    {
        byte[] standard = new byte[4];
        byte[] qinq = new byte[4];

        new VlanLayer(0x0FFF, pcp: 7, dei: 1).WriteHeader(standard);
        new VlanLayer(0x0FFF, isQinQ: true, pcp: 7, dei: 1).WriteHeader(qinq);

        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(standard)).IsEqualTo((ushort)0xFFFF);
        await Assert.That(BinaryPrimitives.ReadUInt16BigEndian(qinq)).IsEqualTo((ushort)0xFFFF);
    }

    /// <summary>VLAN id 4096 is rejected instead of masked to 0.</summary>
    [Test]
    public async Task VlanIdAbove4095Throws()
    {
        await _AssertRejects(static () => new VlanLayer(0x1000), "vlanId");
        await _AssertRejects(static () => new VlanLayer(0x1000, isQinQ: true), "vlanId");
    }

    /// <summary>PCP 8 is rejected instead of losing its high bit.</summary>
    [Test]
    public async Task PcpAbove7Throws()
    {
        await _AssertRejects(static () => new VlanLayer(1, pcp: 8), "pcp");
        await _AssertRejects(static () => new VlanLayer(1, isQinQ: true, pcp: 8), "pcp");
    }

    /// <summary>DEI 2 is rejected instead of spilling into the PCP field.</summary>
    [Test]
    public async Task DeiAbove1Throws()
    {
        await _AssertRejects(static () => new VlanLayer(1, dei: 2), "dei");
        await _AssertRejects(static () => new VlanLayer(1, isQinQ: true, dei: 2), "dei");
    }
}
