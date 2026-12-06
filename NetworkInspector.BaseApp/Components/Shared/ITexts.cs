// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The texts of one text set in the language every window shows now.</summary>
/// <typeparam name="TTexts">The text set, for example <see cref="BaseTexts"/>.</typeparam>
/// <remarks>Singleton; thread-safe. A component that shows texts also takes the cascading <see cref="ShellView"/> so it
/// re-renders when the language changes.</remarks>
/// <example><code>
/// @inject ITexts&lt;SampleTexts&gt; T
/// &lt;h2&gt;@T.Current.CounterTitle&lt;/h2&gt;
/// </code></example>
public interface ITexts<out TTexts>
    where TTexts : TextSet
{
    /// <summary>The translation for the current language, or the English set where none exists.</summary>
    TTexts Current { get; }
}

/// <summary>What every view of a window depends on; cascaded by the shell, a new instance on every change.</summary>
/// <param name="Language">The language code, for example <c>en</c>.</param>
/// <param name="Theme"><c>dark</c> or <c>light</c>.</param>
/// <param name="ScalePercent">The UI scale in percent: 90 to 200 in steps of 10.</param>
/// <param name="Version">Plus one per change, so two equal appearances in a row still differ.</param>
/// <param name="PageTitle">The title of the shown page in the window language (the default text of a page's top row),
/// or null
/// where no page shows (the detached widget window).</param>
public sealed record ShellView(string Language, string Theme, int ScalePercent, long Version, string? PageTitle = null);

/// <summary>The <see cref="ITexts{TTexts}"/> of every component: the registry's set for the profile language.</summary>
/// <typeparam name="TTexts">The text set.</typeparam>
/// <param name="composition">The composition (its text registry).</param>
/// <param name="appearance">The profile appearance (its language).</param>
/// <remarks>Registered as open generic singleton; thread-safe: both reads are thread-safe. Cost: one settings read and
/// one
/// dictionary lookup per access.</remarks>
internal sealed class TextsAccessor<TTexts>(CoreComposition composition, Appearance appearance) : ITexts<TTexts>
    where TTexts : TextSet
{
    /// <inheritdoc/>
    public TTexts Current => composition.Texts.Get<TTexts>(appearance.Language);
}
