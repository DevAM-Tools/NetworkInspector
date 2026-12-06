// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>Tests deterministic priority selector resolution in <see cref="InterfaceResolver"/>.</summary>
public sealed class InterfaceResolverTests
{
    #region Fixtures

    /// <summary>Builds the standard multi-adapter fixture with a unique Wi-Fi adapter and two ambiguous VLAN
    /// adapters.</summary>
    private static IReadOnlyList<LiveInterfaceInfo> _CreateAdapters() =>
    [
        new LiveInterfaceInfo(
            @"\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}",
            "4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F",
            "Wi-Fi",
            "Wireless Adapter",
            null,
            ["192.168.1.10"],
            false,
            true),
        new LiveInterfaceInfo(
            @"\Device\NPF_{11111111-2222-3333-4444-555555555555}",
            "11111111-2222-3333-4444-555555555555",
            "VLAN",
            "VLAN Adapter A",
            null,
            [],
            false,
            true),
        new LiveInterfaceInfo(
            @"\Device\NPF_{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}",
            "AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE",
            "VLAN",
            "VLAN Adapter B",
            null,
            [],
            false,
            true),
    ];

    #endregion

    #region Resolution tests

    [Test, Property("Card", "TEST-LIVE-RESOLVE")]
    public async Task TryResolveMatchesByDeviceNameGuidSelectorUiNameAndReportsAmbiguityOrMissing()
    {
        IReadOnlyList<LiveInterfaceInfo> adapters = _CreateAdapters();
        string expectedDevice = @"\Device\NPF_{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}";

        // Exact DeviceName, bare GUID (upper and lower), braced {GUID}, exact UiName, and case-insensitive UiName.
        string[] validSelectors =
        [
            expectedDevice,
            "4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F",
            "4b5c8e2a-9d1e-4f3b-8c7a-1a2b3c4d5e6f",
            "{4B5C8E2A-9D1E-4F3B-8C7A-1A2B3C4D5E6F}",
            "Wi-Fi",
            "wi-fi",
        ];

        foreach (string selector in validSelectors)
        {
            bool ok = InterfaceResolver.TryResolve(selector, adapters, out LiveInterfaceInfo? match,
                out LiveCaptureError? err);
            await Assert.That(ok).IsTrue();
            await Assert.That(err).IsNull();
            await Assert.That(match!.DeviceName).IsEqualTo(expectedDevice);
        }

        // Missing selector → InterfaceNotFound.
        bool missingOk = InterfaceResolver.TryResolve("missing", adapters, out LiveInterfaceInfo? missingMatch,
            out LiveCaptureError? missingErr);
        await Assert.That(missingOk).IsFalse();
        await Assert.That(missingMatch).IsNull();
        await Assert.That(missingErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InterfaceNotFound);

        // Blank selector → InvalidOption.
        foreach (string blank in new[] { "", "   " })
        {
            bool blankOk = InterfaceResolver.TryResolve(blank, adapters, out LiveInterfaceInfo? blankMatch,
                out LiveCaptureError? blankErr);
            await Assert.That(blankOk).IsFalse();
            await Assert.That(blankMatch).IsNull();
            await Assert.That(blankErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InvalidOption);
        }

        // Ambiguous friendly name → AmbiguousInterface naming both candidate selectors.
        bool ambigOk = InterfaceResolver.TryResolve("VLAN", adapters, out LiveInterfaceInfo? ambigMatch,
            out LiveCaptureError? ambigErr);
        await Assert.That(ambigOk).IsFalse();
        await Assert.That(ambigMatch).IsNull();
        await Assert.That(ambigErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.AmbiguousInterface);
        await Assert.That(ambigErr.Value.Message).Contains("11111111-2222-3333-4444-555555555555");
        await Assert.That(ambigErr.Value.Message).Contains("AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE");

        // Case-insensitive "any" / "ANY" opens multi-interface capture when usable adapters exist and no single device
        // is named "any".
        using FakePcapNative fakeNative = new();
        fakeNative.Devices.Add(new NativePcapDevice(
            expectedDevice,
            "Wireless Adapter",
            InterfaceDiscovery.PcapIfUp,
            [new NativePcapAddress("192.168.1.10", null)]));
        foreach (string anySelector in new[] { "any", "ANY", "  AnY  " })
        {
            bool anyOpened = LiveSource.TryOpenCore(
                anySelector,
                fakeNative,
                EmptyOsNetworkInterfaceProvider.Instance,
                out LiveSource? anySource,
                out LiveCaptureError? anyErr);
            using (anySource)
            {
                await Assert.That(anyOpened).IsTrue().Because(anyErr?.Message ?? string.Empty);
                await Assert.That(anyErr).IsNull();
                await Assert.That(anySource).IsNotNull();
            }
        }
    }

    /// <summary>
    /// Covers null-list guard, direct <see cref="InterfaceResolutionKind"/> branches, and single-only <c>TryResolve</c>
    /// rejection of <c>any</c>.
    /// </summary>
    [Test]
    public async Task TryResolveSelectorValidatesNullGuardDistinguishesAnyAndRejectsSingleOnlyAny()
    {
        IReadOnlyList<LiveInterfaceInfo> adapters = _CreateAdapters();

        await Assert.That(() => InterfaceResolver.TryResolveSelector("any", null!, out _, out _,
            out _)) // Invariant: testing null guard.
            .Throws<ArgumentNullException>();

        // Without a native "any" device: TryResolveSelector returns Any, whereas single-only TryResolve returns
        // InterfaceNotFound.
        bool wildcardOk = InterfaceResolver.TryResolveSelector(
            "any",
            adapters,
            out InterfaceResolutionKind wildcardKind,
            out LiveInterfaceInfo? wildcardMatch,
            out LiveCaptureError? wildcardErr);
        await Assert.That(wildcardOk).IsTrue();
        await Assert.That(wildcardKind).IsEqualTo(InterfaceResolutionKind.Any);
        await Assert.That(wildcardMatch).IsNull();
        await Assert.That(wildcardErr).IsNull();

        bool singleOnlyAny = InterfaceResolver.TryResolve("any", adapters, out LiveInterfaceInfo? singleMatch,
            out LiveCaptureError? singleErr);
        await Assert.That(singleOnlyAny).IsFalse();
        await Assert.That(singleMatch).IsNull();
        await Assert.That(singleErr!.Value.Code).IsEqualTo(LiveCaptureErrorCode.InterfaceNotFound);

        // With a native Linux "any" device: TryResolveSelector returns Single with that concrete device.
        LiveInterfaceInfo nativeAny = new("any", "any", "any", "Pseudo-device", null, [], false, true);
        bool nativeOk = InterfaceResolver.TryResolveSelector(
            "ANY",
            [nativeAny, .. adapters],
            out InterfaceResolutionKind nativeKind,
            out LiveInterfaceInfo? resolvedNative,
            out _);
        await Assert.That(nativeOk).IsTrue();
        await Assert.That(nativeKind).IsEqualTo(InterfaceResolutionKind.Single);
        await Assert.That(resolvedNative).IsSameReferenceAs(nativeAny);
    }

    #endregion
}
