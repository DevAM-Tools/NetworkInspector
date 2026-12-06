// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Status;

/// <summary>One line of what closing the application would end.</summary>
/// <param name="Group">The group, for example <c>Jobs</c>.</param>
/// <param name="Text">The sentence, for example <c>2 running jobs will be stopped.</c></param>
public sealed record CloseImpactLine(string Group, string Text);

/// <summary>
/// The providers of the lines <c>app.exit</c> and the close popup show: what closing would end. Base and application
/// providers run
/// inline, each in its own <c>try</c>; plugin providers run through the containment side by side, so a read waits at
/// most one
/// <c>plugins.callTimeout</c> in total.
/// </summary>
/// <remarks>Thread safety: providers are an immutable array replaced by compare-exchange; reads run without a lock. A
/// throwing
/// base or application provider gives one Error per provider and run.</remarks>
public sealed class CloseImpactRegistry
{
    #region State

    /// <summary>The providers in registration order.</summary>
    private Provider[] _Providers = [];

    /// <summary>The containment, once attached.</summary>
    private PluginContainment? _Containment;

    /// <summary>Where a throwing provider is reported.</summary>
    private IMessageSink? _Messages;

    /// <summary>Creates the empty registry of one builder.</summary>
    internal CloseImpactRegistry()
    {
    }

    #endregion

    #region Add

    /// <summary>Adds a provider of the application.</summary>
    /// <param name="lines">Returns the lines now; cheap and quick.</param>
    /// <param name="owner">Who adds it.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public void Add(Func<IReadOnlyList<CloseImpactLine>> lines, string owner)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        _Append(new Provider(lines, owner, null));
    }

    /// <summary>Adds a plugin's provider; it runs through the containment.</summary>
    /// <param name="lines">The plugin's provider.</param>
    /// <param name="owner">The plugin's UI name.</param>
    /// <param name="pluginName">The unique plugin name.</param>
    internal void Add(Func<IReadOnlyList<CloseImpactLine>> lines, string owner, string pluginName)
    {
        ArgumentNullException.ThrowIfNull(lines);
        _Append(new Provider(lines, owner, pluginName));
    }

    /// <summary>Attaches the containment and the hub once, in the composition.</summary>
    /// <param name="containment">The containment.</param>
    /// <param name="messages">The hub.</param>
    internal void Attach(PluginContainment containment, IMessageSink messages)
    {
        _Messages = messages;
        Volatile.Write(ref _Containment, containment);
    }

    /// <summary>Appends a provider by compare-exchange.</summary>
    /// <param name="provider">The provider.</param>
    private void _Append(Provider provider)
    {
        while (true)
        {
            Provider[] current = Volatile.Read(ref _Providers);
            Provider[] next = [.. current, provider];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Providers, next, current), current))
            {
                return;
            }
        }
    }

    #endregion

    #region Read

    /// <summary>Reads every provider. A provider that threw, timed out, or belongs to a disabled plugin is left out;
    /// the first
    /// fault of a provider gives one Error, a timeout also counts as a fault of its plugin.</summary>
    /// <returns>The lines of all providers that answered, in registration order.</returns>
    public async ValueTask<IReadOnlyList<CloseImpactLine>> ReadAsync()
    {
        Provider[] providers = Volatile.Read(ref _Providers);
        PluginContainment? containment = Volatile.Read(ref _Containment);

        // Plugin providers start first and side by side; the inline providers run meanwhile.
        Task<PluginCallResult<IReadOnlyList<CloseImpactLine>>>?[] calls =
            new Task<PluginCallResult<IReadOnlyList<CloseImpactLine>>>?[providers.Length];
        for (int index = 0; index < providers.Length; index++)
        {
            Provider provider = providers[index];
            if (provider.PluginName is { } plugin && containment is not null && !containment.IsDisabled(plugin, out _))
            {
                calls[index] = containment.RunAsync(plugin, "close impact", provider.Lines).AsTask();
            }
        }

        List<CloseImpactLine> lines = [];
        for (int index = 0; index < providers.Length; index++)
        {
            Provider provider = providers[index];
            if (calls[index] is { } call)
            {
                PluginCallResult<IReadOnlyList<CloseImpactLine>> result = await call.ConfigureAwait(false);
                if (result.Succeeded && result.Value is { } pluginLines)
                {
                    lines.AddRange(pluginLines);
                }

                continue;
            }

            if (provider.PluginName is not null)
            {
                // A plugin provider without containment (never attached) or of a disabled plugin: left out.
                continue;
            }

            lines.AddRange(_ReadInline(provider));
        }

        return lines;
    }

    /// <summary>Reads a base or application provider in its own try.</summary>
    /// <param name="provider">The provider.</param>
    /// <returns>Its lines, or none when it threw.</returns>
    private IReadOnlyList<CloseImpactLine> _ReadInline(Provider provider)
    {
        try
        {
            return provider.Lines();
        }
        catch (Exception exception)
        {
            // Catch everything: one provider must not hide the others; one Error per provider and run.
            if (Interlocked.Exchange(ref provider.Reported, 1) == 0)
            {
                _Messages?.Emit(MessageType.Error, provider.Owner, Invariant($"A close-impact provider failed: {SafeExceptionText.Message(exception)}"),
                    exception);
            }

            return [];
        }
    }

    /// <summary>One provider.</summary>
    /// <param name="lines">The provider.</param>
    /// <param name="owner">Its owner.</param>
    /// <param name="pluginName">The unique plugin name, or null.</param>
    private sealed class Provider(Func<IReadOnlyList<CloseImpactLine>> lines, string owner, string? pluginName)
    {
        /// <summary>1 after its first fault was reported.</summary>
        internal int Reported;

        /// <summary>The provider.</summary>
        internal Func<IReadOnlyList<CloseImpactLine>> Lines { get; } = lines;

        /// <summary>Its owner.</summary>
        internal string Owner { get; } = owner;

        /// <summary>The unique plugin name, or null.</summary>
        internal string? PluginName { get; } = pluginName;
    }

    #endregion
}
