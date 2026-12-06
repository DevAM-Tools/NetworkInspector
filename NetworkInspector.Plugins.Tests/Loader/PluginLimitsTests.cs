// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>The four plugin limits: catalog health, defaults and ranges, off, registration, and the timeout
/// conversion.</summary>
internal sealed class PluginLimitsTests
{
    #region Catalog

    [Test]
    public async Task CatalogHasNoProblems() => await Assert.That(LimitCatalog.Check(PluginLimits.All)).IsEmpty();

    [Test]
    public async Task RegisterTwiceRegistersOnce()
    {
        using SettingsManager manager = new();

        PluginLimits.Register(manager);
        int count = manager.SettingCount;
        PluginLimits.Register(manager);

        await Assert.That(manager.SettingCount).IsEqualTo(count);
        foreach (LimitDefinition definition in PluginLimits.All)
        {
            await Assert.That(manager.GetSetting(definition.Key)).IsNotNull();
        }
    }

    #endregion

    #region Values

    [Test]
    [Arguments("plugins.metadataSize", 4L * 1024 * 1024, 64L * 1024)]
    [Arguments("plugins.callTimeout", 120_000L, 1_000L)]
    [Arguments("plugins.startTimeout", 120_000L, 1_000L)]
    [Arguments("plugins.stopTimeout", 60_000L, 1_000L)]
    [Arguments("plugins.abandonedCalls", 8L, 1L)]
    public async Task EachLimitHasItsDefaultMinimumAndOff(string key, long defaultValue, long minimum)
    {
        LimitDefinition definition = PluginLimits.All.Single(limit => limit.Key == key);

        await Assert.That(definition.Default).IsEqualTo(defaultValue);
        await Assert.That(definition.Minimum).IsEqualTo(minimum);
        await Assert.That(definition.TryValidate(LimitValue.Of(minimum), out _)).IsTrue();
        await Assert.That(definition.TryValidate(LimitValue.Of(minimum - 1), out string? problem)).IsFalse();
        await Assert.That(problem!).Contains(key);
        await Assert.That(definition.TryValidate(LimitValue.Off, out _)).IsTrue();
    }

    #endregion

    #region Timeouts

    [Test]
    public async Task TimeoutOfOffIsInfinite()
    {
        LimitWriter writer = new(PluginLimits.StartTimeout);
        _ = writer.TrySet(LimitValue.Off, out _);

        await Assert.That(PluginLimits.TimeoutOf(writer.Limit)).IsEqualTo(Timeout.InfiniteTimeSpan);
    }

    [Test]
    public async Task TimeoutOfReturnsMilliseconds()
    {
        LimitWriter writer = new(PluginLimits.StopTimeout);

        await Assert.That(PluginLimits.TimeoutOf(writer.Limit)).IsEqualTo(TimeSpan.FromSeconds(60));
        _ = writer.TrySet(LimitValue.Of(1_500), out _);
        await Assert.That(PluginLimits.TimeoutOf(writer.Limit)).IsEqualTo(TimeSpan.FromMilliseconds(1_500));
    }

    #endregion
}
