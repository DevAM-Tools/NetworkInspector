// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Texts;

/// <summary>A text that follows the language: a member of a text set, or a fixed text. Immutable;
/// thread-safe.</summary>
/// <seealso cref="TextRegistry"/>
public sealed class LocalText
{
    /// <summary>Resolves the text for a registry and a language code.</summary>
    private readonly Func<TextRegistry, string, string> _Resolve;

    /// <summary>Creates a text from its resolver.</summary>
    /// <param name="resolve">The resolver.</param>
    private LocalText(Func<TextRegistry, string, string> resolve) => _Resolve = resolve;

    /// <summary>A text that is one member of the text set <typeparamref name="TTexts"/>.</summary>
    /// <typeparam name="TTexts">The English text set.</typeparam>
    /// <param name="select">Picks the member, for example <c>static t =&gt; t.CounterTitle</c>.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="select"/> is null.</exception>
    /// <remarks>Perf: one closure per declaration, not per resolve. A selector that throws is a programming error and
    /// propagates.</remarks>
    public static LocalText Of<TTexts>(Func<TTexts, string> select)
        where TTexts : TextSet
    {
        ArgumentNullException.ThrowIfNull(select);
        return new LocalText((registry, code) => select(registry.Get<TTexts>(code)));
    }

    /// <summary>A text that is the same in every language (a name, a number).</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static LocalText Fixed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new LocalText((_, _) => text);
    }

    /// <summary>The text in a language; the English text when the language has no translation of the set.</summary>
    /// <param name="texts">The registry.</param>
    /// <param name="languageCode">The language code.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public string Resolve(TextRegistry texts, string languageCode)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(languageCode);
        return _Resolve(texts, languageCode);
    }
}
