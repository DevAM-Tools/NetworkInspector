// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Sources.Tests.Cached;

/// <summary>
/// Unit tests for <see cref="SourcesLimits.Cache"/> and <see cref="CachedFrameSourceOptions"/> validation and binding.
/// Thread-safety: stateless test fixture.
/// </summary>
internal sealed class CacheLimitsTests
{
    #region Limit catalog tests

    /// <summary>Verifies that <see cref="SourcesLimits.Cache"/> contains unique keys and valid definitions with all
    /// texts.</summary>
    [Test]
    public async Task SourcesLimitsCacheCatalogIsValidAndUnique()
    {
        IReadOnlyList<LimitCatalogProblem> problems = LimitCatalog.Check(SourcesLimits.Cache);

        await Assert.That(problems).IsEmpty();
        await Assert.That(SourcesLimits.Cache.Count).IsEqualTo(2);
        await Assert.That(CachedFrameSource.MemoryBudgetLimit.Key).IsEqualTo("cache.memoryBudget");
        await Assert.That(CachedFrameSource.MemoryBudgetLimit.DefaultValue).IsEqualTo(LimitValue.Of(256L << 20));
        await Assert.That(CachedFrameSource.MemoryBudgetLimit.AllowOff).IsTrue();
        await Assert.That(CachedFrameSource.MaxSpillSizeLimit.Key).IsEqualTo("cache.maxSpillSize");
        await Assert.That(CachedFrameSource.MaxSpillSizeLimit.DefaultValue).IsEqualTo(LimitValue.Of(64L << 30));
        await Assert.That(CachedFrameSource.MaxSpillSizeLimit.AllowOff).IsTrue();
    }

    #endregion

    #region Options validation tests

    /// <summary>Verifies default values on a newly constructed <see cref="CachedFrameSourceOptions"/>.</summary>
    [Test]
    public async Task DefaultOptionsMatchDocumentedDefaults()
    {
        CachedFrameSourceOptions options = new();

        await Assert.That(options.AllowRandomAccessInner).IsFalse();
        await Assert.That(options.EnableDiskSpill).IsFalse();
        await Assert.That(options.SpillDirectory).IsNull();
        await Assert.That(options.SpillBlockSize).IsEqualTo(CachedFrameSourceOptions.DefaultSpillBlockSize);
        await Assert.That(options.MemoryBudget).IsEqualTo(CachedFrameSource.MemoryBudgetLimit.DefaultValue);
        await Assert.That(options.MaxSpillSize).IsEqualTo(CachedFrameSource.MaxSpillSizeLimit.DefaultValue);
    }

    /// <summary>Verifies that boundary values and <see cref="LimitValue.Off"/> are accepted for limits and block
    /// size.</summary>
    [Test]
    public async Task ValidBoundaryValuesAndOffAreAccepted()
    {
        string folder = TestRunTemp.CreateFolder("cache-opts").FullName;
        CachedFrameSourceOptions minOptions = new()
        {
            EnableDiskSpill = true,
            AllowRandomAccessInner = true,
            SpillDirectory = folder,
            SpillBlockSize = CachedFrameSourceOptions.MinSpillBlockSize,
            MemoryBudget = LimitValue.Of(1L << 20),
            MaxSpillSize = LimitValue.Of(16L << 20),
        };
        CachedFrameSourceOptions maxOptions = new()
        {
            SpillBlockSize = CachedFrameSourceOptions.MaxSpillBlockSize,
            MemoryBudget = LimitValue.Of(64L << 30),
            MaxSpillSize = LimitValue.Of(16L << 40),
        };
        CachedFrameSourceOptions offOptions = new()
        {
            MemoryBudget = LimitValue.Off,
            MaxSpillSize = LimitValue.Off,
        };

        await Assert.That(minOptions.SpillDirectory).IsEqualTo(Path.GetFullPath(folder));
        await Assert.That(minOptions.SpillBlockSize).IsEqualTo(16_384);
        await Assert.That(minOptions.MemoryBudget).IsEqualTo(LimitValue.Of(1L << 20));
        await Assert.That(minOptions.MaxSpillSize).IsEqualTo(LimitValue.Of(16L << 20));
        await Assert.That(maxOptions.SpillBlockSize).IsEqualTo(4 * 1024 * 1024);
        await Assert.That(maxOptions.MemoryBudget).IsEqualTo(LimitValue.Of(64L << 30));
        await Assert.That(maxOptions.MaxSpillSize).IsEqualTo(LimitValue.Of(16L << 40));
        await Assert.That(offOptions.MemoryBudget.IsOff).IsTrue();
        await Assert.That(offOptions.MaxSpillSize.IsOff).IsTrue();
    }

