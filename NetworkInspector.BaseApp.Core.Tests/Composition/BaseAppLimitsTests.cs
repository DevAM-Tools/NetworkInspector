// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Composition;

/// <summary>The limit catalog of a base application.</summary>
internal sealed class BaseAppLimitsTests
{
    /// <summary>The 41 keys of the base limits register, in catalog order.</summary>
    private static readonly string[] _Keys =
    [
        "plugins.metadataSize", "plugins.callTimeout", "plugins.startTimeout", "plugins.stopTimeout", "plugins.abandonedCalls",
        "app.closingWait", "commands.queuePerTarget", "commands.parametersSize", "commands.logEntries", "commands.logEntrySize", "commands.journalFileSize",
        "commands.journalFiles", "commands.journalLineSize", "messages.entries", "messages.textSize", "log.fileSize", "log.files",
        "agent.requestSize", "agent.requestTime", "agent.connections", "agent.connectionWait", "agent.pageRows", "agent.pageDataSize",
        "agent.clientsListed", "access.startLinkLifetime", "ui.popupsOpen", "ui.widgets", "ui.copyRows", "ui.clipboardReadSize",
        "ui.fileListEntries", "ui.fileListTimeout", "ui.stateFileSize", "ui.listReadsParallel", "ui.layoutImportSize", "ui.filterPatternSize", "licenses.inventorySize",
        "jobs.maxActive", "jobs.maxQueued", "jobs.endedKept", "jobs.stopWait", "jobs.textLength",
    ];

    [Test, Property("Card", "TEST-BASE-LIMITS-CATALOG")]
    public async Task CatalogHoldsTheFortyOneBaseKeysWithFiniteDefaults()
    {
        IReadOnlyList<LimitDefinition> all = BaseAppLimits.All;

        await Assert.That(all.Select(static definition => definition.Key).ToArray()).IsEquivalentTo(_Keys,
            CollectionOrdering.Matching);
        await Assert.That(all.Any(static definition => definition.Key == "messages.rate")).IsFalse();
        await Assert.That(LimitCatalog.Check(all)).IsEmpty();
        foreach (LimitDefinition definition in all)
        {
            await Assert.That(definition.DefaultValue.IsOff).IsFalse();
            await Assert.That(definition.Default).IsBetween(definition.Minimum, definition.Maximum);
            await Assert.That(definition.Maximum).IsLessThan(long.MaxValue);
            await Assert.That(definition.AllowOff).IsTrue();
            await Assert.That(BaseAppLimits.HitMessage(definition, "It happened", definition.DefaultValue)).Contains(definition
                .Key);
        }
    }

