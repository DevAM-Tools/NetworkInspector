// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Filter.Tests;

/// <summary>Registered filter limits apply when a new expression is compiled.</summary>
internal sealed class FilterLimitsTests
{
    [Test]
    public async Task DefinitionsHaveUniqueKeysAndFiniteDefaults()
    {
        await Assert.That(LimitCatalog.Check(FilterLimits.All)).IsEmpty();
        await Assert.That(FilterLimits.MaxExpressionLength.DefaultValue.Value).IsEqualTo(65_536L);
        await Assert.That(FilterLimits.Nesting.DefaultValue.Value).IsEqualTo(64L);
        await Assert.That(FilterLimits.Terms.DefaultValue.Value).IsEqualTo(1024L);
        await Assert.That(FilterLimits.RegexTimeout.DefaultValue.Value).IsEqualTo(1000L);
    }

    [Test]
    public async Task StacklessInputLimitPrecedesParsingWhitespaceAndNameCallbacks()
    {
        string accepted = "true".PadRight(65_536);
        await Assert.That(Filter.TryParse(accepted)).IsTrue();
        await Assert.That(Filter.GetCompletions(accepted, 2, null).Error).IsNull();

        int callbacks = 0;
        FilterCompileOptions options = new() { OnFieldNameSpan = (_, _, _, _) => callbacks++ };
        string excess = "udp".PadRight(65_537);
        await Assert.That(Filter.TryParse(excess, options, out FilterError? error)).IsFalse();
        await Assert.That(callbacks).IsEqualTo(0);
        await Assert.That(error!.Position).IsEqualTo(65_536);
        await Assert.That(error.Length).IsEqualTo(1);
        await Assert.That(error.Message).Contains("65537 UTF-16 code units");
        string spaces = new(' ', excess.Length);
        await Assert.That(Filter.Compile(spaces).Error.Kind).IsEqualTo(FilterErrorKind.InvalidValue);
        FilterCompletions completions = Filter.GetCompletions(excess, 2, null);
        await Assert.That(completions.Error?.Message).IsEqualTo(error.Message);
        await Assert.That(completions.Items).IsEmpty();
        await Assert.That(completions.Prefix).IsEqualTo(string.Empty);
        await Assert.That(completions.ReplaceStart).IsEqualTo(2);
        await Assert.That(completions.ReplaceLength).IsEqualTo(0);
    }

    [Test]
    public async Task ProfileLengthAppliesToTheWholeEditorBufferAndBothCompilers()
    {
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        _ = FilterLimits.Register(manager);
        using Stack stack = builder.Build();
        Setting setting = manager.GetSetting(FilterLimits.MaxExpressionLength.Key)!;
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Of(4)));
        setting.Apply();
        const string boundary = "true";
        await Assert.That(Filter.Compile(boundary, stack).IsSuccess).IsTrue();
        await Assert.That(Filter.Compile(boundary, stack, FilterObserverOptions.Default).IsSuccess).IsTrue();
        await Assert.That(Filter.GetCompletions(boundary, 0, stack).Error).IsNull();
        const string excess = "     ";
        FilterError error = Filter.Compile(excess, stack).Error;
        await Assert.That(error.Message).Contains("--set filter.maxExpressionLength");
        await Assert.That(Filter.Compile(excess, stack, FilterObserverOptions.Default).Error.Message).IsEqualTo(error
            .Message);
        await Assert.That(Filter.GetCompletions(excess, 0, stack).Error?.Message).IsEqualTo(error.Message);
        // Three Unicode scalar values, five UTF-16 code units.
        await Assert.That(Filter.GetCompletions("😀😀a", 0, stack).Error?.Message).IsEqualTo(error.Message);
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Off));
        setting.Apply();
        string large = "true".PadRight(65_537);
        await Assert.That(Filter.Compile(large, stack).IsSuccess).IsTrue();
        await Assert.That(Filter.Compile(large, stack, FilterObserverOptions.Default).IsSuccess).IsTrue();
        await Assert.That(Filter.GetCompletions(large, 0, stack).Error).IsNull();
    }

    [Test]
    [Arguments("filter.terms", "true && true", "true && true && true")]
    [Arguments("filter.nesting", "((true))", "(((true)))")]
    public async Task BothCompilersReadBoundaryAndOff(string key, string allowed, string excess)
    {
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        _ = FilterLimits.Register(manager);
        using Stack stack = builder.Build();
        Setting setting = manager.GetSetting(key)!;
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Of(2)));
        setting.Apply();
        await Assert.That(Filter.Compile(allowed, stack).IsSuccess).IsTrue();
        await Assert.That(Filter.Compile(allowed, stack, FilterObserverOptions.Default).IsSuccess).IsTrue();
        FilterError treeError = Filter.Compile(excess, stack).Error;
        FilterError observerError = Filter.Compile(excess, stack, FilterObserverOptions.Default).Error;
        await Assert.That(treeError.Message).Contains("--set " + key);
        await Assert.That(treeError.Position).IsGreaterThan(0);
        await Assert.That(observerError.Message).IsEqualTo(treeError.Message);
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Off));
        setting.Apply();
        await Assert.That(Filter.Compile(excess, stack).IsSuccess).IsTrue();
        await Assert.That(Filter.Compile(excess, stack, FilterObserverOptions.Default).IsSuccess).IsTrue();
    }

    [Test]
    public async Task RegexTimeoutTracksTheRegisteredProfile()
    {
        using SettingsManager manager = new();
        StackBuilder builder = new(manager, new FrameInterfaceRegistry());
        _ = FilterLimits.Register(manager);
        using Stack stack = builder.Build();
        Setting setting = manager.GetSetting(FilterLimits.RegexTimeout.Key)!;
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Of(1)));
        setting.Apply();
        await Assert.That(FilterLimits.MatchTimeout(stack)).IsEqualTo(TimeSpan.FromMilliseconds(1));
        bool accepted = setting.TrySetPendingValue(SettingValue.Limit(LimitValue.Of(int.MaxValue)), out _);
        await Assert.That(accepted).IsFalse();
        setting.SetPendingValue(SettingValue.Limit(LimitValue.Off));
        setting.Apply();
        await Assert.That(FilterLimits.MatchTimeout(stack)).IsEqualTo(System.Text.RegularExpressions.Regex
            .InfiniteMatchTimeout);
    }
}
