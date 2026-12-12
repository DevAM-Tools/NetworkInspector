// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The values of the answer-command popup.</summary>
/// <param name="Name">The name.</param>
public sealed record ApplyResult(string Name);

/// <summary>Popup answers: the check keeps the popup, the answer command runs after the close with the answerer's
/// origin.</summary>
[Category("Slow")] // Slow by design: every test composes the whole core.
public sealed class PopupAnswerTests
{
    /// <summary>The command an accepted answer runs: it records the origin.</summary>
    private static readonly CommandDefinition<ApplyResult, Done> _Apply = new("test.popup.apply", "Applies a popup answer.", CommandKind.Change);

    /// <summary>The command a refused run uses.</summary>
    private static readonly CommandDefinition<ApplyResult, Done> _Refuse = new("test.popup.refuse", "Refuses every answer.", CommandKind.Change);

    /// <summary>A popup whose answer runs <see cref="_Apply"/>.</summary>
    private static readonly PopupType<RenameParameters, ApplyResult> _Applied = new("test.applied", LocalText.Fixed("Applied"), SampleUi
        .Owner, ["OK"],
        _Apply);

    /// <summary>A popup whose answer runs <see cref="_Refuse"/>.</summary>
    private static readonly PopupType<RenameParameters, ApplyResult> _Refused = new("test.refused", LocalText.Fixed("Refused"), SampleUi
        .Owner, ["OK"],
        _Refuse);

    [Test]
    public async Task CheckRefusalKeepsThePopupAndWaitEndsOnCancelAndUnknownId()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        long id = PopupCommandTests.IdOf(await PopupCommandTests.OpenRename(core));
        Task<PopupAnswer> wait = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);

        CommandError refused = Expect.Error(await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"\"}}}}")));
        bool stillOpen = core.Popups.Stack.Value.Stack.Any(popup => popup.Id.Value == id);
        await Assert.That((await core.Commands.Run("ui.popup.cancel", Invariant($"{{\"id\":{id}}}"))).Ok).IsTrue();
        PopupAnswer cancelled = await wait.WaitAsync(TimeSpan.FromSeconds(5));
        PopupAnswer unknown = await core.Popups.WaitAsync(new PopupId(999_999), CancellationToken.None);

        await Assert.That(refused.Parameter).IsEqualTo("name");
        await Assert.That(stillOpen).IsTrue();
        await Assert.That(cancelled.Answered).IsFalse();
        await Assert.That(unknown.Answered).IsFalse();
    }

    [Test]
    public async Task AnswerCommandRunsAfterTheCloseWithTheAnswerersOrigin()
    {
        using TempFolder folder = new();
        TaskCompletionSource<(CommandOrigin Origin, string Name, int StackCount)> ran = new(TaskCreationOptions
            .RunContinuationsAsynchronously);
        CoreComposition? composed = null;
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, configure: builder =>
        {
            _ = builder.Popups.TryAdd(_Applied, out _);
            builder.Commands.Add(_Apply, (parameters, context) =>
            {
                _ = ran.TrySetResult((context.Origin, parameters.Name, composed!.Popups.Stack.Value.Stack.Count));
                return ValueTask.FromResult(CommandResult.Ok<Done>(new()));
            }, SampleUi.Owner);
        });
        composed = core;
        await TestComposition.AcceptAndLoadAsync(core);
        long id = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"test.applied\",\"parameters\":{\"name\":\"A\"}}"));

        JsonCommandAnswer answered = await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"B\"}}}}"),
            CommandOrigin.Rest);
        (CommandOrigin origin, string name, int stack) = await ran.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await Assert.That(answered.Ok).IsTrue();
        await Assert.That(origin).IsEqualTo(CommandOrigin.Rest);
        await Assert.That(name).IsEqualTo("B");
        await Assert.That(stack).IsEqualTo(0);
    }

    [Test]
    public async Task RefusedAnswerCommandIsOneError()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path, configure: builder =>
        {
            _ = builder.Popups.TryAdd(_Refused, out _);
            builder.Commands.Add(_Refuse, static (_, _) =>
                ValueTask.FromResult(CommandResult.Fail<Done>(new CommandError(CommandErrorCode.InvalidState, "refused on purpose"))),
                    SampleUi.Owner);
        });
        await TestComposition.AcceptAndLoadAsync(core);
        TaskCompletionSource errored = new(TaskCreationOptions.RunContinuationsAsynchronously);
        core.Messages.Changed += (_, _) =>
        {
            if (core.Messages.Read().Any(static entry => entry.Text.Contains("test.popup.refuse", StringComparison.Ordinal)))
            {
                errored.TrySetResult();
            }
        };
        long id = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"test.refused\",\"parameters\":{\"name\":\"A\"}}"));

        await Assert.That((await core.Commands.Run("ui.popup.answer", Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"B\"}}}}"))).Ok).IsTrue();
        await errored.Task.WaitAsync(TimeSpan.FromSeconds(5));
        MessageEntry[] errors = [.. core.Messages.Read()
            .Where(static entry => entry.Type == MessageType.Error && entry.Text.Contains("test.popup.refuse", StringComparison
                .Ordinal))];

        await Assert.That(errors.Length).IsEqualTo(1);
        await Assert.That(errors[0].Text).IsEqualTo("The answer of popup test.refused could not run test.popup.refuse: refused on purpose");
    }

    [Test, Property("Card", "TEST-POPUP-TYPED-INVALID")]
    public async Task SerializationFailureOnAnswerKeepsPopupOpenAndAllowsCancel()
    {
        PopupType<NoParameters, UnwritableAnswerResult> brokenPopup = new("test.unwritable",
            LocalText.Fixed("Unwritable"), SampleUi.Owner, ["OK"]);
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path,
            configure: builder => _ = builder.Popups.TryAdd(brokenPopup, out _));
        await TestComposition.AcceptAndLoadAsync(core);

        long id = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"test.unwritable\"}"));
        Task<PopupAnswer> wait = core.Popups.WaitAsync(new PopupId(id), CancellationToken.None);

        CommandError failed = Expect.Error(await core.Commands.Run("ui.popup.answer",
            Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"ok\"}}}}")));
        bool stillOpen = core.Popups.Stack.Value.Stack.Any(popup => popup.Id.Value == id);
        JsonCommandAnswer cancelled = await core.Commands.Run("ui.popup.cancel", Invariant($"{{\"id\":{id}}}"));
        PopupAnswer outcome = await wait.WaitAsync(TimeSpan.FromSeconds(5));

        await Assert.That(failed.Code).IsEqualTo(CommandErrorCode.Failed);
        await Assert.That(stillOpen).IsTrue();
        await Assert.That(cancelled.Ok).IsTrue();
        await Assert.That(outcome.Answered).IsFalse();
    }
}

