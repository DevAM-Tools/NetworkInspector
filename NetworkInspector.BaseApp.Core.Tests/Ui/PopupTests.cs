// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The popup commands: typed refusals, the stack under parallel opens, and the limit.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class PopupCommandTests
{
    /// <summary>Opens <c>sample.rename</c> by command.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="origin">The origin.</param>
    /// <returns>The answer.</returns>
    internal static Task<JsonCommandAnswer> OpenRename(CoreComposition core, CommandOrigin origin = CommandOrigin
        .Mcp) =>
        core.Commands.Run("ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"name\":\"Alpha\"}}", origin);

    /// <summary>The id of an opened popup.</summary>
    /// <param name="answer">The answer of <c>ui.popup.open</c>.</param>
    /// <returns>The id.</returns>
    internal static long IdOf(JsonCommandAnswer answer) =>
        Expect.NotNull(JsonSerializer.Deserialize<PopupOpened>(Expect.NotNull(answer.ResultJson), BaseJson.Options)).Id;

    [Test, Property("Card", "TEST-POPUP-TYPED-INVALID")]
    public async Task TypedPopupRefusals()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        CommandError missing = Expect.Error(await core.Commands.Run("ui.popup.open", "{\"type\":\"sample.missing\"}"));
        await Assert.That(missing.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(missing.Message).Contains("sample.missing");
        CommandError member = Expect.Error(await core.Commands.Run("ui.popup.open", "{\"type\":\"sample.rename\",\"parameters\":{\"nam\":\"Alpha\"}}"));
        await Assert.That(member.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(member.Parameter).IsEqualTo("nam");
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);

        // Answered once, then gone; an open popup refuses a button it does not offer.
        long answered = IdOf(await OpenRename(core));
        string answer = Invariant($"{{\"id\":{answered},\"button\":\"OK\",\"values\":{{\"name\":\"Beta\"}}}}");
        await Assert.That((await core.Commands.Run("ui.popup.answer", answer)).Ok).IsTrue();
        CommandError again = Expect.Error(await core.Commands.Run("ui.popup.answer", answer));
        await Assert.That(again.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(again.Message).IsEqualTo(Invariant($"Popup {answered} is not open."));
        long open = IdOf(await OpenRename(core));
        CommandError button = Expect.Error(await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{open},\"button\":\"Delete\"}}")));
        await Assert.That(button.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(button.Parameter).IsEqualTo("button");
        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([open]);
    }

    [Test, Property("Card", "TEST-POPUP-STACK-CONCURRENT")]
    public async Task ParallelOpensStopAtTheLimit()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride(
            BaseAppLimits.UiPopupsOpen.Key, "32")]);
        Task<JsonCommandAnswer>[] runs = [.. Enumerable.Range(0, 8).SelectMany(_ => Enumerable.Range(0, 10)).Select(_ =>
            Task.Run(() => OpenRename(core)))];
        JsonCommandAnswer[] answers = await Task.WhenAll(runs);
        long[] ids = [.. answers.Where(static answer => answer.Ok).Select(IdOf)];
        await Assert.That(ids.Length).IsEqualTo(32);
        await Assert.That(ids.Distinct().Count()).IsEqualTo(32);
        await Assert.That(answers.Count(static answer => !answer.Ok && answer.Error?.Code == CommandErrorCode
            .LimitExceeded)).IsEqualTo(48);
        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo(ids);
    }

    [Test, Property("Card", "TEST-POPUP-LIMIT-OPEN")]
    public async Task PopupsOpenAtOverOffAndDefault()
    {
        using TempFolder folder = new();
        RunOverride[] limitThree = [new RunOverride(BaseAppLimits.UiPopupsOpen.Key, "3")];
        await using (CoreComposition three = await new SampleUi().OpenAsync(folder.Combine("three"), overrides: limitThree))
        {
            for (int i = 0; i < 3; i++)
            {
                await Assert.That((await OpenRename(three)).Ok).IsTrue();
            }

            CommandError over = Expect.Error(await OpenRename(three));
            await Assert.That(over.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
            await Assert.That(over.Message).Contains(BaseAppLimits.UiPopupsOpen.Key);
            await Assert.That(over.Message).Contains("4 popups");
        }

        await using (CoreComposition off = await new SampleUi().OpenAsync(folder.Combine("off"), overrides: [
            new RunOverride(BaseAppLimits.UiPopupsOpen.Key, "off")]))
        {
            for (int i = 0; i < 40; i++)
            {
                await Assert.That((await OpenRename(off)).Ok).IsTrue();
            }
        }

        await using CoreComposition unset = await new SampleUi().OpenAsync(folder.Combine("unset"));
        for (int i = 0; i < 32; i++)
        {
            await Assert.That((await OpenRename(unset)).Ok).IsTrue();
        }

        await Assert.That(Expect.Error(await OpenRename(unset)).Code).IsEqualTo(CommandErrorCode.LimitExceeded);
    }
}

