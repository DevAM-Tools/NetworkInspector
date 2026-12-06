// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Texts;

/// <summary>
/// The base of a typed text set. An application derives a class whose public virtual members are its English texts; a
/// translation derives from that class and overrides what it translates. The compiler checks every use and every
/// override, so
/// a missing text or a wrong signature fails the build instead of showing a key at run time.
/// </summary>
/// <example>
/// <code>
/// public class SampleTexts : TextSet
/// {
///     public virtual string CounterTitle => "Counter";
///     public virtual string CounterValue(long value) => Invariant($"Counter {value}");
/// }
///
/// public sealed class SampleTextsGerman : SampleTexts
/// {
///     public override string CounterTitle => "Zähler";
/// }
/// </code>
/// </example>
/// <seealso cref="TextRegistry"/>
public abstract class TextSet
{
}

/// <summary>A language the application offers.</summary>
/// <param name="Code">The language code: two or three lower-case letters, optionally <c>-</c> and two upper-case
/// letters (<c>de</c>, <c>pt-BR</c>).</param>
/// <param name="NativeName">The language's name in itself (<c>Deutsch</c>).</param>
public sealed record TextLanguage(string Code, string NativeName);

/// <summary>One member of a text set that a translation does not override.</summary>
/// <param name="Set">The name of the English text set type.</param>
/// <param name="Member">The member name (a property by its property name).</param>
public sealed record UntranslatedText(string Set, string Member);