    /// <summary>Verifies that out-of-range block sizes and limits throw
    /// <see cref="ArgumentOutOfRangeException"/>.</summary>
    [Test]
    public async Task OutOfRangeValuesThrowArgumentOutOfRangeException()
    {
        await Assert.That(() => new CachedFrameSourceOptions { SpillBlockSize = CachedFrameSourceOptions
            .MinSpillBlockSize - 1 })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new CachedFrameSourceOptions { SpillBlockSize = CachedFrameSourceOptions
            .MaxSpillBlockSize + 1 })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new CachedFrameSourceOptions { MemoryBudget = LimitValue.Of((1L << 20) - 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new CachedFrameSourceOptions { MemoryBudget = LimitValue.Of((64L << 30) + 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new CachedFrameSourceOptions { MaxSpillSize = LimitValue.Of((16L << 20) - 1) })
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new CachedFrameSourceOptions { MaxSpillSize = LimitValue.Of((16L << 40) + 1) })
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Verifies that invalid, control-character, or regular-file spill directory paths are rejected.</summary>
    [Test]
    public async Task InvalidSpillDirectoryPathsThrowArgumentException()
    {
        string folder = TestRunTemp.CreateFolder("cache-bad-dir").FullName;
        string existingFile = Path.Combine(folder, "regular.bin");
        await File.WriteAllBytesAsync(existingFile, [1, 2, 3]);

        await Assert.That(() => new CachedFrameSourceOptions { SpillDirectory = "" }).Throws<ArgumentException>();
        await Assert.That(() => new CachedFrameSourceOptions { SpillDirectory = "   " }).Throws<ArgumentException>();
        await Assert.That(() => new CachedFrameSourceOptions { SpillDirectory = "bad\0path" }).Throws<ArgumentException>();
        await Assert.That(() => new CachedFrameSourceOptions { SpillDirectory = "bad\npath" }).Throws<ArgumentException>();
        await Assert.That(() => new CachedFrameSourceOptions { SpillDirectory = existingFile })
            .Throws<ArgumentException>();
        await Assert.That(() => new CachedFrameSourceOptions { LiveLimits = null! }).Throws<ArgumentNullException>();
    }

    /// <summary>Verifies that <see cref="CachedFrameSourceOptions.BindForSession"/> keeps explicit overrides and binds
    /// unset limits.</summary>
    [Test]
    public async Task BindForSessionPreservesExplicitOverridesAndBindsUnsetLimits()
    {
        using SettingsManager manager = new();
        SettingsRegistrar registrar = new(manager);
        registrar.RegisterLimit(CachedFrameSource.MemoryBudgetLimit);
        registrar.RegisterLimit(CachedFrameSource.MaxSpillSizeLimit);

        Setting memorySetting = manager.GetSetting("cache.memoryBudget")!;
        Setting maxSpillSetting = manager.GetSetting("cache.maxSpillSize")!;
        _ = SettingValueText.TryParse(memorySetting, "64 MiB", out SettingValue memVal, out _);
        _ = SettingValueText.TryParse(maxSpillSetting, "128 MiB", out SettingValue spillVal, out _);
        memorySetting.SetPendingValue(memVal);
        maxSpillSetting.SetPendingValue(spillVal);
        _ = manager.ApplyChanges();

        ReadOnlySettingsManagerView view = manager.ReadOnly;

        string folder = TestRunTemp.CreateFolder("cache-bind").FullName;
        CachedFrameSourceOptions baseOptions = new()
        {
            MemoryBudget = LimitValue.Of(2L << 20),
            SpillBlockSize = 32_768,
        };

        CachedFrameSourceOptions bound = CachedFrameSourceOptions.BindForSession(
            baseOptions,
            allowRandomAccessInner: true,
            enableDiskSpill: true,
            spillDirectory: folder,
            liveLimits: definition => view.GetLiveLimit(definition.Key));

        await Assert.That(bound.AllowRandomAccessInner).IsTrue();
        await Assert.That(bound.EnableDiskSpill).IsTrue();
        await Assert.That(bound.SpillDirectory).IsEqualTo(Path.GetFullPath(folder));
        await Assert.That(bound.SpillBlockSize).IsEqualTo(32_768);
        await Assert.That(bound.MemoryBudget).IsEqualTo(LimitValue.Of(2L << 20));
        await Assert.That(bound.MaxSpillSize).IsEqualTo(LimitValue.Of(128L << 20));

        CachedFrameSourceOptions unboundBase = CachedFrameSourceOptions.BindForSession(
            baseOptions: null,
            allowRandomAccessInner: false,
            enableDiskSpill: true,
            spillDirectory: null,
            liveLimits: definition => view.GetLiveLimit(definition.Key));

        await Assert.That(unboundBase.MemoryBudget).IsEqualTo(LimitValue.Of(64L << 20));
        await Assert.That(unboundBase.MaxSpillSize).IsEqualTo(LimitValue.Of(128L << 20));
        await Assert.That(() => CachedFrameSourceOptions.BindForSession(null, false, true, null, null!))
            .Throws<ArgumentNullException>();
    }

    #endregion
}
