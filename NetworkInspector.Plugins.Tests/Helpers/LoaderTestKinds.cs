// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>
/// Builder of the test kinds: records whether it was committed or discarded, and throws on demand. Single-threaded by
/// the
/// loader's contract; the flags are read by the test after the load.
/// </summary>
public abstract class TestStageBuilder : IPluginBuilderStage
{
    /// <summary>Whether <see cref="Commit"/> ran to its end.</summary>
    public bool Committed { get; private set; }

    /// <summary>Whether <see cref="Discard"/> was called.</summary>
    public bool Discarded { get; private set; }

    /// <summary>Makes <see cref="Commit"/> throw.</summary>
    public bool ThrowOnCommit { get; set; }

    /// <summary>Makes <see cref="Discard"/> throw (after it set <see cref="Discarded"/>).</summary>
    public bool ThrowOnDiscard { get; set; }

    /// <inheritdoc/>
    public void Commit()
    {
        if (ThrowOnCommit)
        {
            throw new InvalidOperationException("commit boom");
        }

        Committed = true;
    }

    /// <inheritdoc/>
    public void Discard()
    {
        Discarded = true;
        if (ThrowOnDiscard)
        {
            throw new InvalidOperationException("discard boom");
        }
    }
}

/// <summary>Builder of the kind <c>alpha</c>.</summary>
public sealed class AlphaBuilder : TestStageBuilder;

/// <summary>Builder of the kind <c>beta</c>.</summary>
public sealed class BetaBuilder : TestStageBuilder;

/// <summary>Contract of the kind <c>alpha</c>.</summary>
public interface IAlphaPlugin : IPluginModule<AlphaBuilder>;

/// <summary>Contract of the kind <c>beta</c>.</summary>
public interface IBetaPlugin : IPluginModule<BetaBuilder>;

/// <summary>A built-in of both test kinds; configures each without doing anything.</summary>
[PluginEntry("Test.TwoKinds", "Two kinds", "")]
public sealed class TwoKindsPlugin : IAlphaPlugin, IBetaPlugin
{
    /// <inheritdoc/>
    void IPluginModule<AlphaBuilder>.Configure(AlphaBuilder builder)
    {
    }

    /// <inheritdoc/>
    void IPluginModule<BetaBuilder>.Configure(BetaBuilder builder)
    {
    }
}

/// <summary>A built-in of the kind <c>alpha</c> whose configure throws.</summary>
[PluginEntry("Test.AlphaThrows", "Alpha throws", "")]
public sealed class AlphaThrowsPlugin : IAlphaPlugin
{
    /// <inheritdoc/>
    public void Configure(AlphaBuilder builder) => throw new InvalidOperationException("configure boom");
}

/// <summary>A built-in of the kind <c>networkinspector</c> whose constructor busy-waits one second (no sleep, no clock
/// fake).</summary>
[PluginEntry("Test.SlowConstructor", "Slow constructor", "")]
public sealed class SlowConstructorPlugin : IPlugin
{
    /// <summary>Waits one second of wall-clock time.</summary>
    public SlowConstructorPlugin()
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        while (System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromMilliseconds(1000))
        {
        }
    }

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}

/// <summary>A built-in without <see cref="PluginEntryAttribute"/>, for the option checks.</summary>
public sealed class NoEntryBuiltIn : IPlugin
{
    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}

/// <summary>A built-in without a public parameterless constructor, for the option checks.</summary>
[PluginEntry("Test.NoConstructor", "No constructor", "")]
public sealed class NoConstructorBuiltIn : IPlugin
{
    /// <summary>Creates the plugin; the required argument is what makes the type unusable as a built-in.</summary>
    /// <param name="value">Any value that is not negative.</param>
    public NoConstructorBuiltIn(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
    }

    /// <inheritdoc/>
    public void Configure(IPluginBuilder builder)
    {
    }
}

/// <summary>Creates the test kinds and keeps the builders they made, in creation order. Not thread-safe; one per
/// test.</summary>
internal sealed class LoaderTestKinds
{
    /// <summary>The builders created so far.</summary>
    internal List<TestStageBuilder> Builders { get; } = [];

    /// <summary>The kind <c>alpha</c>.</summary>
    /// <param name="configure">Changes each new builder before it is handed out.</param>
    /// <returns>The kind.</returns>
    internal PluginKind Alpha(Action<AlphaBuilder>? configure = null) =>
        new PluginKind<IAlphaPlugin, AlphaBuilder>("alpha", (_, _) =>
        {
            AlphaBuilder builder = new();
            configure?.Invoke(builder);
            Builders.Add(builder);
            return builder;
        });

    /// <summary>The kind <c>beta</c>.</summary>
    /// <param name="configure">Changes each new builder before it is handed out.</param>
    /// <returns>The kind.</returns>
    internal PluginKind Beta(Action<BetaBuilder>? configure = null) =>
        new PluginKind<IBetaPlugin, BetaBuilder>("beta", (_, _) =>
        {
            BetaBuilder builder = new();
            configure?.Invoke(builder);
            Builders.Add(builder);
            return builder;
        });

    /// <summary>A kind <c>alpha</c> whose factory throws.</summary>
    /// <returns>The kind.</returns>
    internal static PluginKind ThrowingAlpha() =>
        new PluginKind<IAlphaPlugin, AlphaBuilder>("alpha", static (_, _) => throw new InvalidOperationException("factory boom"));
}
