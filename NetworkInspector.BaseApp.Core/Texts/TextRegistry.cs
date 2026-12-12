// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Texts;

/// <summary>
/// The text sets of the application and its plugins, their translations, and the languages. A text is read with
/// <see cref="Get{TTexts}"/>: the translation of the language, else the English set. A second set or translation of
/// another
/// owner never replaces the first; it is reported as one Error and ignored.
/// </summary>
/// <remarks>Thread safety: writes run under one <see cref="Lock"/> and publish a rebuilt
/// <see cref="FrozenDictionary{TKey, TValue}"/>
/// with a Volatile write; <see cref="Get{TTexts}"/> is a lock-free lookup without allocation. Errors are emitted after
/// the
/// lock.</remarks>
/// <seealso cref="TextSet"/>
/// <seealso cref="LocalText"/>
public sealed class TextRegistry
{
    #region State

    /// <summary>The language slot of an English set (no language code is empty).</summary>
    private const string _English = "";

    /// <summary>The source of the registry's Error messages.</summary>
    private const string _Source = "texts";

    /// <summary>Guards the write state.</summary>
    private readonly Lock _Lock = new();

    /// <summary>Every set and translation with its owner; written under the lock.</summary>
    private readonly Dictionary<TextKey, (TextSet Texts, string Owner)> _Entries = [];

    /// <summary>The languages in the order they were added; written under the lock.</summary>
    private readonly List<TextLanguage> _LanguageList = [];

    /// <summary>The published lookup of <see cref="Get{TTexts}"/>.</summary>
    private FrozenDictionary<TextKey, TextSet> _Published = FrozenDictionary<TextKey, TextSet>.Empty;

    /// <summary>The published language list.</summary>
    private IReadOnlyList<TextLanguage> _Languages = [];

    /// <summary>Where problems are reported; <see langword="null"/> until <see cref="AttachMessages"/>.</summary>
    private IMessageSink? _Messages;

    /// <summary>Problems found before <see cref="AttachMessages"/>; emitted at attach.</summary>
    private List<string>? _Pending = [];

    /// <summary>Creates a registry with English (<c>en</c>, English) and German (<c>de</c>, Deutsch).</summary>
    internal TextRegistry()
    {
        AddLanguage(new TextLanguage("en", "English"));
        AddLanguage(new TextLanguage("de", "Deutsch"));
    }

    /// <summary>The languages in the order they were added.</summary>
    public IReadOnlyList<TextLanguage> Languages => Volatile.Read(ref _Languages);

    #endregion

    #region Registration

    /// <summary>Gives the registry the message hub after build; problems found earlier are emitted then, one Error
    /// each.</summary>
    /// <param name="messages">The message sink.</param>
    /// <exception cref="ArgumentNullException"><paramref name="messages"/> is null.</exception>
    internal void AttachMessages(IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        List<string>? pending;
        lock (_Lock)
        {
            _Messages = messages;
            pending = _Pending;
            _Pending = null;
        }

        foreach (string problem in pending ?? [])
        {
            messages.Emit(MessageType.Error, _Source, problem);
        }
    }

    /// <summary>Adds a language.</summary>
    /// <param name="language">The language; its code is two or three lower-case letters, optionally <c>-</c> and two
    /// upper-case letters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="language"/> or a member is null.</exception>
    /// <exception cref="ArgumentException">The code breaks the rule, the native name is empty, or the code exists
    /// already.</exception>
    public void AddLanguage(TextLanguage language)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(language.Code);
        ArgumentException.ThrowIfNullOrWhiteSpace(language.NativeName);
        if (!_IsLanguageCode(language.Code))
        {
            throw new ArgumentException(Invariant($"The language code '{language.Code}' is not two or three lower-case letters, optionally followed by '-' and two upper-case letters."), nameof(language));
        }