/// <summary>The popup service: handles, cancel, checks, and waits.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class PopupServiceTests
{
    [Test]
    public async Task OpenOutsideHandlerThrows()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        _ = Assert.Throws<InvalidOperationException>(() => core.Popups.TryOpen(SampleUi.Rename, new RenameParameters(
            "a"), out _, out _));
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    [Test]
    public async Task APopupStillOpenAtShutdownAnswersNotAnswered()
    {
        using TempFolder folder = new();
        CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        PopupId id = new(PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core)));
        Task<PopupAnswer> waiting = core.Popups.WaitAsync(id, CancellationToken.None);

        await core.DisposeAsync();
        PopupAnswer answer = await waiting.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(answer.Answered).IsFalse();
        await Assert.That(answer.Id).IsEqualTo(id);
    }

    [Test]
    public async Task CancelCompletesWaitNotAnswered()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long id = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));
        Task<PopupAnswer> wait = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);
        await Assert.That((await core.Commands.Run("ui.popup.cancel", Invariant($"{{\"id\":{id}}}"))).Ok).IsTrue();
        PopupAnswer answer = await wait.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(answer.Answered).IsFalse();
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    [Test]
    public async Task CheckAnswerRefusalKeepsPopupOpen()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long id = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));
        CommandError empty = Expect.Error(await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"\"}}}}")));
        await Assert.That(empty.Message).IsEqualTo("The name must not be empty.");
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(1);
        Task<PopupAnswer> wait = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);
        await Assert.That((await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"B\"}}}}"))).Ok).IsTrue();
        PopupAnswer answer = await wait.WaitAsync(TimeSpan.FromSeconds(30));
        await Assert.That(answer.Answered).IsTrue();
        await Assert.That(answer.ValuesJson).IsEqualTo("{\"name\":\"B\"}");
    }

    [Test]
    public async Task WaitAsyncOfClosedIdIsNotAnswered()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        PopupAnswer answer = await core.Popups.WaitAsync(new PopupId(99), CancellationToken.None);
        await Assert.That(answer.Answered).IsFalse();
    }
}

