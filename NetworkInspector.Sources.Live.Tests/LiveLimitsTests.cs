// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Live.Tests;

/// <summary>
/// Unit tests for <see cref="LiveLimits"/> catalog integrity and <see cref="LiveSourceOptions"/> validation and live
/// binding.
/// Thread-safety: stateless test fixture.
/// </summary>
internal sealed class LiveLimitsTests
{
    #region Catalog and option validation tests

    /// <summary>Verifies <see cref="LiveLimits.All"/> passes <see cref="LimitCatalog.Check"/> with expected defaults
    /// and ranges.</summary>
    [Test]
    public async Task LiveLimitsCatalogIsValidUniqueAndAllowsOff()
    {
        IReadOnlyList<LimitCatalogProblem> problems = LimitCatalog.Check(LiveLimits.All);

        await Assert.That(problems).IsEmpty();
        await Assert.That(LiveLimits.All.Count).IsEqualTo(4);
        await Assert.That(LiveLimits.SnapLength.Key).IsEqualTo("live.snapLength");
        await Assert.That(LiveLimits.SnapLength.DefaultValue).IsEqualTo(LimitValue.Of(262_144));
        await Assert.That(LiveLimits.SnapLength.AllowOff).IsTrue();

        await Assert.That(LiveLimits.KernelBufferSize.Key).IsEqualTo("live.kernelBufferSize");
        await Assert.That(LiveLimits.KernelBufferSize.DefaultValue).IsEqualTo(LimitValue.Of(64L << 20));
        await Assert.That(LiveLimits.KernelBufferSize.AllowOff).IsTrue();

        await Assert.That(LiveLimits.MaxFilterLength.Key).IsEqualTo("live.maxFilterLength");
        await Assert.That(LiveLimits.MaxFilterLength.DefaultValue).IsEqualTo(LimitValue.Of(8L << 10));
        await Assert.That(LiveLimits.MaxFilterLength.AllowOff).IsTrue();

        await Assert.That(LiveLimits.MaxInterfaces.Key).IsEqualTo("live.maxInterfaces");
        await Assert.That(LiveLimits.MaxInterfaces.DefaultValue).IsEqualTo(LimitValue.Of(4_096));
        await Assert.That(LiveLimits.MaxInterfaces.AllowOff).IsTrue();
    }

    /// <summary>Verifies default values, inclusive boundary values, and <see cref="LimitValue.Off"/> on
    /// <see cref="LiveSourceOptions"/>.</summary>
    [Test]
    public async Task LiveSourceOptionsAcceptDefaultsBoundariesAndOff()
    {
        LiveSourceOptions defaults = new();
        await Assert.That(defaults.Promiscuous).IsTrue();
        await Assert.That(defaults.ImmediateMode).IsTrue();
        await Assert.That(defaults.ReadTimeout).IsEqualTo(TimeSpan.FromMilliseconds(10));
        await Assert.That(defaults.MaxFrames).IsEqualTo(0L);
        await Assert.That(defaults.MaxDuration).IsNull();
        await Assert.That(defaults.FrameSlabSize).IsEqualTo(65_536);
        await Assert.That(defaults.ErrorTolerance).IsEqualTo(ErrorToleranceMode.Tolerant);

        LiveSourceOptions minOpts = new()
        {
            ReadTimeout = TimeSpan.FromMilliseconds(1),
            MaxFrames = 0,
            MaxDuration = TimeSpan.FromMilliseconds(1),
            FrameSlabSize = 0,
            SnapLength = LimitValue.Of(64),
            KernelBufferSize = LimitValue.Of(1L << 20),
            MaxFilterLength = LimitValue.Of(64),
            MaxInterfaces = LimitValue.Of(1),
        };
        LiveSourceOptions maxOpts = new()
        {
            ReadTimeout = TimeSpan.FromSeconds(60),
            MaxFrames = ArrayIndexIdRange.MaxCount,
            FrameSlabSize = 16 * 1024 * 1024,
            SnapLength = LimitValue.Of(16L << 20),
            KernelBufferSize = LimitValue.Of(int.MaxValue),
            MaxFilterLength = LimitValue.Of(1L << 20),
            MaxInterfaces = LimitValue.Of(65_536),
        };
        LiveSourceOptions offOpts = new()
        {
            SnapLength = LimitValue.Off,
            KernelBufferSize = LimitValue.Off,
            MaxFilterLength = LimitValue.Off,
            MaxInterfaces = LimitValue.Off,
        };

        await Assert.That(minOpts.SnapLength).IsEqualTo(LimitValue.Of(64));
        await Assert.That(maxOpts.KernelBufferSize).IsEqualTo(LimitValue.Of(int.MaxValue));
        await Assert.That(offOpts.SnapLength.IsOff).IsTrue();
        await Assert.That(offOpts.KernelBufferSize.IsOff).IsTrue();
        await Assert.That(offOpts.MaxFilterLength.IsOff).IsTrue();
        await Assert.That(offOpts.MaxInterfaces.IsOff).IsTrue();
    }

