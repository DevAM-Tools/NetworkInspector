// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Texts;

/// <summary>A text that follows the language.</summary>
internal sealed class LocalTextTests
{
    [Test]
    public async Task OfFollowsLanguage()
    {
        TextRegistry texts = new();
        texts.Add<TextRegistryTests.SampleTexts>(new(), "Sample Application");
        texts.AddTranslation<TextRegistryTests.SampleTexts>("de", new TextRegistryTests.SampleTextsGerman(), "Sample Application");
        LocalText title = LocalText.Of<TextRegistryTests.SampleTexts>(static t => t.CounterTitle);

        await Assert.That(title.Resolve(texts, "de")).IsEqualTo("Zähler");
        await Assert.That(title.Resolve(texts, "en")).IsEqualTo("Counter");
        await Assert.That(() => title.Resolve(null!, "en")).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task FixedIgnoresLanguage()
    {
        TextRegistry texts = new();
        LocalText name = LocalText.Fixed("Network Inspector");

        await Assert.That(name.Resolve(texts, "de")).IsEqualTo("Network Inspector");
        await Assert.That(name.Resolve(texts, "en")).IsEqualTo("Network Inspector");
        await Assert.That(() => LocalText.Fixed(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => LocalText.Of<TextRegistryTests.SampleTexts>(null!)).Throws<ArgumentNullException>();
    }
}
