<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Texts are classes with virtual English members

**Status:** accepted

**Context:** A base application and its plugins show texts in several languages (English and German at first). An application
author asked which interface an application implements to provide its texts, and every text that a language does not translate
must fall back to English on its own, not a whole set at once. Texts with parameters (a count, a name) must keep their
parameters in every language.

**Decision:** An application declares its texts as a class derived from `TextSet` whose public virtual members are the English
texts (properties, and methods for texts with parameters). A translation derives from that class and overrides what it
translates. `TextRegistry.Get<TTexts>(language)` returns the translation, else the English set; a member a translation does not
override shows its English text, and `TextRegistry.Untranslated` lists those members. A second set or translation of the same
type and language from another owner is ignored with one Error.

**Rejected:** Resource files with string keys — a missing or misspelled key and a wrong parameter count show up only at run time ·
Interfaces with one implementation per language — every language must implement every text, so there is no fallback per text.

**Consequences:** The compiler checks every use and every override: a removed text fails the build of every reader (CS1061) and a
translation with a wrong signature fails its own build (CS0115). Translators edit C# instead of a data file. Finding untranslated
texts needs reflection, which runs on a cold path only.

**Enforced in:** `TextSet` in [TextSet.cs](../../NetworkInspector.BaseApp.Core/Texts/TextSet.cs), `TextRegistry` in
[TextRegistry.cs](../../NetworkInspector.BaseApp.Core/Texts/TextRegistry.cs).
