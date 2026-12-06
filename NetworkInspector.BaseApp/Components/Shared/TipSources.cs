// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>Tooltip texts computed when a tooltip shows; one per window, used on the circuit dispatcher.</summary>
/// <remarks>A view registers a function and puts the returned <see cref="TipSource.Key"/> into the element's
/// <c>data-tip-source</c>; when the tooltip of that element shows, <c>shell.js</c> asks the window through
/// <see cref="ShellCallbacks.TipText"/> and shows the answer as text. Nothing is computed before that moment, so the
/// text tells the
/// state at the moment of hovering. Scoped (one per circuit). Not thread-safe by design: register, dispose, and resolve
/// on the
/// circuit's dispatcher (component lifecycle methods and the interop callbacks run there).
/// <para>A function is application or plugin code: <see cref="Resolve"/> catches what it throws, shows no tooltip, and
/// writes one
/// Error per registration that names the owner, so a broken owner never breaks hovering.
/// Sync: README § Shell (Tooltips).
/// </para></remarks>
/// <example><code>
/// [Inject] private TipSources _Tips { get; set; } = null!;
/// private TipSource _Tip = null!;
/// protected override void OnInitialized() =&gt; _Tip = _Tips.Register(() =&gt; Invariant($"Counter
/// {_Counter.Read()}"), "Sample");
/// public void Dispose() =&gt; _Tip.Dispose();
/// // markup: &lt;span data-tip-source="@_Tip.Key"&gt;Counter&lt;/span&gt;
/// </code></example>
/// <seealso cref="TipSource"/>
/// <seealso cref="TooltipBound"/>
public sealed class TipSources
{
    #region Registrations

    /// <summary>Where a failing function is reported.</summary>
    private readonly IMessageSink _Messages;

    /// <summary>The live registrations by key.</summary>
    private readonly Dictionary<string, TipSource> _Sources = new(StringComparer.Ordinal);

    /// <summary>The number of the last key handed out; keys are never reused within a window.</summary>
    private long _Last;

    /// <summary>Creates the sources of one window.</summary>
    /// <param name="messages">Where a failing function is reported (the composition's messages).</param>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    internal TipSources(IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        _Messages = messages;
    }

    /// <summary>Registers a function that computes a tooltip text when the tooltip shows.</summary>
    /// <param name="text">Computes the text; null or empty shows no tooltip. Runs on the circuit's dispatcher each time
    /// the tooltip
    /// of an element with the key shows; keep it short (it delays only that tooltip).</param>
    /// <param name="owner">Who owns the function, as people read it (the application's or a plugin's UI name); named in
    /// the Error
    /// when the function throws.</param>
    /// <returns>The registration: put its <see cref="TipSource.Key"/> into <c>data-tip-source</c>; dispose it with the
    /// component
    /// that renders the element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="owner"/> is null, empty, or white space.</exception>
    public TipSource Register(Func<string?> text, string owner)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);

        // Keys are t1, t2, …: a long never wraps in a window's life, and the counter needs no Interlocked on one
        // dispatcher.
        _Last++;
        TipSource source = new(this, Invariant($"t{_Last}"), text, owner);
        _Sources.Add(source.Key, source);
        return source;
    }

    /// <summary>Ends a registration; a key that is not live is ignored (a second dispose).</summary>
    /// <param name="source">The registration.</param>
    internal void Remove(TipSource source) => _Sources.Remove(source.Key);

    #endregion

    #region Lookup

    /// <summary>The text of the registration with <paramref name="key"/>, computed now.</summary>
    /// <param name="key">The key from the browser; untrusted.</param>
    /// <returns>The text, cut after <see cref="TooltipBound.Characters"/> + 1 characters; null for an unknown key, a
    /// function that
    /// answered null or empty, or a function that threw.</returns>
    /// <remarks>Side effect: the first failure of a registration writes one Error (source <c>Shell</c>,
    /// <c>Tooltip of {owner} failed: {message}</c>); later failures of the same registration write none.
    /// Perf: the answer crosses to the browser, which shows at most <see cref="TooltipBound.Characters"/> characters;
    /// one more
    /// keeps the note that the text goes on, so a long answer costs no more than that on the wire.</remarks>
    internal string? Resolve(string key)
    {
        if (!_Sources.TryGetValue(key, out TipSource? source))
        {
            return null;
        }

        string? text;
        try
        {
            text = source.Text();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Catch everything else: the function is owner code at the boundary of the tooltip layer; the tooltip shows
            // nothing
            // and one Error names the owner. Rejected: rethrowing, which would end the window's interop call with an
            // error.
            if (!source.Failed)
            {
                source.Failed = true;
                _Messages.Emit(MessageType.Error, "Shell",
                    Invariant($"Tooltip of {source.Owner} failed: {ContributionBoundary.SafeMessage(exception)}"), exception);
            }

            return null;
        }

        return Clip(text);
    }

    /// <summary>Cuts a tooltip text after <see cref="TooltipBound.Characters"/> + 1 characters (the browser shows at
    /// most
    /// <see cref="TooltipBound.Characters"/> and the note) without splitting a UTF-16 surrogate pair; null or empty
    /// becomes null.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text to send, or null for no tooltip.</returns>
    internal static string? Clip(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return TextClip.Prefix(text, TooltipBound.Characters + 1);
    }

    #endregion
}

/// <summary>A registered source; put <see cref="Key"/> into <c>data-tip-source</c>; dispose with the element's
/// component.</summary>
/// <remarks>Not thread-safe by design: dispose it on the circuit's dispatcher, like the component that owns
/// it.</remarks>
/// <seealso cref="TipSources"/>
public sealed class TipSource : IDisposable
{
    /// <summary>The window's sources this one belongs to.</summary>
    private readonly TipSources _Owner;

    /// <summary>Creates a registration; only <see cref="TipSources.Register"/> does.</summary>
    /// <param name="owner">The window's sources.</param>
    /// <param name="key">The key.</param>
    /// <param name="text">The function.</param>
    /// <param name="ownerName">Who owns the function.</param>
    internal TipSource(TipSources owner, string key, Func<string?> text, string ownerName)
    {
        _Owner = owner;
        Key = key;
        Text = text;
        Owner = ownerName;
    }

    /// <summary>The key for <c>data-tip-source</c>: <c>t</c> and a number, unique in the window.</summary>
    public string Key { get; }

    /// <summary>The function that computes the text.</summary>
    internal Func<string?> Text { get; }

    /// <summary>Who owns the function, as named in an Error.</summary>
    internal string Owner { get; }

    /// <summary>Whether the function threw once already (its Error is written).</summary>
    internal bool Failed { get; set; }

    /// <summary>Ends the registration: its key answers no tooltip from now on. A second call does nothing.</summary>
    public void Dispose() => _Owner.Remove(this);
}