    /// <summary>Verifies out-of-range options and limits throw <see cref="ArgumentOutOfRangeException"/> or
    /// <see cref="ArgumentNullException"/>.</summary>
    [Test]
    public async Task LiveSourceOptionsRejectOutOfRangeValues()
    {
        await Assert.That(() => new LiveSourceOptions { ReadTimeout = TimeSpan.Zero })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { ReadTimeout = TimeSpan.FromSeconds(61) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxFrames = -1 }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxDuration = TimeSpan.Zero })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxDuration = TimeSpan.FromMilliseconds(-5) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { FrameSlabSize = 512 }).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { SnapLength = LimitValue.Of(63) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { SnapLength = LimitValue.Of((16L << 20) + 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { KernelBufferSize = LimitValue.Of((1L << 20) - 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { KernelBufferSize = LimitValue.Of((long)int.MaxValue + 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxFilterLength = LimitValue.Of(63) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxFilterLength = LimitValue.Of((1L << 20) + 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxInterfaces = LimitValue.Of(0) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { MaxInterfaces = LimitValue.Of(65_537) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new LiveSourceOptions { LiveLimits = null! }).Throws<ArgumentNullException>();
    }

    /// <summary>Verifies <see cref="LiveSourceOptions.LiveLimits"/> supplies unset limits while explicit values
    /// win.</summary>
    [Test]
    public async Task LiveLimitsHolderSuppliesUnsetValuesWhileExplicitOverridesWin()
    {
        using SettingsManager manager = new();
        SettingsRegistrar registrar = new(manager);
        foreach (LimitDefinition definition in LiveLimits.All)
        {
            registrar.RegisterLimit(definition);
        }

        Setting snap = manager.GetSetting("live.snapLength")!;
        _ = SettingValueText.TryParse(snap, "4 KiB", out SettingValue snapVal, out _);
        snap.SetPendingValue(snapVal);

        Setting filter = manager.GetSetting("live.maxFilterLength")!;
        _ = SettingValueText.TryParse(filter, "512 B", out SettingValue filterVal, out _);
        filter.SetPendingValue(filterVal);
        _ = manager.ApplyChanges();

        ReadOnlySettingsManagerView view = manager.ReadOnly;
        LiveSourceOptions opts = new()
        {
            LiveLimits = def => view.GetLiveLimit(def.Key),
            SnapLength = LimitValue.Of(1_518),
        };

        await Assert.That(opts.SnapLength).IsEqualTo(LimitValue.Of(1_518));
        await Assert.That(opts.MaxFilterLength).IsEqualTo(LimitValue.Of(512));
        await Assert.That(opts.KernelBufferSize).IsEqualTo(LiveLimits.KernelBufferSize.DefaultValue);
    }

    #endregion
}
