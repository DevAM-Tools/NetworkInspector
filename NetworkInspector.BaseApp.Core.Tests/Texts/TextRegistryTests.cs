// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>The text registry: fallback, duplicates, languages, and the untranslated list.</summary>
internal sealed class TextRegistryTests
{
    #region Helpers

    /// <summary>A registry with the English sample texts and its German translation by the application.</summary>
    /// <returns>The registry.</returns>
    private static TextRegistry _Registry()
    {
        TextRegistry texts = new();
        texts.Add<SampleTexts>(new(), "Sample Application");
        texts.AddTranslation<SampleTexts>("de", new SampleTextsGerman(), "Sample Application");
        return texts;
    }

    /// <summary>A hub that collects the registry's messages.</summary>
    /// <returns>The hub.</returns>
    private static MessageHub _Hub() =>
        new(new ManualTimeProvider(), TestLimits.Live(BaseAppLimits.MessagesEntries), TestLimits.Live(BaseAppLimits
            .MessagesTextSize), null);

    #endregion

    #region Duplicates

    [Test, Property("Card", "TEST-I18N-FALLBACK-DUPLICATE")]
    public async Task SecondTranslationOfAnotherOwnerIsRefused()
    {
        TextRegistry texts = _Registry();
        MessageHub hub = _Hub();
        texts.AttachMessages(hub);
        SampleTextsGerman first = (SampleTextsGerman)texts.Get<SampleTexts>("de");

        texts.AddTranslation<SampleTexts>("de", new SampleTextsGerman(), "Test Plugin");

        MessageEntry error = hub.Read().Single();
        await Assert.That(error.Type).IsEqualTo(MessageType.Error);
        await Assert.That(error.Text).IsEqualTo("A de translation of SampleTexts was added by Sample Application; the one of Test Plugin is ignored.");
        await Assert.That(texts.Get<SampleTexts>("de")).IsSameReferenceAs(first);
    }

    [Test]
    public async Task SecondAddKeepsFirst()
    {
        TextRegistry texts = new();
        SampleTexts first = new();
        texts.Add(first, "Sample Application");

        // Before the hub is attached the problem is kept and emitted at attach.
        texts.Add<SampleTexts>(new(), "Test Plugin");
        MessageHub hub = _Hub();
        texts.AttachMessages(hub);

        await Assert.That(hub.Read().Single().Text).IsEqualTo("Texts SampleTexts were added by Sample Application; the second set of Test Plugin is ignored.");
        await Assert.That(texts.Get<SampleTexts>("en")).IsSameReferenceAs(first);
    }

    [Test]
    public async Task EnglishClassIsNoTranslation()
    {
        TextRegistry texts = _Registry();

        await Assert.That(() => texts.AddTranslation<SampleTexts>("de", new(), "X")).Throws<ArgumentException>();
        await Assert.That(() => texts.Add<SampleTexts>(new SampleTextsGerman(), "X")).Throws<ArgumentException>();
    }

    [Test]
    public async Task UnknownLanguageIsRefused()
    {
        TextRegistry texts = _Registry();
        MessageHub hub = _Hub();
        texts.AttachMessages(hub);

        texts.AddTranslation<SampleTexts>("fr", new SampleTextsGerman(), "Test Plugin");

        await Assert.That(hub.Read().Single().Text).IsEqualTo("The fr translation of SampleTexts by Test Plugin is ignored: the language fr was not added.");
        await Assert.That(texts.Get<SampleTexts>("fr")).IsTypeOf<SampleTexts>();
    }

    #endregion

    #region Reading and languages

    [Test]
    public async Task GetFallsBackToEnglish()
    {
        TextRegistry texts = _Registry();

        await Assert.That(texts.Get<SampleTexts>("de").CounterTitle).IsEqualTo("Zähler");
        await Assert.That(texts.Get<SampleTexts>("de").CounterValue(3)).IsEqualTo("Counter 3");
        await Assert.That(texts.Get<SampleTexts>("en").CounterTitle).IsEqualTo("Counter");
        await Assert.That(texts.Get<SampleTexts>("pt-BR").CounterTitle).IsEqualTo("Counter");
        await Assert.That(() => texts.Get<OtherTexts>("en")).Throws<InvalidOperationException>().WithMessage("OtherTexts was never added.");
    }

