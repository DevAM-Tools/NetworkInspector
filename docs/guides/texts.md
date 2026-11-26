<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Guide — Texts and translations of a base application

**For:** application developers · **Prerequisites:** an application on [NetworkInspector.BaseApp](../../NetworkInspector.BaseApp/README.md)

Texts are typed: a text set is a class whose virtual members return the English text, and a translation is a subclass that
overrides what it translates. A member the translation leaves out shows in English, so a translation is never incomplete in a
way the person notices as a blank. Why typed texts: [decision record](../decisions/typed-texts.md). The snippets come from
[`samples/Sample.Application/SampleApplication.cs`](../../samples/Sample.Application/SampleApplication.cs).

## Steps

1. **Declare a text set** with virtual English members; a text with values is a method. From `SampleTexts`:

   ```csharp
   public class SampleTexts : TextSet
   {
       public virtual string CounterTitle => "Counter";

       public virtual string CounterValue(long value) => Invariant($"Counter {value}");
   }
   ```

2. **Register it** with its owner, in `SampleApplication.Configure`:

   ```csharp
   builder.Core.Texts.Add(english, SampleOwner.Name);
   ```

   A view reads it with `ITexts<SampleTexts>.Current`; a declaration names it with `LocalText.Of<SampleTexts>(static t => t.CounterTitle)`,
   so the menu and the page title follow the language.

3. **Add a translation** that overrides what it translates. From `SampleTextsGerman` (it leaves `CounterValue` in English on
   purpose):

   ```csharp
   public class SampleTextsGerman : SampleTexts
   {
       public override string CounterTitle => "Zähler";
   }

   builder.Core.Texts.AddTranslation<SampleTexts>("de", german, SampleOwner.Name);
   ```

   → `ui.language.set {"value":"de"}` shows the Counter page as `Zähler` in every window.

4. **List what is not translated:** the command `texts.coverage {"language":"de"}` answers the members of every set that the
   translation does not override (here `SampleTexts.CounterValue`).

5. **Add a further language:** `TextRegistry.AddLanguage(new TextLanguage("fr", "Français"))` on `builder.Core.Texts`, then a
   translation of each set for `fr`: the base sets (`BaseTexts`) and the application's own. English and German ship with the
   base; `texts.languages` lists the languages.

## What stays English

Setting names and descriptions, limit texts, messages, and every agent answer stay English: agents and logs read them, and one
language keeps them comparable. Only what the person reads on screen is translated.

## Verify

`dotnet run --project samples/Sample.Application -c Release`, accept the licenses, choose `Deutsch` in the language menu → the
menu shows `Zähler`, the status bar still shows `Counter 0` (the untranslated member).

## Troubleshoot

| Symptom | Cause | Fix |
|---------|-------|-----|
| A text stays English in German | The translation does not override the member | Override it; `texts.coverage de` lists the rest |
| A message says `The fr translation of SampleTexts by … is ignored` | The language was not added | Call `AddLanguage` before `AddTranslation` |
| A title does not change with the language | The declaration holds a fixed text (`LocalText.Fixed`) | Use `LocalText.Of<TSet>(…)` |