/// <summary>A popup result that reads valid JSON but throws when serialized back to JSON.</summary>
/// <param name="Name">The name.</param>
public sealed record UnwritableAnswerResult(
    [property: JsonConverter(typeof(WriteFailingConverter))] string Name);

/// <summary>Converter that reads a string cleanly but throws on write.</summary>
internal sealed class WriteFailingConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? value = reader.GetString();
        return value is null
            ? string.Empty
            : value;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        throw new InvalidOperationException("write boom");
}

/// <summary>The fields of an option form.</summary>
/// <param name="Name">The name.</param>
/// <param name="StartValue">The start value.</param>
public sealed record FormResult(string Name, long StartValue);

/// <summary>Option form sessions and checks: key → property, the Settings sentence, edits, result JSON.</summary>
public sealed class OptionFormSessionTests
{
    /// <summary>Declares the two fields.</summary>
    /// <param name="registrar">The registrar.</param>
    internal static void Declare(SettingsRegistrar registrar)
    {
        registrar.RegisterGroup("form", "Form", "The form.");
        _ = registrar.RegisterStringSetting("form.counter.name", "Name", "form", string.Empty, "The name.");
        _ = registrar.RegisterSetting(Setting.I64("form.counter.startValue", "Start value", "form", 0, 0, 1_000_000, "The start."));
    }

    /// <summary>The form type.</summary>
    internal static OptionFormType<FormResult> Form { get; } = new("test.form", LocalText.Fixed("Form"), SampleUi.Owner, Declare);

