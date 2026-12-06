// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>The command journal in a whole composition: off by default, switched by <c>settings.set</c>, and its line
/// limit.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class CommandJournalCompositionTests
{
    /// <summary>Composes the core with the fixture commands and accepts the licenses.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="commands">The fixture commands.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <returns>The composition.</returns>
    internal static async Task<CoreComposition> OpenAsync(string folder, TestCommands commands,
        IReadOnlyList<RunOverride>? overrides = null)
    {
        CoreComposition core = await TestComposition.BuildAsync(folder, builder => commands.RegisterBase(builder
            .Commands), overrides: overrides);
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    /// <summary>A journal line of <c>profiles.create</c> whose content (without its end) has exactly
    /// <paramref name="bytes"/> bytes.</summary>
    /// <param name="bytes">The content size.</param>
    /// <returns>The line with its end.</returns>
    private static byte[] _CreateLine(int bytes)
    {
        DateTimeOffset time = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        int overhead = CommandJournal.FormatLine(time, CommandOrigin.Rest, null, "profiles.create", false, "{\"name\":\"\"}"u8).Length - 1;
        string name = new('x', bytes - overhead);
        byte[] parameters = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string> { ["name"] = name });
        return CommandJournal.FormatLine(time, CommandOrigin.Rest, null, "profiles.create", false, parameters);
    }

    [Test, Property("Card", "TEST-CMD-JOURNAL")]
    public async Task JournalOffByDefaultAndRecordsOnlyOkChanges()
    {
        using TempFolder folder = new();
        TestCommands commands = new();
        CoreComposition core = await OpenAsync(folder.Path, commands);
        string journal = folder.Combine(BaseFolders.Journal);
        try
        {
            // Off by default: a change writes no file.
            await Assert.That((await core.Commands.Run("sample.counter.add", "{\"amount\":1}")).Ok).IsTrue();
            await Assert.That(Directory.Exists(journal) && Directory.GetFiles(journal).Length > 0).IsFalse();

            // On through settings.set: ok changes only, never reads or refusals.
            JsonCommandAnswer set = await core.Commands.Run("settings.set",
                NetworkInspector.BaseApp.Core.Tests.Commands.Base.SettingsCommandTests.SetJson("application", BaseSettings
                    .CommandsJournalEnabled, "true"));
            await Assert.That(set.Ok).IsTrue();
            await Assert.That((await core.Commands.Run("settings.apply", "{\"scope\":\"application\"}")).Ok).IsTrue();
            _ = await core.Commands.Run("sample.counter.add", "{\"amount\":1}");
            _ = await core.Commands.Run("sample.counter.add", "{\"amount\":1}");
            _ = await core.Commands.Run("app.status");
            await Assert.That((await core.Commands.Run("sample.counter.add", "{\"amount\":\"x\"}")).Ok).IsFalse();
        }
        finally
        {
            await core.DisposeAsync();
        }

        string file = Expect.NotNull(core.Parts.Runtime.Journal.CurrentFile);
        await Assert.That(Path.GetFullPath(file)).StartsWith(Path.GetFullPath(journal));
        string[] lines = await File.ReadAllLinesAsync(file);
        await Assert.That(lines.Length).IsEqualTo(2);
        foreach (string line in lines)
        {
            using JsonDocument document = JsonDocument.Parse(line);
            await Assert.That(document.RootElement.GetProperty("name").GetString()).IsEqualTo("sample.counter.add");
            await Assert.That(document.RootElement.GetProperty("parameters").GetRawText()).IsEqualTo("{\"amount\":1}");
        }
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-JOURNAL-LINE")]
    public async Task JournalLineLimitAtOverAndOff()
    {
        using TempFolder folder = new();
        TestCommands commands = new();
        await using CoreComposition core = await OpenAsync(folder.Path, commands, [new RunOverride(BaseAppLimits
            .CommandsJournalLineSize.Key, "1 KiB")]);

        // At the limit: the line is read and the pipeline answers (the name is too long for a profile).
        string at = folder.Combine("at.jsonl");
        await File.WriteAllBytesAsync(at, _CreateLine(1_024));
        ReplayResult atLimit = await core.Parts.Runtime.Journal.ReplayAsync(at, CancellationToken.None);
        await Assert.That(atLimit.StoppedError?.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(atLimit.StoppedError?.Parameter).IsEqualTo("name");

        // Over the limit: the replay stops at the line with the hit sentence.
        string over = folder.Combine("over.jsonl");
        await File.WriteAllBytesAsync(over, _CreateLine(1_025));
        ReplayResult overLimit = await core.Parts.Runtime.Journal.ReplayAsync(over, CancellationToken.None);
        await Assert.That(overLimit.StoppedAtLine).IsEqualTo(1);
        await Assert.That(overLimit.StoppedError?.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(overLimit.StoppedError?.Message).Contains(BaseAppLimits.CommandsJournalLineSize.Key);
        await Assert.That(overLimit.StoppedError?.Message).Contains("1 KiB");

        // Off: a 2 MiB line reaches the pipeline.
        TestCommands offCommands = new();
        await using CoreComposition unbounded = await OpenAsync(folder.Combine("off"), offCommands,
            [new RunOverride(BaseAppLimits.CommandsJournalLineSize.Key, "off")]);
        string off = folder.Combine("off.jsonl");
        await File.WriteAllBytesAsync(off, _CreateLine(2 * 1_024 * 1_024));
        ReplayResult result = await unbounded.Parts.Runtime.Journal.ReplayAsync(off, CancellationToken.None);

        // Whatever refused it there, it was not the journal's line limit.
        await Assert.That(result.StoppedError).IsNotNull();
        await Assert.That(result.StoppedError?.Message).DoesNotContain(BaseAppLimits.CommandsJournalLineSize.Key);
    }
}

/// <summary>The command limits in a whole composition, measured with <c>profiles.create</c>.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core over a temporary settings folder.
public sealed class CommandLimitCompositionTests
{
    /// <summary>A <c>profiles.create</c> body of exactly <paramref name="bytes"/> UTF-8 bytes.</summary>
    /// <param name="bytes">The size.</param>
    /// <returns>The JSON.</returns>
    private static string _CreateBody(int bytes) => "{\"name\":\"" + new string('x', bytes - 11) + "\"}";

    /// <summary>A <c>profiles.create</c> body that the command log writes back with exactly <paramref name="bytes"/>
    /// bytes: the
    /// log holds the typed parameters, so the optional member is part of the measured text.</summary>
    /// <param name="bytes">The size of the logged text.</param>
    /// <returns>The JSON, as the log writes it.</returns>
    private static string _LoggedCreate(int bytes)
    {
        int overhead = JsonSerializer.Serialize(new ProfileCreateParameters(string.Empty), BaseJson.Options).Length;
        return JsonSerializer.Serialize(new ProfileCreateParameters(new string('x', bytes - overhead)), BaseJson
            .Options);
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-PARAMS")]
    public async Task ParametersSizeAtOverAndOff()
    {
        using TempFolder folder = new();
        TestCommands commands = new();
        await using CoreComposition core = await CommandJournalCompositionTests.OpenAsync(folder.Path, commands,
            [new RunOverride(BaseAppLimits.CommandsParametersSize.Key, "1 KiB")]);

        CommandError at = Expect.Error(await core.Commands.Run("profiles.create", _CreateBody(1_024)));
        await Assert.That(at.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(at.Parameter).IsEqualTo("name");
        CommandError over = Expect.Error(await core.Commands.Run("profiles.create", _CreateBody(1_025)));
        await Assert.That(over.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(over.Message).Contains(BaseAppLimits.CommandsParametersSize.Key);
        await Assert.That(over.Message).Contains("1 KiB");

        // Off: a 2 MiB body reaches the parameter check.
        TestCommands offCommands = new();
        await using CoreComposition unbounded = await CommandJournalCompositionTests.OpenAsync(folder.Combine("off"),
            offCommands,
            [new RunOverride(BaseAppLimits.CommandsParametersSize.Key, "off")]);
        CommandError large = Expect.Error(await unbounded.Commands.Run("profiles.create", _CreateBody(2 * 1_024 * 1_024)));
        await Assert.That(large.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(large.Parameter).IsEqualTo("name");
    }

    [Test, Property("Card", "TEST-CMD-LIMIT-LOG-BYTES")]
    public async Task LogEntrySizeAtOverAndOff()
    {
        using TempFolder folder = new();
        TestCommands commands = new();
        await using CoreComposition core = await CommandJournalCompositionTests.OpenAsync(folder.Path, commands,
            [new RunOverride(BaseAppLimits.CommandsLogEntrySize.Key, "256 B")]);

        string at = _LoggedCreate(256);
        _ = await core.Commands.Run("profiles.create", at);
        await Assert.That(core.Commands.Log.Read()[0].ParametersJson).IsEqualTo(at);
        _ = await core.Commands.Run("profiles.create", _LoggedCreate(257));
        string shortened = core.Commands.Log.Read()[0].ParametersJson;
        await Assert.That(shortened).Contains("… ");
        await Assert.That(shortened).Contains(BaseAppLimits.CommandsLogEntrySize.Key);
        await Assert.That(shortened).Contains("256 B");

        // Off: 64 KiB are logged whole.
        TestCommands offCommands = new();
        await using CoreComposition unbounded = await CommandJournalCompositionTests.OpenAsync(folder.Combine("off"),
            offCommands,
            [new RunOverride(BaseAppLimits.CommandsLogEntrySize.Key, "off")]);
        string large = _LoggedCreate(64 * 1_024);
        _ = await unbounded.Commands.Run("profiles.create", large);
        await Assert.That(unbounded.Commands.Log.Read()[0].ParametersJson).IsEqualTo(large);
    }
}
