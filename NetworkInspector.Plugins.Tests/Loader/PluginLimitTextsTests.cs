// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.Plugins.Tests;

/// <summary>Each of the four hit sentences names its limit's key, the effective value, and the application's change
/// hint.</summary>
internal sealed class PluginLimitTextsTests
{
    /// <summary>The texts with a hint that repeats the key.</summary>
    private static readonly PluginLimitTexts _Texts = PluginLimitTexts.WithChangeHint(static definition => "Change "
        + definition.Key + " here.");

    [Test]
    public async Task TheTimeSentencesHoldTheKeyTheWaitAndTheHint()
    {
        (Func<string, TimeSpan, string> Text, LimitDefinition Definition, string Event)[] cases =
        [
            (_Texts.StartTimeout, PluginLimits.StartTimeout, "did not start within"),
            (_Texts.StopTimeout, PluginLimits.StopTimeout, "did not stop within"),
            (_Texts.CallTimeout, PluginLimits.CallTimeout, "did not finish its call within"),
        ];
        foreach ((Func<string, TimeSpan, string> text, LimitDefinition definition, string eventText) in cases)
        {
            string sentence = text("Vendor.Plugin", TimeSpan.FromSeconds(5));

            await Assert.That(sentence).Contains("Plugin 'Vendor.Plugin' " + eventText);
            await Assert.That(sentence).Contains(definition.Key);
            await Assert.That(sentence).Contains(definition.Format(LimitValue.Of(5_000)));
            await Assert.That(sentence).Contains("Change " + definition.Key + " here.");
        }
    }

    [Test]
    public async Task TheMetadataSentenceHoldsTheKeyTheSizeTheLimitAndTheHint()
    {
        string sentence = _Texts.MetadataSize("big.dll", 200_000, LimitValue.Of(64 * 1024));

        await Assert.That(sentence).Contains("Plugin file 'big.dll' holds " + PluginLimits.MetadataSize.Format(LimitValue.Of(200_000)));
        await Assert.That(sentence).Contains("plugins.metadataSize");
        await Assert.That(sentence).Contains("Limit: 64 KiB");
        await Assert.That(sentence).Contains("Change plugins.metadataSize here.");
    }

    [Test]
    public async Task TheAbandonedCallsSentenceHoldsTheKeyThePluginTheLimitAndTheHint()
    {
        string sentence = _Texts.AbandonedCalls("Vendor.Plugin", LimitValue.Of(8));

        await Assert.That(sentence).Contains("Plugin 'Vendor.Plugin' has 8 calls that did not return");
        await Assert.That(sentence).Contains("plugins.abandonedCalls");
        await Assert.That(sentence).Contains("Limit: 8");
        await Assert.That(sentence).Contains("Change plugins.abandonedCalls here.");
    }

    [Test]
    public async Task ANullHintIsRefused() =>
        await Assert.That(() => PluginLimitTexts.WithChangeHint(null!))
            .Throws<ArgumentNullException>(); // deliberate null
}