        lock (_Lock)
        {
            foreach (TextLanguage existing in _LanguageList)
            {
                if (string.Equals(existing.Code, language.Code, StringComparison.Ordinal))
                {
                    throw new ArgumentException(Invariant($"The language {language.Code} was added already."), nameof(language));
                }
            }

            _LanguageList.Add(language);
            Volatile.Write(ref _Languages, Array.AsReadOnly(_LanguageList.ToArray()));
        }
    }

    /// <summary>Adds the English texts of a set. A second set of the same type is reported as one Error and
    /// ignored.</summary>
    /// <typeparam name="TTexts">The text set type.</typeparam>
    /// <param name="english">The English instance: exactly of type <typeparamref name="TTexts"/>, not a
    /// translation.</param>
    /// <param name="owner">Who adds it (an application or plugin name), for the reports.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="english"/> is a derived type (a translation).</exception>
    public void Add<TTexts>(TTexts english, string owner)
        where TTexts : TextSet
    {
        ArgumentNullException.ThrowIfNull(english);
        ArgumentNullException.ThrowIfNull(owner);
        if (english.GetType() != typeof(TTexts))
        {
            throw new ArgumentException(Invariant($"{english.GetType().Name} is a translation; Add takes the English texts {typeof(TTexts).Name}."), nameof(english));
        }

        string? problem = _TryAddEntry(new TextKey(typeof(TTexts), _English), english, owner, static (set, first,
            second) =>
            Invariant($"Texts {set} were added by {first}; the second set of {second} is ignored."));
        _Report(problem);
    }

    /// <summary>Adds a translation of a set. An unknown language or a second translation of the same set and language
    /// is
    /// reported as one Error and ignored; the first stays.</summary>
    /// <typeparam name="TTexts">The text set type.</typeparam>
    /// <param name="languageCode">The language of the translation; must have been added.</param>
    /// <param name="translation">The translation: a type derived from <typeparamref name="TTexts"/>.</param>
    /// <param name="owner">Who adds it, for the reports.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="translation"/> is the English type itself.</exception>
    public void AddTranslation<TTexts>(string languageCode, TTexts translation, string owner)
        where TTexts : TextSet
    {
        ArgumentNullException.ThrowIfNull(languageCode);
        ArgumentNullException.ThrowIfNull(translation);
        ArgumentNullException.ThrowIfNull(owner);
        if (translation.GetType() == typeof(TTexts))
        {
            throw new ArgumentException(Invariant($"{typeof(TTexts).Name} is the English text set; a translation derives from it."), nameof(translation));
        }

        string set = typeof(TTexts).Name;
        if (!_HasLanguage(languageCode))
        {
            _Report(Invariant($"The {languageCode} translation of {set} by {owner} is ignored: the language {languageCode} was not added."));
            return;
        }

        string? problem = _TryAddEntry(new TextKey(typeof(TTexts), languageCode), translation, owner, (_, first,
            second) =>
            Invariant($"A {languageCode} translation of {set} was added by {first}; the one of {second} is ignored."));
        _Report(problem);
    }

    /// <summary>Adds an entry under the lock unless its key exists; then republishes the lookup.</summary>
    /// <param name="key">The key.</param>
    /// <param name="texts">The set or translation.</param>
    /// <param name="owner">Its owner.</param>
    /// <param name="duplicate">Builds the duplicate sentence from the set name, the first owner, and this
    /// owner.</param>
    /// <returns>The duplicate sentence, or <see langword="null"/> when the entry was added.</returns>
    private string? _TryAddEntry(TextKey key, TextSet texts, string owner, Func<string, string, string,
        string> duplicate)
    {
        lock (_Lock)
        {
            if (_Entries.TryGetValue(key, out (TextSet Texts, string Owner) first))
            {
                return duplicate(key.Set.Name, first.Owner, owner);
            }

            _Entries.Add(key, (texts, owner));
            Dictionary<TextKey, TextSet> lookup = new(_Entries.Count);
            foreach (KeyValuePair<TextKey, (TextSet Texts, string Owner)> entry in _Entries)
            {
                lookup.Add(entry.Key, entry.Value.Texts);
            }

            Volatile.Write(ref _Published, lookup.ToFrozenDictionary());
            return null;
        }
    }

    /// <summary>Emits a problem as one Error, or keeps it until <see cref="AttachMessages"/>.</summary>
    /// <param name="problem">The problem, or <see langword="null"/> for none.</param>
    private void _Report(string? problem)
    {
        if (problem is null)
        {
            return;
        }

        IMessageSink? messages;
        lock (_Lock)
        {
            messages = _Messages;
            _Pending?.Add(problem);
        }

        messages?.Emit(MessageType.Error, _Source, problem);
    }

    /// <summary>Whether a language with <paramref name="code"/> was added.</summary>
    /// <param name="code">The language code.</param>
    /// <returns><see langword="true"/> when it was added.</returns>
    private bool _HasLanguage(string code)
    {
        foreach (TextLanguage language in Languages)
        {
            if (string.Equals(language.Code, code, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="code"/> is two or three lower-case ASCII letters, optionally <c>-</c> and two
    /// upper-case letters.</summary>
    /// <param name="code">The code.</param>
    /// <returns><see langword="true"/> for a valid code.</returns>
    private static bool _IsLanguageCode(string code)
    {
        int dash = code.IndexOf('-', StringComparison.Ordinal);
        ReadOnlySpan<char> language = dash < 0
            ? code
            : code.AsSpan(0, dash);
        if (language.Length is < 2 or > 3 || !_All(language, char.IsAsciiLetterLower))
        {
            return false;
        }

        if (dash < 0)
        {
            return true;
        }

        ReadOnlySpan<char> region = code.AsSpan(dash + 1);
        return region.Length == 2 && _All(region, char.IsAsciiLetterUpper);
    }

    /// <summary>Whether every character satisfies <paramref name="test"/>.</summary>
    /// <param name="text">The characters.</param>
    /// <param name="test">The test.</param>
    /// <returns><see langword="true"/> when all pass.</returns>
    private static bool _All(ReadOnlySpan<char> text, Func<char, bool> test)
    {
        foreach (char c in text)
        {
            if (!test(c))
            {
                return false;
            }
        }

        return true;
    }

    #endregion

    #region Reading

    /// <summary>The texts of <typeparamref name="TTexts"/> in a language: its translation, else the English
    /// set.</summary>
    /// <typeparam name="TTexts">The text set type.</typeparam>
    /// <param name="languageCode">The language code.</param>
    /// <returns>The texts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="languageCode"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The set was never added (a programming error).</exception>
    public TTexts Get<TTexts>(string languageCode)
        where TTexts : TextSet
    {
        ArgumentNullException.ThrowIfNull(languageCode);
        FrozenDictionary<TextKey, TextSet> published = Volatile.Read(ref _Published);
        if (published.TryGetValue(new TextKey(typeof(TTexts), languageCode), out TextSet? translated))
        {
            return (TTexts)translated;
        }

        return published.TryGetValue(new TextKey(typeof(TTexts), _English), out TextSet? english)
            ? (TTexts)english
            : throw new InvalidOperationException(Invariant($"{typeof(TTexts).Name} was never added."));
    }

    /// <summary>The members a language does not translate: for each English set with any translation, every public
    /// virtual
    /// member its translation for <paramref name="languageCode"/> does not override; all members when the set has no
    /// translation
    /// for that language. <c>en</c> gives an empty list. Cold path (reflection).</summary>
    /// <param name="languageCode">The language code.</param>
    /// <returns>The untranslated members, ordered by set and member.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="languageCode"/> is null.</exception>
    public IReadOnlyList<UntranslatedText> Untranslated(string languageCode)
    {
        ArgumentNullException.ThrowIfNull(languageCode);
        List<UntranslatedText> result = [];
        if (string.Equals(languageCode, "en", StringComparison.Ordinal))
        {
            return result;
        }

        FrozenDictionary<TextKey, TextSet> published = Volatile.Read(ref _Published);
        foreach (KeyValuePair<TextKey, TextSet> english in published)
        {
            if (english.Key.Language != _English || !_HasAnyTranslation(published, english.Key.Set))
            {
                continue;
            }

            Type? translation = published.TryGetValue(new TextKey(english.Key.Set, languageCode),
                out TextSet? translated)
                ? translated.GetType()
                : null;
            _AddUntranslated(result, english.Key.Set, translation);
        }

        result.Sort(static (left, right) =>
        {
            int bySet = string.CompareOrdinal(left.Set, right.Set);
            return bySet != 0
                ? bySet
                : string.CompareOrdinal(left.Member, right.Member);
        });
        return result;
    }

    /// <summary>Whether any translation of <paramref name="set"/> is registered.</summary>
    /// <param name="published">The lookup.</param>
    /// <param name="set">The English set type.</param>
    /// <returns><see langword="true"/> when one is.</returns>
    private static bool _HasAnyTranslation(FrozenDictionary<TextKey, TextSet> published, Type set)
    {
        foreach (TextKey key in published.Keys)
        {
            if (key.Set == set && key.Language != _English)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds every public virtual member of <paramref name="english"/> that <paramref name="translation"/> does
    /// not override.</summary>
    /// <param name="result">Receives the members.</param>
    /// <param name="english">The English set type.</param>
    /// <param name="translation">The translation type, or <see langword="null"/> when the language has none (every
    /// member is untranslated).</param>
    private static void _AddUntranslated(List<UntranslatedText> result, Type english, Type? translation)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (MethodInfo method in english.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            // Text members only: virtual, not sealed, declared on the set or a base below TextSet (not on object).
            Type? declaring = method.DeclaringType;
            if (!method.IsVirtual || method.IsFinal || declaring is null || !declaring.IsSubclassOf(typeof(TextSet)))
            {
                continue;
            }

            string member = method.IsSpecialName && method.Name.StartsWith("get_", StringComparison.Ordinal)
                ? method.Name[4..]
                : method.Name;
            if (translation is null || !_Overrides(translation, english, method))
            {
                if (seen.Add(member))
                {
                    result.Add(new UntranslatedText(english.Name, member));
                }
            }
        }
    }

    /// <summary>Whether the most derived implementation of <paramref name="method"/> in <paramref name="translation"/>
    /// is declared
    /// below <paramref name="english"/>.</summary>
    /// <param name="translation">The translation type.</param>
    /// <param name="english">The English set type.</param>
    /// <param name="method">A virtual member of the English set.</param>
    /// <returns><see langword="true"/> when the translation overrides it.</returns>
    private static bool _Overrides(Type translation, Type english, MethodInfo method)
    {
        MethodInfo baseDefinition = method.GetBaseDefinition();
        foreach (MethodInfo candidate in translation.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (candidate.GetBaseDefinition() == baseDefinition)
            {
                return candidate.DeclaringType is { } declaring && declaring.IsSubclassOf(english);
            }
        }

        return false;
    }

    #endregion

    #region Key

    /// <summary>The key of a set or a translation: the English set type and the language (empty for English).</summary>
    /// <param name="Set">The English set type.</param>
    /// <param name="Language">The language code, or empty for the English set.</param>
    private readonly record struct TextKey(Type Set, string Language);

    #endregion
}