/// <summary>The page of each popup: the defaults per origin, an explicit page and its refusals, the gate of no page,
/// the cancel of a
/// removed page's popups, and one limit over every page.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class PopupPageTests
{
    #region Helpers

    /// <summary>Opens <c>sample.rename</c> on a named page.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="page">The page id.</param>
    /// <returns>The answer.</returns>
    private static Task<JsonCommandAnswer> _OpenOn(CoreComposition core, string page) =>
        core.Commands.Run("ui.popup.open", Invariant($"{{\"type\":\"sample.rename\",\"parameters\":{{\"name\":\"Alpha\"}},\"page\":\"{page}\"}}"));

    /// <summary>The page of the open popup with an id.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="id">The popup id.</param>
    /// <returns>The page, or null for a gate.</returns>
    private static string? _PageOf(CoreComposition core, long id) => core.Popups.Stack.Value.Stack.Single(popup => popup
        .Id.Value == id).Page;

    /// <summary>Runs an action as if inside a changing command handler of an origin (the async-local scope of the
    /// pipeline).</summary>
    /// <param name="origin">The origin of the pretended command.</param>
    /// <param name="action">The action.</param>
    private static void _InHandler(CommandOrigin origin, Action action)
    {
        CommandScope? before = CommandScope.Current.Value;
        CommandScope.Current.Value = new CommandScope("app", "test.change", CommandKind.Change, null, origin);
        try
        {
            action();
        }
        finally
        {
            CommandScope.Current.Value = before;
        }
    }

    /// <summary>Composes the sample UI with two removable pages of the owner <c>Test</c>: <c>extra</c> and
    /// <c>other</c>.</summary>
    /// <param name="folder">The settings folder.</param>
    /// <param name="overrides">The run overrides.</param>
    /// <returns>The accepted composition.</returns>
    private static async Task<CoreComposition> _WithPagesAsync(string folder, IReadOnlyList<RunOverride>? overrides =
        null)
    {
        CoreComposition core = await new SampleUi().BuildAsync(folder, overrides: overrides,
            configure: static builder =>
        {
            foreach (string id in (string[])["extra", "other"])
            {
                if (!builder.Pages.TryAdd(new PageDeclaration(id, LocalText.Fixed(id), "file", MenuPlace.Application, 5,
                    false, null, "Test"), out string? problem))
                {
                    throw new InvalidOperationException(problem);
                }
            }
        });
        await TestComposition.AcceptAndLoadAsync(core);
        return core;
    }

    #endregion

    #region Default page

    [Test]
    public async Task UiOriginOpensOnTheOpenPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"jobs\"}", CommandOrigin.Ui)).Ok).IsTrue();

        long id = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core, CommandOrigin.Ui));

        await Assert.That(_PageOf(core, id)).IsEqualTo("jobs");
    }

    [Test]
    [Arguments(CommandOrigin.Rest)]
    [Arguments(CommandOrigin.Mcp)]
    [Arguments(CommandOrigin.Cli)]
    public async Task OtherOriginsOpenOnTheStartPage(CommandOrigin origin)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"jobs\"}", CommandOrigin.Ui)).Ok).IsTrue();

        long id = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core, origin));

        await Assert.That(_PageOf(core, id)).IsEqualTo(core.Pages.StartPage);
        await Assert.That(core.Pages.StartPage).IsEqualTo(BasePages.WelcomeId);
    }

    [Test]
    public async Task TypedOpenTakesThePageOfTheScopeOrigin()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"jobs\"}", CommandOrigin.Ui)).Ok).IsTrue();
        PopupHandle<RenameResult>? fromUi = null;
        PopupHandle<RenameResult>? fromPlugin = null;

        _InHandler(CommandOrigin.Ui, () => _ = core.Popups.TryOpen(SampleUi.Rename, new RenameParameters("a"),
            out fromUi, out _));
        _InHandler(CommandOrigin.Plugin, () => _ = core.Popups.TryOpen(SampleUi.Rename, new RenameParameters("b"),
            out fromPlugin, out _));

        await Assert.That(_PageOf(core, Expect.NotNull(fromUi).Id.Value)).IsEqualTo("jobs");
        await Assert.That(_PageOf(core, Expect.NotNull(fromPlugin).Id.Value)).IsEqualTo(BasePages.WelcomeId);
    }

    [Test]
    public async Task UiOriginWithARemovedOpenPageTakesTheStartPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _WithPagesAsync(folder.Path);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"extra\"}", CommandOrigin.Ui)).Ok).IsTrue();
        PopupHandle<RenameResult>? handle = null;

        // The removal queues the return to the start page; the open in the same handler still sees the removed page as
        // open.
        _InHandler(CommandOrigin.Ui, () =>
        {
            _ = core.Pages.TryRemove("extra", "Test", out _);
            _ = core.Popups.TryOpen(SampleUi.Rename, new RenameParameters("a"), out handle, out _);
        });

        await Assert.That(_PageOf(core, Expect.NotNull(handle).Id.Value)).IsEqualTo(BasePages.WelcomeId);
    }

    #endregion

    #region Explicit page

    [Test]
    public async Task ExplicitPageIsTheStamp()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        long id = PopupCommandTests.IdOf(await _OpenOn(core, "counter"));

        await Assert.That(_PageOf(core, id)).IsEqualTo("counter");
    }

    [Test]
    public async Task UnknownPageIsRefusedNamingPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        CommandError refused = Expect.Error(await _OpenOn(core, "nowhere"));
        CommandError navigate = Expect.Error(await core.Commands.Run("ui.navigate", "{\"page\":\"nowhere\"}", CommandOrigin.Ui));

        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.Parameter).IsEqualTo("page");
        await Assert.That(refused.Message).StartsWith("Unknown page 'nowhere'. Pages: counter, welcome, messages,");
        await Assert.That(refused.Message).IsEqualTo(navigate.Message);
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    [Test]
    public async Task HiddenPageIsRefusedNamingPage()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, configure: static builder =>
            builder.Pages.Hide("commands"));
        await TestComposition.AcceptAndLoadAsync(core);

        CommandError refused = Expect.Error(await _OpenOn(core, "commands"));

        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.Parameter).IsEqualTo("page");
        await Assert.That(refused.Message).StartsWith("Unknown page 'commands'.");
        await Assert.That(refused.Message).DoesNotContain(", commands");
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PageLongerThanSixtyFourCharactersIsRefusedBeforeTheLookup()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        CommandError atLimit = Expect.Error(await _OpenOn(core, new string('a', 64)));
        CommandError above = Expect.Error(await _OpenOn(core, new string('a', 65)));

        await Assert.That(atLimit.Message).StartsWith("Unknown page 'a");
        await Assert.That(above.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(above.Parameter).IsEqualTo("page");
        await Assert.That(above.Message).IsEqualTo("The parameter page holds 65 characters; the most is 64.");
    }

    #endregion

    #region Gates and the limit

    /// <summary>The close question of the tests.</summary>
    private static readonly CloseQuestionParameters _Close = new("Close Sample?", [], [], ["The open page"]);

    [Test]
    public async Task CloseQuestionOutsideACommandHasNoPageAndOutlivesARemoval()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _WithPagesAsync(folder.Path);

        bool asked = core.Popups.TryAskToClose(_Close, out PopupHandle<CloseQuestionResult>? question, out _);
        CommandScope? after = CommandScope.Current.Value;
        _InHandler(CommandOrigin.Ui, () => _ = core.Pages.TryRemove("extra", "Test", out _));

        PopupHandle<CloseQuestionResult> open = Expect.NotNull(question);

        await Assert.That(asked).IsTrue();
        await Assert.That(after).IsNull();
        await Assert.That(_PageOf(core, open.Id.Value)).IsNull();
        await Assert.That(open.Result.IsCompleted).IsFalse();
    }

    [Test]
    public async Task SecondCloseRequestGetsTheSameQuestionAndANewOneAfterTheAnswer()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        _ = core.Popups.TryAskToClose(_Close, out PopupHandle<CloseQuestionResult>? asked, out _);
        _ = core.Popups.TryAskToClose(_Close, out PopupHandle<CloseQuestionResult>? second, out _);
        PopupHandle<CloseQuestionResult> first = Expect.NotNull(asked);
        long id = first.Id.Value;

        string answer = Invariant($"{{\"id\":{id},\"button\":\"{BasePopups.CloseButton}\",\"values\":{{}}}}");
        await Assert.That((await core.Commands.Run("ui.popup.answer", answer)).Ok).IsTrue();
        PopupOutcome<CloseQuestionResult> outcome = await first.Result.WaitAsync(TimeSpan.FromSeconds(10));
        _ = core.Popups.TryAskToClose(_Close, out PopupHandle<CloseQuestionResult>? third, out _);

        await Assert.That(second).IsSameReferenceAs(first);
        await Assert.That(outcome.Answered).IsTrue();
        await Assert.That(outcome.Button).IsEqualTo(BasePopups.CloseButton);
        await Assert.That(Expect.NotNull(third).Id.Value).IsGreaterThan(id);
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ParallelCloseRequestsLeaveOneQuestion()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        long[] ids = await Task.WhenAll(Enumerable.Repeat(core, 8).Select(static composition => Task.Run(() =>
            composition.Popups.TryAskToClose(_Close, out PopupHandle<CloseQuestionResult>? question, out _)
                ? question.Id.Value
                : -1)));

        await Assert.That(ids.Distinct().Count()).IsEqualTo(1);
        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([ids[
            0]]);
    }

    [Test]
    public async Task CloseQuestionAtTheLimitIsRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride(
            BaseAppLimits.UiPopupsOpen.Key, "1")]);
        await Assert.That((await _OpenOn(core, "counter")).Ok).IsTrue();

        bool asked = core.Popups.TryAskToClose(_Close, out _, out CommandError? refused);

        await Assert.That(asked).IsFalse();
        await Assert.That(refused?.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(refused?.Message).Contains("2 popups");
    }

    [Test]
    public async Task LimitCountsThePopupsOfEveryPageAndTheCloseQuestion()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride(
            BaseAppLimits.UiPopupsOpen.Key, "3")]);
        await Assert.That((await _OpenOn(core, "counter")).Ok).IsTrue();
        await Assert.That((await _OpenOn(core, "jobs")).Ok).IsTrue();
        bool asked = core.Popups.TryAskToClose(_Close, out _, out _);

        CommandError over = Expect.Error(await _OpenOn(core, "messages"));

        await Assert.That(asked).IsTrue();
        await Assert.That(over.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(over.Message).Contains("4 popups");
    }

    [Test]
    public async Task NullCloseQuestionThrows()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        _ = Assert.Throws<ArgumentNullException>(() => core.Popups.TryAskToClose(null!, out _, out _));

        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    #endregion

    #region Removed page

    [Test]
    public async Task RemovalInsideACommandCancelsOnlyThatPagesPopups()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _WithPagesAsync(folder.Path);
        long first = PopupCommandTests.IdOf(await _OpenOn(core, "extra"));
        long kept = PopupCommandTests.IdOf(await _OpenOn(core, "other"));
        long second = PopupCommandTests.IdOf(await _OpenOn(core, "extra"));
        Task<PopupAnswer> firstWait = core.Popups.WaitAsync(new PopupId(first), CancellationToken.None);
        Task<PopupAnswer> keptWait = core.Popups.WaitAsync(new PopupId(kept), CancellationToken.None);
        Task<PopupAnswer> secondWait = core.Popups.WaitAsync(new PopupId(second), CancellationToken.None);
        await Assert.That((await core.Commands.Run("ui.navigate", "{\"page\":\"extra\"}", CommandOrigin.Ui)).Ok).IsTrue();
        PopupHandle<RenameResult>? typed = null;
        _InHandler(CommandOrigin.Ui, () => _ = core.Popups.TryOpen(SampleUi.Rename, new RenameParameters("t"), out typed,
            out _));

        // The remover is a changing command: the cancel is done when the removal returns.
        _InHandler(CommandOrigin.Ui, () => _ = core.Pages.TryRemove("extra", "Test", out _));

        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([kept]);
        bool firstDone = firstWait.IsCompletedSuccessfully;
        bool secondDone = secondWait.IsCompletedSuccessfully;
        await Assert.That(firstDone).IsTrue();
        await Assert.That(secondDone).IsTrue();
        await Assert.That((await firstWait).Answered).IsFalse();
        await Assert.That((await secondWait).Answered).IsFalse();
        await Assert.That((await Expect.NotNull(typed).Result.WaitAsync(TimeSpan.FromSeconds(10))).Answered).IsFalse();
        await Assert.That(keptWait.IsCompleted).IsFalse();
    }

    [Test]
    public async Task RemovalOutsideACommandCancelsThroughTheAnswerLoop()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _WithPagesAsync(folder.Path);
        long id = PopupCommandTests.IdOf(await _OpenOn(core, "extra"));
        long kept = PopupCommandTests.IdOf(await _OpenOn(core, "other"));
        Task<PopupAnswer> wait = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);

        await Assert.That(core.Pages.TryRemove("extra", "Test", out _)).IsTrue();
        PopupAnswer answer = await wait.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(answer.Answered).IsFalse();
        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([kept]);
        await Assert.That(core.Messages.Read().Where(static entry => entry.Type == MessageType.Error)).IsEmpty();
    }

    [Test]
    public async Task AddedPageCancelsNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await _WithPagesAsync(folder.Path);
        long id = PopupCommandTests.IdOf(await _OpenOn(core, "extra"));

        await Assert.That(core.Pages.TryAdd(new PageDeclaration("late", LocalText.Fixed("Late"), "file", MenuPlace.Application, 9,
            false, null, "Test"),
            out _)).IsTrue();

        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([id]);
    }

    #endregion
}