    [Test]
    public async Task HitMessageNamesKeyValueAndHint()
    {
        Limit live = TestLimits.Live(BaseAppLimits.CommandsQueuePerTarget, "10");

        string sentence = BaseAppLimits.HitMessage(live, "The queue holds 10 commands");

        await Assert.That(sentence).IsEqualTo("The queue holds 10 commands. Limit: 10 (setting commands.queuePerTarget). Change it on the Settings page, "
            + "with the command settings.set, or for one run with --set commands.queuePerTarget=<value>.");
        await Assert.That(() => BaseAppLimits.HitMessage((Limit)null!, "x")).Throws<ArgumentNullException>();
        await Assert.That(() => BaseAppLimits.HitMessage(BaseAppLimits.LogFiles, null!, LimitValue.Of(1)))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task JobTextsAreBoundedAtTwoThousandCharactersFromOneHundredToOneMillionImmediately()
    {
        LimitDefinition definition = BaseAppLimits.JobsTextLength;
        SettingActivation activation = BaseAppLimits.Registrations.Single(static pair => pair.Definition.Key == "jobs.textLength")
            .Activation;

        await Assert.That(definition.Key).IsEqualTo("jobs.textLength");
        await Assert.That(definition.Default).IsEqualTo(2_000);
        await Assert.That(definition.Minimum).IsEqualTo(100);
        await Assert.That(definition.Maximum).IsEqualTo(1_000_000);
        await Assert.That(definition.AllowOff).IsTrue();
        await Assert.That(activation).IsEqualTo(SettingActivation.Immediate);
    }

    [Test]
    public async Task ClosingWaitIsFiveSecondsFromOneSecondToTenMinutesImmediately()
    {
        LimitDefinition definition = BaseAppLimits.AppClosingWait;
        SettingActivation activation = BaseAppLimits.Registrations.Single(static pair => pair.Definition.Key == "app.closingWait")
            .Activation;
        LimitTexts texts = definition.Texts;

        await Assert.That(definition.Key).IsEqualTo("app.closingWait");
        await Assert.That(definition.Default).IsEqualTo(5_000);
        await Assert.That(definition.Minimum).IsEqualTo(1_000);
        await Assert.That(definition.Maximum).IsEqualTo(600_000);
        await Assert.That(definition.AllowOff).IsTrue();
        await Assert.That(activation).IsEqualTo(SettingActivation.Immediate);
        await Assert.That(texts.Title).IsEqualTo("Closing wait");
        await Assert.That(texts.OffEffect).IsEqualTo("Closing work may hold the end of the application forever.");
        await Assert.That(definition.TryParse("1 s", out _, out _)).IsTrue();
        await Assert.That(definition.TryParse("999 ms", out _, out _)).IsFalse();
        await Assert.That(definition.TryParse("10 min", out _, out _)).IsTrue();
        await Assert.That(definition.TryParse("601 s", out _, out _)).IsFalse();
        await Assert.That(definition.TryParse("off", out LimitValue off, out _)).IsTrue();
        await Assert.That(off.IsOff).IsTrue();
    }

    [Test]
    public async Task LayoutImportsAreBoundedAtOneMebibyteFromSixteenKibibytesToTwoHundredFiftySixMebibytesImmediately()
    {
        LimitDefinition definition = BaseAppLimits.UiLayoutImportSize;
        SettingActivation activation = BaseAppLimits.Registrations.Single(static pair => pair.Definition.Key == "ui.layoutImportSize")
            .Activation;

        await Assert.That(definition.Key).IsEqualTo("ui.layoutImportSize");
        await Assert.That(definition.Default).IsEqualTo(1L << 20);
        await Assert.That(definition.Minimum).IsEqualTo(16L << 10);
        await Assert.That(definition.Maximum).IsEqualTo(256L << 20);
        await Assert.That(definition.AllowOff).IsTrue();
        await Assert.That(activation).IsEqualTo(SettingActivation.Immediate);
        await Assert.That(definition.TryParse("16KiB", out _, out _)).IsTrue();
        await Assert.That(definition.TryParse("16383", out _, out _)).IsFalse();
        await Assert.That(definition.TryParse("257MiB", out _, out _)).IsFalse();
    }

    [Test]
    public async Task FilterPatternsAreBoundedFrom16To65536WithDefault1024Immediate()
    {
        LimitDefinition definition = BaseAppLimits.UiFilterPatternSize;
        SettingActivation activation = BaseAppLimits.Registrations.Single(static pair => pair.Definition.Key == "ui.filterPatternSize")
            .Activation;
        LimitTexts texts = definition.Texts;

        await Assert.That(definition.Key).IsEqualTo("ui.filterPatternSize");
        await Assert.That(definition.Default).IsEqualTo(1_024);
        await Assert.That(definition.Minimum).IsEqualTo(16);
        await Assert.That(definition.Maximum).IsEqualTo(65_536);
        await Assert.That(definition.AllowOff).IsTrue();
        await Assert.That(activation).IsEqualTo(SettingActivation.Immediate);
        await Assert.That(texts.Title).IsEqualTo("Longest filter pattern");
        await Assert.That(definition.TryParse("16", out _, out _)).IsTrue();
        await Assert.That(definition.TryParse("15", out _, out _)).IsFalse();
        await Assert.That(definition.TryParse("65536", out _, out _)).IsTrue();
        await Assert.That(definition.TryParse("65537", out _, out _)).IsFalse();
        await Assert.That(definition.TryParse("off", out LimitValue off, out _)).IsTrue();
        await Assert.That(off.IsOff).IsTrue();
    }

    [Test]
    public async Task RegistrationsCoverAll()
    {
        IReadOnlyList<(LimitDefinition Definition, SettingActivation Activation)> registrations = BaseAppLimits
            .Registrations;

        await Assert.That(registrations.Select(static pair => pair.Definition).ToArray())
            .IsEquivalentTo(BaseAppLimits.All.ToArray(), CollectionOrdering.Matching);
        string[] restart = [.. registrations.Where(static pair => pair.Activation == SettingActivation.Restart).Select(
            static pair => pair.Definition.Key)];
        await Assert.That(restart).IsEquivalentTo(["plugins.metadataSize", "ui.stateFileSize", "licenses.inventorySize"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task MessagesEntriesDefaultRangeAndOff()
    {
        LimitDefinition entries = BaseAppLimits.MessagesEntries;
        LimitTexts texts = entries.Texts;

        await Assert.That(entries.Default).IsEqualTo(10_000);
        await Assert.That(entries.Minimum).IsEqualTo(10);
        await Assert.That(entries.Maximum).IsEqualTo(10_000_000);
        await Assert.That(entries.AllowOff).IsTrue();
        string[] all = [texts.Title, texts.Description, texts.Reason, texts.Benefit, texts.SmallerValues, texts
            .LargerValues, texts.OffEffect];
        await Assert.That(all.All(static text => !string.IsNullOrWhiteSpace(text))).IsTrue();
        await Assert.That(entries.TryParse("9", out _, out _)).IsFalse();
        await Assert.That(entries.TryParse("off", out LimitValue off, out _)).IsTrue();
        await Assert.That(off.IsOff).IsTrue();
    }

    [Test]
    public async Task LimitNoticeFiresOnce()
    {
        LimitNotice notice = new();

        bool first = notice.TryFire();
        bool second = notice.TryFire();

        await Assert.That(first).IsTrue();
        await Assert.That(second).IsFalse();
    }
}