    [Test]
    public async Task UntranslatedListsMethodAndProperty()
    {
        TextRegistry texts = _Registry();
        texts.Add<OtherTexts>(new(), "Sample Application");
        texts.AddLanguage(new TextLanguage("fr", "Français"));
        texts.AddTranslation<OtherTexts>("fr", new OtherTextsFrench(), "Sample Application");

        await Assert.That(texts.Untranslated("de").ToArray()).IsEquivalentTo(
            [new UntranslatedText("OtherTexts", "Greeting"), new UntranslatedText("SampleTexts", "CounterValue")], CollectionOrdering.Matching);
        await Assert.That(texts.Untranslated("fr").ToArray()).IsEquivalentTo(
            [new UntranslatedText("SampleTexts", "CounterTitle"), new UntranslatedText("SampleTexts", "CounterValue")], CollectionOrdering.Matching);
        await Assert.That(texts.Untranslated("en")).IsEmpty();
    }

    [Test]
    public async Task LanguagesStartWithEnglishAndGermanAndRefuseBadCodes()
    {
        TextRegistry texts = new();

        texts.AddLanguage(new TextLanguage("pt-BR", "Português"));

        await Assert.That(texts.Languages.Select(static language => language.Code).ToArray()).IsEquivalentTo(["en", "de",
            "pt-BR"],
            CollectionOrdering.Matching);
        await Assert.That(() => texts.AddLanguage(new TextLanguage("de", "Deutsch"))).Throws<ArgumentException>();
        await Assert.That(() => texts.AddLanguage(new TextLanguage("DE", "Deutsch"))).Throws<ArgumentException>();
        await Assert.That(() => texts.AddLanguage(new TextLanguage("deut", "Deutsch"))).Throws<ArgumentException>();
        await Assert.That(() => texts.AddLanguage(new TextLanguage("pt-br", "x"))).Throws<ArgumentException>();
        await Assert.That(() => texts.AddLanguage(new TextLanguage("it", " "))).Throws<ArgumentException>();
    }

    [Test]
    public async Task PublishedLanguageCatalogIsImmutableAcrossConsumersAndLaterAdds()
    {
        TextRegistry texts = new();
        IReadOnlyList<TextLanguage> firstSnapshot = texts.Languages;

        await Assert.That(firstSnapshot is TextLanguage[]).IsFalse();
        IList<TextLanguage> asList = (IList<TextLanguage>)firstSnapshot;
        _ = Assert.Throws<NotSupportedException>(() => asList[0] = new TextLanguage("xx", "Tampered"));

        texts.AddLanguage(new TextLanguage("fr", "Français"));

        await Assert.That(firstSnapshot.Select(static language => language.Code).ToArray())
            .IsEquivalentTo(["en", "de"], CollectionOrdering.Matching);
        await Assert.That(texts.Languages.Select(static language => language.Code).ToArray())
            .IsEquivalentTo(["en", "de", "fr"], CollectionOrdering.Matching);
    }

    #endregion

    #region Text sets

    /// <summary>The sample English texts.</summary>
    internal class SampleTexts : TextSet
    {
        /// <summary>Title of the counter.</summary>
        public virtual string CounterTitle => "Counter";

        /// <summary>The counter value.</summary>
        /// <param name="value">The value.</param>
        /// <returns>The text.</returns>
        public virtual string CounterValue(long value) => Invariant($"Counter {value}");
    }

    /// <summary>The German translation of the sample texts; the value is not translated.</summary>
    internal sealed class SampleTextsGerman : SampleTexts
    {
        /// <inheritdoc/>
        public override string CounterTitle => "Zähler";
    }

    /// <summary>A second English set.</summary>
    internal class OtherTexts : TextSet
    {
        /// <summary>A greeting.</summary>
        public virtual string Greeting => "Hello";
    }

    /// <summary>The French translation of the second set.</summary>
    internal sealed class OtherTextsFrench : OtherTexts
    {
        /// <inheritdoc/>
        public override string Greeting => "Bonjour";
    }

    #endregion
}