/// <summary>The guard of a plugin popup's answer check.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core and loads a plugin.
[NotInParallel("HangingGate")]
public sealed class PopupAnswerCheckGuardTests
{
    [Test]
    public async Task ThrowingCheckFailsTheAnswerAndKeepsThePopupOpen()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.ComposeWithAsync(folder.Path, static kinds => kinds
            .AddBuiltIn<ThrowingContributionsPlugin>());
        await TestComposition.AcceptAndLoadAsync(core);
        long id = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"throwing.popup\"}"));
        CommandError failed = Expect.Error(await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\"}}")));
        await Assert.That(failed.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(failed.Message).IsEqualTo("The answer check of throwing.popup failed: see the Messages page");
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(1);

        // A disabled plugin's popup refuses the answer with the disabled text.
        core.Parts.Runtime.Containment.MarkDisabled("Test.ThrowingContributions", "the test disabled it");
        CommandError disabled = Expect.Error(await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\"}}")));
        await Assert.That(disabled.Message).StartsWith("plugin Throwing Contributions Plugin is disabled: ");
    }

    [Test]
    public async Task SecondAttachThrows()
    {
        PopupType<RenameParameters, RenameResult> popup = new("test.attach", LocalText.Fixed("Attach"), "Test");
        PluginContainment containment = new(TestLimits.Live(PluginLimits.AbandonedCalls), TestLimits.Live(PluginLimits
            .CallTimeout),
            PluginLimitTexts.WithChangeHint(BaseAppLimits.ChangeHint), new MessageHub(TimeProvider.System, TestLimits
                .Live(BaseAppLimits.MessagesEntries),
                TestLimits.Live(BaseAppLimits.MessagesTextSize), null), static name => name);
        popup.AttachContainment(containment, "Test.A");
        popup.AttachContainment(containment, "Test.A");
        _ = Assert.Throws<InvalidOperationException>(() => popup.AttachContainment(containment, "Test.B"));
        await Assert.That(popup.Buttons).IsEquivalentTo(["OK"]);
    }
}

