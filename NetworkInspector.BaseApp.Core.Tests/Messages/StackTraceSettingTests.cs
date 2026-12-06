// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Messages;

/// <summary>The setting <c>messages.stackTraces</c> in a whole composition: a message keeps the stack trace of its
/// exception only
/// while the setting is on, which it is not by default; the type and message stay either way, and the log file keeps
/// every stack.</summary>
/// <remarks>Host effect: Contained. The composition runs in the test process over a temporary settings folder; the
/// setting changes
/// through <c>settings.set</c> of that folder only.</remarks>
[Category("Slow")] // Slow by design: the test composes the whole core over a temporary settings folder.
public sealed class StackTraceSettingTests
{
    #region Default off, on, off again

    [Test, Property("Card", "TEST-MSG-STACK-OPT-IN")]
    public async Task StackTraceIsKeptOnlyWhileTheSettingIsOnAndTheLogFileKeepsItAlways()
    {
        using TempFolder folder = new();
        CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        InvalidOperationException first = _Thrown(new InvalidOperationException("first failure"));
        MessageEntry before;
        JsonElement listedBefore;
        MessageEntry whileOn;
        JsonElement listedWhileOn;
        MessageEntry after;
        MessageEntry collapsed;
        int collapsedEntries;
        try
        {
            await TestComposition.AcceptAndLoadAsync(core);

            // Default settings: the entry keeps the exception's type and message, no stack trace, in the hub and in
            // messages.list.
            core.Messages.Emit(MessageType.Error, "stack test", "before", first);
            before = _Entry(core, "before");
            listedBefore = await _ListedAsync(core, "before");

            // Turned on through settings.set: the next thrown exception keeps its stack trace.
            await _SetAsync(core, "true");
            core.Messages.Emit(MessageType.Error, "stack test", "while on", _Thrown(new InvalidOperationException("second failure")));
            core.Messages.Emit(MessageType.Error, "stack test", "before", first);
            whileOn = _Entry(core, "while on");
            listedWhileOn = await _ListedAsync(core, "while on");

            // Turned off again: the next one keeps none, and the equal message still counts on its one entry.
            await _SetAsync(core, "false");
            core.Messages.Emit(MessageType.Error, "stack test", "after", _Thrown(new InvalidOperationException("third failure")));
            core.Messages.Emit(MessageType.Error, "stack test", "before", first);
            after = _Entry(core, "after");
            collapsed = _Entry(core, "before");
            collapsedEntries = core.Messages.Read().Count(static entry => entry.Text == "before");
        }
        finally
        {
            await core.DisposeAsync();
        }

        await Assert.That(before.ExceptionText).IsEqualTo("System.InvalidOperationException: first failure");
        await Assert.That(before.StackTrace).IsNull();
        await Assert.That(listedBefore.GetProperty("exceptionText").GetString()).IsEqualTo("System.InvalidOperationException: first failure");
        await Assert.That(listedBefore.GetProperty("stackTrace").ValueKind).IsEqualTo(JsonValueKind.Null);

        await Assert.That(whileOn.ExceptionText).IsEqualTo("System.InvalidOperationException: second failure");
        await Assert.That(whileOn.StackTrace).StartsWith("   at ");
        await Assert.That(whileOn.StackTrace).Contains(nameof(_Thrown));
        await Assert.That(listedWhileOn.GetProperty("stackTrace").GetString()).IsEqualTo(whileOn.StackTrace);

        await Assert.That(after.ExceptionText).IsEqualTo("System.InvalidOperationException: third failure");
        await Assert.That(after.StackTrace).IsNull();

        await Assert.That(collapsedEntries).IsEqualTo(1);
        await Assert.That(collapsed.Count).IsEqualTo(3);
        await Assert.That(collapsed.StackTrace).IsNull();

        // The log file holds the stack of every exception, whatever the setting was at its arrival.
        string[] lines = [.. Directory.GetFiles(folder.Combine(BaseFolders.Logs)).Order(StringComparer.Ordinal)
            .SelectMany(File.ReadAllLines)];
        foreach (string text in (string[])["before | System.InvalidOperationException: first failure",
            "while on | System.InvalidOperationException: second failure", "after | System.InvalidOperationException: third failure"])
        {
            string line = lines.Single(line => line.Contains("Error stack test: " + text, StringComparison.Ordinal));
            await Assert.That(line).Contains("   at ").Because(text);
            await Assert.That(line).Contains(nameof(_Thrown)).Because(text);
        }
    }

    #endregion

    #region Helpers

    /// <summary>The one entry of the hub with <paramref name="text"/>.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="text">The message text.</param>
    /// <returns>The entry.</returns>
    private static MessageEntry _Entry(CoreComposition core, string text) => core.Messages.Read().Single(entry => entry
        .Text == text);

    /// <summary>The one row of <c>messages.list</c> with <paramref name="text"/>, as an agent reads it.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="text">The message text.</param>
    /// <returns>The row, cloned out of the answer.</returns>
    /// <exception cref="InvalidOperationException">The command was refused.</exception>
    private static async Task<JsonElement> _ListedAsync(CoreComposition core, string text)
    {
        JsonCommandAnswer answer = await core.Commands.Run("messages.list");
        if (!answer.Ok)
        {
            throw new InvalidOperationException(answer.Error?.Message);
        }

        using JsonDocument result = JsonDocument.Parse(answer
            .ResultJson!); // Non-null: an ok answer carries its result.
        return result.RootElement.GetProperty("entries").EnumerateArray().Single(row => row.GetProperty("text").GetString()
            == text).Clone();
    }

    /// <summary>Sets <c>messages.stackTraces</c> through <c>settings.set</c> and applies the application scope, as an
    /// agent does.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="value">The value text, <c>true</c> or <c>false</c>.</param>
    /// <returns>A task.</returns>
    /// <exception cref="InvalidOperationException">A command was refused.</exception>
    private static async Task _SetAsync(CoreComposition core, string value)
    {
        JsonCommandAnswer set = await core.Commands.Run("settings.set",
            Commands.Base.SettingsCommandTests.SetJson("application", BaseSettings.MessagesStackTraces, value));
        JsonCommandAnswer applied = await core.Commands.Run("settings.apply", "{\"scope\":\"application\"}");
        if (!set.Ok || !applied.Ok)
        {
            throw new InvalidOperationException(set.Error?.Message ?? applied.Error?.Message);
        }
    }

    /// <summary>Throws <paramref name="exception"/> and returns it caught, so it carries the frames of this
    /// method.</summary>
    /// <typeparam name="T">The exception type.</typeparam>
    /// <param name="exception">A new exception.</param>
    /// <returns>The same exception with a stack trace.</returns>
    private static T _Thrown<T>(T exception)
        where T : Exception
    {
        try
        {
            throw exception;
        }
        catch (T caught)
        {
            return caught;
        }
    }

    #endregion
}
