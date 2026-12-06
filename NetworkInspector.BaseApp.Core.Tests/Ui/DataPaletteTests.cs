// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>Code tests of the palette size: which numbers are a color.</summary>
public sealed class DataPaletteTests
{
    [Test]
    [Arguments(1, true)]
    [Arguments(10, true)]
    [Arguments(0, false)]
    [Arguments(11, false)]
    [Arguments(-1, false)]
    [Arguments(int.MinValue, false)]
    [Arguments(int.MaxValue, false)]
    public async Task NumbersOneToTenAreColors(int color, bool expected) => await Assert.That(DataPalette.IsColor(
        color)).IsEqualTo(expected);

    [Test]
    public async Task NoneIsAColor() => await Assert.That(DataPalette.IsColor(null)).IsTrue();

    [Test]
    [Arguments(1, "blue")]
    [Arguments(4, "orange")]
    [Arguments(10, "olive")]
    public async Task EveryColorHasItsName(int color, string name) => await Assert.That(DataPalette.NameOf(color))
        .IsEqualTo(name);

    [Test]
    [Arguments(0)]
    [Arguments(11)]
    public async Task ANumberOutsideThePaletteHasNoName(int color) =>
        await Assert.That(() => DataPalette.NameOf(color)).Throws<ArgumentOutOfRangeException>();
}