/// <summary>Widget popups: one per widget, the refusal of a second, the cancel with the widget, and the checks of the
/// widget id.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class PopupWidgetTests
{
    #region Helpers

    /// <summary>Opens <c>sample.rename</c> as a widget popup of a widget.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="widget">The widget id.</param>
    /// <returns>The answer.</returns>
    internal static Task<JsonCommandAnswer> OpenOn(CoreComposition core, long widget) =>
        core.Commands.Run("ui.popup.open", Invariant($"{{\"type\":\"sample.rename\",\"parameters\":{{\"name\":\"Alpha\"}},\"widget\":{widget}}}"));

    /// <summary>The widget popups of a widget in the shared stack.</summary>
    /// <param name="core">The composition.</param>
    /// <param name="widget">The widget id.</param>
    /// <returns>The popup ids.</returns>
    private static long[] _PopupsOf(CoreComposition core, long widget)
    {
        string id = widget.ToString(CultureInfo.InvariantCulture);
        return [.. core.Popups.Stack.Value.Stack.Where(popup => popup.WidgetId == id).Select(static popup => popup.Id
            .Value)];
    }

    #endregion

    [Test, Property("Card", "TEST-POPUP-WIDGET-ONE")]
    public async Task OneWidgetPopupPerWidget()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long b = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long[] before = _PopupsOf(core, a);

        JsonCommandAnswer first = await OpenOn(core, a);
        JsonCommandAnswer second = await OpenOn(core, a);
        JsonCommandAnswer other = await OpenOn(core, b);

        await Assert.That(before).IsEmpty();
        await Assert.That(first.Ok).IsTrue();
        long firstId = PopupCommandTests.IdOf(first);
        CommandError refused = Expect.Error(second);
        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(refused.Message).IsEqualTo(Invariant($"Widget {a} already shows popup {firstId} (sample.rename)."));
        await Assert.That(other.Ok).IsTrue();
        await Assert.That(_PopupsOf(core, a)).IsEquivalentTo([firstId]);
        await Assert.That(_PopupsOf(core, b)).IsEquivalentTo([PopupCommandTests.IdOf(other)]);
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(2);
    }

    #region Uniqueness

    [Test]
    public async Task ANewOpenSucceedsAfterTheCancel()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long first = PopupCommandTests.IdOf(await OpenOn(core, a));

        await Assert.That((await core.Commands.Run("ui.popup.cancel", Invariant($"{{\"id\":{first}}}"))).Ok).IsTrue();
        JsonCommandAnswer again = await OpenOn(core, a);

        await Assert.That(again.Ok).IsTrue();
        await Assert.That(_PopupsOf(core, a)).IsEquivalentTo([PopupCommandTests.IdOf(again)]);
    }

    [Test]
    public async Task ParallelOpensOnOneWidgetLeaveOnePopup()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));

        JsonCommandAnswer[] answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => OpenOn(core,
            a))));

        await Assert.That(answers.Count(static answer => answer.Ok)).IsEqualTo(1);
        await Assert.That(answers.Count(static answer => answer.Error?.Code == CommandErrorCode.InvalidState))
            .IsEqualTo(7);
        await Assert.That(_PopupsOf(core, a).Length).IsEqualTo(1);
    }

    [Test]
    public async Task WidgetPopupsCountTowardTheOneLimit()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path, overrides: [new RunOverride(
            BaseAppLimits.UiPopupsOpen.Key, "2")]);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long b = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        _ = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));
        _ = PopupCommandTests.IdOf(await OpenOn(core, a));

        CommandError over = Expect.Error(await OpenOn(core, b));

        await Assert.That(over.Code).IsEqualTo(CommandErrorCode.LimitExceeded);
        await Assert.That(over.Message).Contains("3 popups");
    }

    #endregion

    #region Widget checks and the page

    [Test]
    public async Task AWidgetOutsideTheLayoutIsRefused()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        CommandError missing = Expect.Error(await OpenOn(core, 42));
        CommandError zero = Expect.Error(await OpenOn(core, 0));

        await Assert.That(missing.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(missing.Parameter).IsEqualTo("widget");
        await Assert.That(missing.Message).IsEqualTo("Widget 42 does not exist.");
        await Assert.That(zero.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(zero.Parameter).IsEqualTo("widget");
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AWidgetPopupTakesTheNamedPageOrTheDefault()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long b = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));

        long named = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open",
            Invariant($"{{\"type\":\"sample.rename\",\"parameters\":{{\"name\":\"A\"}},\"widget\":{a},\"page\":\"counter\"}}")));
        long unnamed = PopupCommandTests.IdOf(await OpenOn(core, b));

        await Assert.That(core.Popups.Stack.Value.Stack.Single(popup => popup.Id.Value == named).Page).IsEqualTo("counter");
        await Assert.That(core.Popups.Stack.Value.Stack.Single(popup => popup.Id.Value == unnamed).Page).IsEqualTo(core
            .Pages.StartPage);
    }

    #endregion

    #region Cancel with the widget

    [Test]
    public async Task CloseCancelsOnlyTheWidgetsPopup()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long b = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long ofA = PopupCommandTests.IdOf(await OpenOn(core, a));
        long ofB = PopupCommandTests.IdOf(await OpenOn(core, b));
        long page = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));
        Task<PopupAnswer> opener = core.Popups.WaitAsync(new PopupId(ofA), CancellationToken.None);

        JsonCommandAnswer dry = await core.Commands.Run("widget.close", Invariant($"{{\"widget\":{a}}}"), CommandOrigin.Mcp,
            new CommandCallOptions(Confirm: true, DryRun: true));
        long[] afterDry = _PopupsOf(core, a);
        JsonCommandAnswer close = await core.Commands.Run("widget.close", Invariant($"{{\"widget\":{a}}}"), CommandOrigin.Mcp,
            new CommandCallOptions(Confirm: true));
        PopupAnswer answer = await opener.WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(dry.Ok).IsTrue();
        await Assert.That(afterDry).IsEquivalentTo([ofA]);
        await Assert.That(close.Ok).IsTrue();
        await Assert.That(answer.Answered).IsFalse();
        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([ofB,
            page]);
    }

    [Test]
    public async Task ResetCancelsTheWidgetPopupsAndKeepsPagePopups()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long ofA = PopupCommandTests.IdOf(await OpenOn(core, a));
        long page = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));

        JsonCommandAnswer dry = await core.Commands.Run("dashboard.reset", "{}", CommandOrigin.Mcp, new CommandCallOptions(Confirm: true,
            DryRun: true));
        long[] afterDry = _PopupsOf(core, a);
        JsonCommandAnswer reset = await core.Commands.Run("dashboard.reset", "{}", CommandOrigin.Mcp, new CommandCallOptions(
            Confirm: true));

        await Assert.That(dry.Ok).IsTrue();
        await Assert.That(afterDry).IsEquivalentTo([ofA]);
        await Assert.That(reset.Ok).IsTrue();
        await Assert.That(core.Popups.Stack.Value.Stack.Select(static popup => popup.Id.Value)).IsEquivalentTo([page]);
    }

    [Test]
    public async Task APopupOfAHiddenWidgetStaysUntilShutdown()
    {
        using TempFolder folder = new();
        SampleUi.WriteState(folder.Path, """
            {"formatVersion":1,"page":{"id":"welcome","parameters":null},"dashboard":[
            {"widget":2,"type":"testplugins.gauge","share":1.0,"placement":"docked","state":{"needle":42}}],"parts":{}}
            """);
        CoreComposition core = await new SampleUi().OpenAsync(folder.Path, StartMode.Web);
        long hidden = PopupCommandTests.IdOf(await OpenOn(core, 2));
        Task<PopupAnswer> opener = core.Popups.WaitAsync(new PopupId(hidden), CancellationToken.None);
        bool openBeforeShutdown = !opener.IsCompleted && _PopupsOf(core, 2).Length == 1;

        await core.DisposeAsync();
        PopupAnswer answer = await opener.WaitAsync(TimeSpan.FromSeconds(10));

        await Assert.That(openBeforeShutdown).IsTrue();
        await Assert.That(answer.Answered).IsFalse();
    }

    [Test]
    public async Task CancelForWidgetOutsideAHandlerThrows()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);

        _ = Assert.Throws<InvalidOperationException>(() => core.Popups.CancelForWidget(new WidgetId(1)));

        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(0);
    }

    [Test]
    public async Task WaitAsyncOfAnAnsweredIdCompletesAtOnce()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long a = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        long id = PopupCommandTests.IdOf(await OpenOn(core, a));
        await Assert.That((await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"B\"}}}}"))).Ok).IsTrue();

        Task<PopupAnswer> late = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);

        await Assert.That(late.IsCompleted).IsTrue();
        await Assert.That((await late).Answered).IsFalse();
    }

    #endregion
}