    [Test]
    public async Task KeysMapToPropertiesAndEditsShow()
    {
        using OptionFormSession session = OptionFormSession.Open(Form, new OptionFormParameters("{\"name\":\"Start\"}"));
        bool clean = session.HasEdits;
        bool set = session.TrySet("form.counter.startValue", "10", out _);
        bool named = session.TrySet("form.counter.name", "Gamma", out _);
        string json = session.ResultJson();
        IReadOnlyList<SettingRow> rows = session.Rows();

        await Assert.That(clean).IsFalse();
        await Assert.That(set && named).IsTrue();
        await Assert.That(session.HasEdits).IsTrue();
        await Assert.That(json).IsEqualTo("{\"name\":\"Gamma\",\"startValue\":10}");
        await Assert.That(rows.Select(static row => row.Key)).IsEquivalentTo(["form.counter.name", "form.counter.startValue"], CollectionOrdering.Matching);
        await Assert.That(rows[1].State).IsEqualTo(SettingRowState.Edited);
    }

    [Test]
    [Category("Slow")] // Slow by design: composes the core once.
    public async Task ProblemIsTheSettingsServiceSentence()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path, static builder =>
            builder.Settings.Add(SettingScopeId.Application, SampleUi.Owner, Declare));
        _ = core.Settings.TrySetPending(SettingScopeId.Application, "form.counter.startValue", "-5", out string? settingsProblem);
        using OptionFormSession session = OptionFormSession.Open(Form, new OptionFormParameters(null));

        bool set = session.TrySet("form.counter.startValue", "-5", out string? formProblem);

        await Assert.That(set).IsFalse();
        await Assert.That(formProblem).IsEqualTo(settingsProblem);
        await Assert.That(session.HasEdits).IsTrue();
        await Assert.That(session.Rows()[1].Problem).IsEqualTo(settingsProblem);
    }

    [Test]
    [Category("Slow")] // Slow by design: composes the core once.
    public async Task AnOptionFormOpenRefusesStartValuesThatAreNotOneJsonObject()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path,
            configure: static builder => _ = builder.Popups.TryAdd(Form.Popup, out _));
        await TestComposition.AcceptAndLoadAsync(core);

        CommandError broken = Expect.Error(await core.Commands.Run("ui.popup.open", "{\"type\":\"test.form\",\"parameters\":{\"initialJson\":\"not json\"}}"));
        CommandError array = Expect.Error(await core.Commands.Run("ui.popup.open", "{\"type\":\"test.form\",\"parameters\":{\"initialJson\":\"[1]\"}}"));
        JsonCommandAnswer valid = await core.Commands.Run("ui.popup.open",
            "{\"type\":\"test.form\",\"parameters\":{\"initialJson\":\"{\\\"name\\\":\\\"x\\\"}\"}}");

        await Assert.That(broken).IsEqualTo(new CommandError(CommandErrorCode.InvalidParameters, "initialJson must be one JSON object.", "initialJson"));
        await Assert.That(array.Parameter).IsEqualTo("initialJson");
        await Assert.That(valid.Ok).IsTrue();
        await Assert.That(core.Popups.Stack.Value.Stack.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AgentAnswerWithBadValueNamesTheProperty()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().BuildAsync(folder.Path,
            configure: static builder => _ = builder.Popups.TryAdd(Form.Popup, out _));
        await TestComposition.AcceptAndLoadAsync(core);
        long id = PopupCommandTests.IdOf(await core.Commands.Run("ui.popup.open", "{\"type\":\"test.form\",\"parameters\":{}}"));

        CommandError refused = Expect.Error(await core.Commands.Run("ui.popup.answer",
            Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"x\",\"startValue\":-5}}}}")));
        JsonCommandAnswer accepted = await core.Commands.Run("ui.popup.answer",
            Invariant($"{{\"id\":{id},\"button\":\"OK\",\"values\":{{\"name\":\"x\",\"startValue\":5}}}}"));

        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.Parameter).IsEqualTo("startValue");
        await Assert.That(refused.Message).StartsWith("form.counter.startValue: '-5' is refused: a whole number from 0 to ");
        await Assert.That(accepted.Ok).IsTrue();
    }
}
