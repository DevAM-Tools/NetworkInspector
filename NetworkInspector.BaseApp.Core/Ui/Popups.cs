// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>
/// A kind of popup: its id, title, owner, buttons, and the command that applies an answer. Typed by
/// <see cref="PopupType{TParameters, TResult}"/>; the popup frame of the web package renders it.
/// </summary>
/// <remarks>Immutable after construction except the containment, attached once for a plugin's popup.</remarks>
public abstract class PopupType
{
    #region State

    /// <summary>The most buttons.</summary>
    private const int _MaxButtons = 8;

    /// <summary>The longest button name.</summary>
    private const int _MaxButtonLength = 40;

    /// <summary>The longest id.</summary>
    internal const int MaxIdLength = 100;

    /// <summary>The containment of a plugin's popup, or null.</summary>
    private PluginContainment? _Containment;

    /// <summary>The unique plugin name of a plugin's popup, or null.</summary>
    private string? _PluginName;

    /// <summary>Checks and stores the common members.</summary>
    /// <param name="id">Dot-separated camel-case words, at most 100 characters.</param>
    /// <param name="title">The title.</param>
    /// <param name="owner">Who declares it.</param>
    /// <param name="buttons">1 to 8 unique names of 1 to 40 characters; null for <c>["OK"]</c>.</param>
    /// <param name="answerCommand">The command that applies an answer, or null.</param>
    /// <exception cref="ArgumentNullException">The title is null.</exception>
    /// <exception cref="ArgumentException">A value breaks its rule.</exception>
    private protected PopupType(string id, LocalText title, string owner, IReadOnlyList<string>? buttons,
        CommandDefinition? answerCommand)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        if (!UiStateStore.IsValidName(id, MaxIdLength))
        {
            throw new ArgumentException(Invariant($"The popup id '{StrictParameters.Clip(id ?? string.Empty)}' is not dot-separated camel-case words of at most {MaxIdLength} characters."),
                nameof(id));
        }

        string[] names = buttons is null
            ? ["OK"]
            : [.. buttons];
        bool valid = names.Length is >= 1 and <= _MaxButtons
            && names.All(static name => name is { Length: >= 1 and <= _MaxButtonLength })
            && names.Distinct(StringComparer.Ordinal).Count() == names.Length;
        if (!valid)
        {
            throw new ArgumentException(Invariant($"The buttons of popup {id} must be 1 to {_MaxButtons} unique names of 1 to {_MaxButtonLength} characters."),
                nameof(buttons));
        }

        Id = id;
        Title = title;
        Owner = owner;
        Buttons = names;
        AnswerCommand = answerCommand;
    }

    /// <summary>The id, for example <c>sample.rename</c>.</summary>
    public string Id { get; }

    /// <summary>The title.</summary>
    public LocalText Title { get; }

    /// <summary>Who declares it.</summary>
    public string Owner { get; }

    /// <summary>The buttons; an answer names one of them.</summary>
    public IReadOnlyList<string> Buttons { get; }

    /// <summary>The command that applies an answer; <c>ui.state</c> names it so an agent can do the same.</summary>
    public CommandDefinition? AnswerCommand { get; }

    /// <summary>The record the parameters read into (a view deserializes the stack entry's parameters with
    /// it).</summary>
    public Type ParametersType => ParametersShape.TypeInfo.Type;

    /// <summary>The record the answer values read into.</summary>
    public Type ResultType => ResultShape.TypeInfo.Type;

    /// <summary>The shape of the parameters.</summary>
    internal abstract ParameterShape ParametersShape { get; }

    /// <summary>The shape of the answer values.</summary>
    internal abstract ParameterShape ResultShape { get; }

    #endregion

    #region Answer check

    /// <summary>Marks the popup as a plugin's: its answer check runs through the containment. A popup type belongs to
    /// one plugin;
    /// the same plugin attaches again in a new composition of the process (its popup objects are often
    /// static).</summary>
    /// <param name="containment">The containment.</param>
    /// <param name="pluginName">The unique plugin name.</param>
    /// <exception cref="InvalidOperationException">Another plugin attached it already.</exception>
    internal void AttachContainment(PluginContainment containment, string pluginName)
    {
        ArgumentNullException.ThrowIfNull(containment);
        ArgumentNullException.ThrowIfNull(pluginName);
        string? owner = Interlocked.CompareExchange(ref _PluginName, pluginName, null);
        if (owner is not null && !string.Equals(owner, pluginName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(Invariant($"The popup type {Id} belongs to the plugin {owner} already."));
        }

        Volatile.Write(ref _Containment, containment);
    }

    /// <summary>Runs the answer check of a read value: inline for the base and the application; through the containment
    /// for a
    /// plugin, bounded by <c>plugins.callTimeout</c> (a disabled plugin refuses, a throw or a timeout answers
    /// <c>Failed</c>
    /// without exception text).</summary>
    /// <param name="value">The answer values.</param>
    /// <returns>The refusal, or null.</returns>
    internal ValueTask<CommandError?> RunCheckAsync(object value) =>
        _RunAsync("answer check", value, static (type, read) => type.CheckAnswer(read));

    /// <summary>Runs the parameters check of a read value when the popup opens through <c>ui.popup.open</c>: inline for
    /// the base
    /// and the application, bounded through the containment for a plugin, as <see cref="RunCheckAsync"/>.</summary>
    /// <param name="parameters">The parameters, read strictly.</param>
    /// <returns>The refusal, or null.</returns>
    internal ValueTask<CommandError?> RunParametersCheckAsync(object parameters) =>
        _RunAsync("parameters check", parameters, static (type, read) => type.CheckParameters(read));

    /// <summary>Runs one check of this type: inline without a plugin; else through the containment on a pool
    /// thread.</summary>
    /// <param name="what">The check's name: <c>answer check</c> or <c>parameters check</c>.</param>
    /// <param name="value">The value to check.</param>
    /// <param name="check">The check.</param>
    /// <returns>The refusal, or null.</returns>
    /// <remarks>Security: a plugin's check runs on queue <c>app</c> (<c>ui.popup.open</c>, <c>ui.popup.answer</c>).
    /// Threat: a check
    /// that never returns blocks every untargeted changing command. Mitigation: the bounded call of the containment,
    /// which
    /// abandons it at <c>plugins.callTimeout</c>. Rejected: the unbounded inline read. Residual risk: an abandoned
    /// check keeps a
    /// pool thread until it returns; the abandoned-call limit disables a plugin that does it often.</remarks>
    private async ValueTask<CommandError?> _RunAsync(string what, object value, Func<PopupType, object,
        CommandError?> check)
    {
        if (Volatile.Read(ref _Containment) is not { } containment || Volatile.Read(ref _PluginName) is not { } plugin)
        {
            return check(this, value);
        }

        if (containment.IsDisabled(plugin, out string? text))
        {
            return new CommandError(CommandErrorCode.Failed, text);
        }

        string contributor = Invariant($"popup {Id} {what}");
        PluginCallResult<CheckOutcome> call = await containment.RunAsync(plugin, contributor, () => new CheckOutcome(
            check(this, value)))
            .ConfigureAwait(false);
        return call.Succeeded
            ? call.Value!.Error // Non-null: a succeeded call carries the outcome object.
            : _Failure(containment, plugin, contributor, what, call);
    }

    /// <summary>The answer of a plugin check that did not succeed: a throw names the check and the Messages page; a
    /// refusal or a
    /// timeout gives the containment's sentence.</summary>
    /// <param name="containment">The containment.</param>
    /// <param name="plugin">The unique plugin name.</param>
    /// <param name="contributor">What was called.</param>
    /// <param name="what">The check's name.</param>
    /// <param name="call">The failed call.</param>
    /// <returns>An error with code <c>Failed</c>.</returns>
    private CommandError _Failure(PluginContainment containment, string plugin, string contributor, string what,
        PluginCallResult<CheckOutcome> call) =>
        call.Refused || call.TimedOut
            ? containment.FailureOf(contributor, plugin, call.Refused, call.TimedOut, call.Reason)
            : new CommandError(CommandErrorCode.Failed, Invariant($"The {what} of {Id} failed: see the Messages page"));

    /// <summary>The author's check of the answer values, or null.</summary>
    /// <param name="value">The values.</param>
    /// <returns>The refusal, or null.</returns>
    private protected abstract CommandError? CheckAnswer(object value);

    /// <summary>The author's check of the parameters, or null.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal, or null.</returns>
    private protected abstract CommandError? CheckParameters(object parameters);

    /// <summary>The outcome of a check as a reference (the containment's read needs one).</summary>
    /// <param name="Error">The refusal, or null.</param>
    private sealed record CheckOutcome(CommandError? Error);

    #endregion
}

/// <summary>A popup with typed parameters and answer values.</summary>
/// <typeparam name="TParameters">The parameters record.</typeparam>
/// <typeparam name="TResult">The answer values record.</typeparam>
public sealed class PopupType<TParameters, TResult> : PopupType
    where TParameters : class
    where TResult : class
{
    /// <summary>The author's check, or null.</summary>
    private readonly Func<TResult, CommandError?>? _CheckAnswer;

    /// <summary>The author's check of the parameters, or null.</summary>
    private readonly Func<TParameters, CommandError?>? _CheckParameters;

    /// <summary>Declares a popup type.</summary>
    /// <param name="id">Dot-separated camel-case words, at most 100 characters.</param>
    /// <param name="title">The title.</param>
    /// <param name="owner">Who declares it.</param>
    /// <param name="buttons">1 to 8 unique names; null for <c>["OK"]</c>.</param>
    /// <param name="answerCommand">The command that applies an answer, or null.</param>
    /// <param name="checkAnswer">Checks the values after the strict read; its error is the answer's error (the popup
    /// stays open).</param>
    /// <param name="checkParameters">Checks the parameters after the strict read when the popup opens; its error
    /// refuses the open,
    /// so parameters a view cannot show never reach a window. Return promptly: a plugin's check is abandoned at
    /// <c>plugins.callTimeout</c>.</param>
    /// <exception cref="ArgumentException">A value breaks its rule, or a record type cannot be read from
    /// JSON.</exception>
    public PopupType(string id, LocalText title, string owner, IReadOnlyList<string>? buttons = null,
        CommandDefinition? answerCommand = null,
        Func<TResult, CommandError?>? checkAnswer = null, Func<TParameters, CommandError?>? checkParameters = null)
        : base(id, title, owner, buttons, answerCommand)
    {
        _CheckAnswer = checkAnswer;
        _CheckParameters = checkParameters;
        TypedParameters = new();
        TypedResult = new();
    }

    /// <summary>The typed shape of the parameters.</summary>
    internal ParameterShape<TParameters> TypedParameters { get; }

    /// <summary>The typed shape of the answer values.</summary>
    internal ParameterShape<TResult> TypedResult { get; }

    /// <inheritdoc/>
    internal override ParameterShape ParametersShape => TypedParameters;

    /// <inheritdoc/>
    internal override ParameterShape ResultShape => TypedResult;

    /// <inheritdoc/>
    private protected override CommandError? CheckAnswer(object value) => _CheckAnswer?.Invoke((TResult)value);

    /// <inheritdoc/>
    private protected override CommandError? CheckParameters(object parameters) => _CheckParameters?.Invoke(
        (TParameters)parameters);

    /// <summary>The parameters check for a typed open from code
    /// (<see cref="PopupService.TryOpen{TParameters, TResult}"/>): inline,
    /// because the opening handler is the type owner's own code and already runs bounded.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The refusal, or null.</returns>
    internal CommandError? CheckParametersInline(TParameters parameters) => _CheckParameters?.Invoke(parameters);
}

/// <summary>
/// The popup types of the application, the base, and the plugins (added at commit). Thread-safe: an immutable
/// dictionary replaced
/// by compare-exchange.
/// </summary>
public sealed class PopupRegistry
{
    /// <summary>The types by id.</summary>
    private FrozenDictionary<string, PopupType> _Types = FrozenDictionary<string, PopupType>.Empty;

    /// <summary>Creates the empty registry of one builder.</summary>
    internal PopupRegistry()
    {
    }

    /// <summary>Adds a popup type.</summary>
    /// <param name="type">The type.</param>
    /// <param name="problem"><c>Popup type '{id}' exists already (owner {owner}).</c></param>
    /// <returns><see langword="true"/> when added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public bool TryAdd(PopupType type, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(type);
        while (true)
        {
            FrozenDictionary<string, PopupType> current = Volatile.Read(ref _Types);
            if (current.TryGetValue(type.Id, out PopupType? existing))
            {
                problem = Invariant($"Popup type '{type.Id}' exists already (owner {existing.Owner}).");
                return false;
            }

            Dictionary<string, PopupType> next = new(current, StringComparer.Ordinal) { [type.Id] = type };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Types, next.ToFrozenDictionary(StringComparer.Ordinal),
                current), current))
            {
                problem = null;
                return true;
            }
        }
    }

    /// <summary>A type by id.</summary>
    /// <param name="id">The id.</param>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> when registered.</returns>
    public bool TryGet(string id, [NotNullWhen(true)] out PopupType? type) => Volatile.Read(ref _Types).TryGetValue(id,
        out type);
}

/// <summary>The id of an open popup; never reused in a run.</summary>
/// <param name="Value">The number, from 1.</param>
public readonly record struct PopupId(long Value);

/// <summary>One open popup.</summary>
/// <param name="Id">The id.</param>
/// <param name="TypeId">The popup type.</param>
/// <param name="ParametersJson">The parameters as compact JSON.</param>
/// <param name="WidgetId">The widget of a widget popup as decimal text, or null for a page popup or a gate. A widget
/// popup shows inside
/// every frame of its widget (not in a detached widget's dashboard placeholder), at most one per widget; closing the
/// widget cancels
/// it.</param>
/// <param name="Page">The page the popup belongs to and shows on; null for an application-wide gate (the close
/// question). A window
/// shows the popups of the page it shows; the popups of a removed page are cancelled.</param>
public sealed record OpenPopup(PopupId Id, string TypeId, string ParametersJson, string? WidgetId, string? Page);

/// <summary>The open popups, the top last.</summary>
/// <param name="Stack">The popups.</param>
public sealed record PopupStackState(IReadOnlyList<OpenPopup> Stack);

/// <summary>The typed outcome of a popup.</summary>
/// <typeparam name="TResult">The answer values record.</typeparam>
/// <param name="Answered">Whether a button answered it (false: cancelled).</param>
/// <param name="Button">The button, or null.</param>
/// <param name="Value">The values, or null.</param>
public readonly record struct PopupOutcome<TResult>(bool Answered, string? Button, TResult? Value)
    where TResult : class;

/// <summary>A popup opened by code, with its typed outcome.</summary>
/// <typeparam name="TResult">The answer values record.</typeparam>
public sealed class PopupHandle<TResult>
    where TResult : class
{
    /// <summary>Creates a handle.</summary>
    /// <param name="id">The popup id.</param>
    /// <param name="result">The outcome.</param>
    internal PopupHandle(PopupId id, Task<PopupOutcome<TResult>> result)
    {
        Id = id;
        Result = result;
    }

    /// <summary>The popup id.</summary>
    public PopupId Id { get; }

    /// <summary>Completes when the popup is answered or cancelled.</summary>
    public Task<PopupOutcome<TResult>> Result { get; }
}

/// <summary>The untyped outcome of a popup.</summary>
/// <param name="Id">The popup id.</param>
/// <param name="Answered">Whether a button answered it.</param>
/// <param name="Button">The button, or null.</param>
/// <param name="ValuesJson">The values as compact JSON, or null.</param>
public sealed record PopupAnswer(PopupId Id, bool Answered, string? Button, string? ValuesJson);

/// <summary>
/// The popup stack shared by every window and agent: open (inside a command handler), answer, cancel, and wait. The
/// stack is one
/// UI state part (<c>ui.popups</c>), bounded by <c>ui.popupsOpen</c> over all pages. Each entry carries the page it
/// belongs to
/// (<see cref="OpenPopup.Page"/>), or none for an application-wide gate; a window shows the entries of the page it
/// shows. An entry
/// with a widget (<see cref="OpenPopup.WidgetId"/>) is a widget popup: its widget's frames show it, at most one per
/// widget, and
/// closing the widget cancels it (<see cref="CancelForWidget"/>).
/// </summary>
/// <remarks>Thread safety: the stack is replaced by compare-exchange on the part's value, so the count check, the
/// one-per-widget check,
/// the page stamp, and the push are one step and parallel opens never pass the limit or give a widget two popups; the
/// waiting outcomes
/// are a concurrent dictionary; ids come from one counter. The cancel of a removed page's popups and of a closed
/// widget's popups is one
/// compare-exchange too, so an answer at the same moment completes once.
/// <para>Invariant: an answered or cancelled popup no longer exists; a second answer finds nothing
/// (<c>NotFound</c>).</para>
/// <para>Invariant: every page stamp names a visible page while the popup is open; a page that stops being one cancels
/// its
/// popups.</para></remarks>
/// <seealso cref="PageRegistry"/>
public sealed class PopupService
{
    #region State

    /// <summary>The store.</summary>
    private readonly UiStateStore _Store;

    /// <summary>The types.</summary>
    private readonly PopupRegistry _Registry;

    /// <summary>The pages: the stamp of an open, and the removal that cancels a page's popups.</summary>
    private readonly PageRegistry _Pages;

    /// <summary>Live <c>ui.popupsOpen</c>.</summary>
    private readonly Limit _Limit;

    /// <summary>The outcomes of the open popups by id.</summary>
    private readonly ConcurrentDictionary<long, Pending> _Pending = new();

    /// <summary>The last id given.</summary>
    private long _LastId;

    /// <summary>The accepted answers whose answer command waits for the loop. Unbounded on purpose: an entry exists
    /// only after an
    /// answer freed one popup slot, so the stack limit and the per-target queue bound the producers; the one reader
    /// drains it.</summary>
    private readonly Channel<PendingAnswer> _Answers = Channel.CreateUnbounded<PendingAnswer>(
        new UnboundedChannelOptions { SingleReader = true });

    /// <summary>The call options of an answer command run (none).</summary>
    private static readonly CommandCallOptions _NoOptions = new();

    /// <summary>The answer loop, once started.</summary>
    private Task? _AnswerLoop;

    /// <summary>Creates the service and its part, and follows the page list so a removed page's popups are
    /// cancelled.</summary>
    /// <param name="store">The store.</param>
    /// <param name="registry">The types.</param>
    /// <param name="limit">Live <c>ui.popupsOpen</c>.</param>
    /// <param name="pages">The pages of the run.</param>
    internal PopupService(UiStateStore store, PopupRegistry registry, Limit limit, PageRegistry pages)
    {
        _Store = store;
        _Registry = registry;
        _Limit = limit;
        _Pages = pages;
        Stack = store.AddBasePart<PopupStackState>("ui.popups", new PopupStackState([]));
        pages.PagesChanged += (_, _) => _CancelPopupsOfGonePages();
    }

    /// <summary>The popup stack shared by every window (bottom first); windows watch it, only the base commands change
    /// it.</summary>
    public UiStatePart<PopupStackState> Stack { get; }

    /// <summary>The registered popup types (a window resolves the title and the parameters type of a stack entry
    /// here).</summary>
    public PopupRegistry Registry => _Registry;

    /// <summary>The agent file rule of the base file browser; set once by the composition.</summary>
    internal AgentFileAccess? Files { get; set; }

    /// <summary>The bounded file-access guard for <c>ui.fileListTimeout</c>; set once by the composition.</summary>
    internal BoundedFileAccess? FileAccess { get; set; }

    /// <summary>Starts the loop that runs the answer commands of accepted answers with the answerer's origin, outside
    /// every handler.</summary>
    /// <param name="commands">The pipeline.</param>
    /// <param name="messages">Where a refused or failed answer command becomes one Error.</param>
    internal void StartAnswers(CommandPipeline commands, IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(messages);

        // Without the starter's execution context: the loop belongs to no command, so its runs are submissions of their
        // own.
        using (ExecutionContext.SuppressFlow())
        {
            _AnswerLoop = Task.Run(() => _RunAnswersAsync(commands, messages));
        }
    }

    /// <summary>Ends the loop after the answers already accepted ran (shutdown), then answers every popup still open as
    /// not
    /// answered, so no <see cref="WaitAsync"/> or <see cref="PopupHandle{TResult}.Result"/> waits for a window that is
    /// gone.</summary>
    /// <returns>A task.</returns>
    internal async Task StopAnswersAsync()
    {
        _ = _Answers.Writer.TryComplete();
        if (_AnswerLoop is { } loop)
        {
            await loop.ConfigureAwait(false);
        }

        // Each entry is removed by exactly one caller (TryRemove), so a popup answered at the same moment completes
        // once.
        foreach (KeyValuePair<long, Pending> entry in _Pending)
        {
            if (_Pending.TryRemove(entry.Key, out Pending? pending))
            {
                _ = pending.Answer.TrySetResult(new PopupAnswer(new PopupId(entry.Key), false, null, null));
                pending.Typed?.Invoke(false, null, null);
            }
        }
    }

    /// <summary>Runs every pending answer command in order; a refusal or a failure is one Error naming popup type and
    /// command.</summary>
    /// <param name="commands">The pipeline.</param>
    /// <param name="messages">The sink.</param>
    /// <returns>A task that ends when the channel completes.</returns>
    private async Task _RunAnswersAsync(CommandPipeline commands, IMessageSink messages)
    {
        await foreach (PendingAnswer answer in _Answers.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                JsonCommandAnswer result = await commands.RunJsonAsync(answer.Command.Name, Encoding.UTF8.GetBytes(
                    answer.ValuesJson), answer.Origin,
                    _NoOptions, CancellationToken.None).ConfigureAwait(false);
                if (!result.Ok)
                {
                    messages.Emit(MessageType.Error, "ui", Invariant(
                        $"The answer of popup {answer.TypeId} could not run {answer.Command.Name}: {result.Error?.Message}"));
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                messages.Emit(MessageType.Error, "ui", Invariant(
                    $"The answer of popup {answer.TypeId} could not run {answer.Command.Name}: {SafeExceptionText.Message(exception)}"), exception);
            }
        }
    }

    /// <summary>The parameters of an open file browser, or null when they do not read.</summary>
    /// <param name="open">The open popup.</param>
    /// <returns>The parameters, or null.</returns>
    private static FileBrowserParameters? _ReadParameters(OpenPopup open)
    {
        try
        {
            return JsonSerializer.Deserialize(open.ParametersJson, BasePopups.FileBrowser.TypedParameters.Typed);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    #endregion

    #region Open

    /// <summary>Opens a popup from code, inside a changing command handler, on the page the command's origin names: for
    /// origin
    /// <c>Ui</c> the shared open page (the page every window shows), for any other origin the start page.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The answer values record.</typeparam>
    /// <param name="type">The popup type.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="handle">The handle when the method returns <see langword="true"/>.</param>
    /// <param name="error"><c>LimitExceeded</c> with the hit sentence of <c>ui.popupsOpen</c>, or the refusal of the
    /// type's
    /// parameters check.</param>
    /// <returns><see langword="true"/> when open.</returns>
    /// <exception cref="InvalidOperationException">Called outside a changing command handler.</exception>
    /// <remarks>The answer arrives through <c>ui.popup.answer</c>, which runs on queue <c>app</c> like the handler that
    /// opens the
    /// popup. Do not await <see cref="PopupHandle{TResult}.Result"/> inside that handler: it would wait for a command
    /// that can
    /// only run after the handler returned, and every untargeted changing command would wait with it. Return from the
    /// handler
    /// and react through the type's answer command, or await from outside a command (a page or a job). At shutdown, and
    /// when its
    /// page is removed, every open popup answers as not answered.</remarks>
    public bool TryOpen<TParameters, TResult>(PopupType<TParameters, TResult> type, TParameters parameters,
        [NotNullWhen(true)] out PopupHandle<TResult>? handle, [NotNullWhen(false)] out CommandError? error)
        where TParameters : class
        where TResult : class =>
        _TryOpenTyped(type, parameters, windowWide: false, out handle, out error);

    /// <summary>Asks the close question of the main window as the one application-wide popup: it covers every window
    /// and is not
    /// tied to a page; used by the desktop close flow. Callable from outside a command (the close flow runs on the
    /// pool); a second
    /// call while the question is open gets the same question (the same handle), so the person never sees
    /// two.</summary>
    /// <param name="parameters">The question: its title, the affected kinds, the unapplied Settings edits per tab, and
    /// what is kept.</param>
    /// <param name="question">The open question when the method returns <see langword="true"/>; await its
    /// <see cref="PopupHandle{TResult}.Result"/> for the answer: its button is <see cref="BasePopups.CloseButton"/>,
    /// <see cref="BasePopups.KeepButton"/>, or <see cref="BasePopups.ReviewButton"/> with a tab; not answered:
    /// cancelled, Escape, or
    /// shutdown.</param>
    /// <param name="error"><c>LimitExceeded</c> with the hit sentence of <c>ui.popupsOpen</c> (the question counts like
    /// every popup),
    /// or the refusal of the close question's parameters check (<see cref="BasePopups.CheckCloseQuestion"/>).</param>
    /// <returns><see langword="true"/> when the question is open.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is null.</exception>
    /// <remarks>A Try method, not an awaited answer, because the limit refusal is an expected outcome the close flow
    /// must tell apart
    /// from a cancel (it then closes with a Warning instead of trapping the person).
    /// <para>Invariant: the question is the base's own change of the stack, not a command: the store's rule (UI state
    /// changes only
    /// inside a changing command) is met by a scope of the base (<c>base.closeQuestion</c>, origin <c>ui</c>) around
    /// the push, and
    /// nothing is journaled, so a replay never asks to close. Windows and agents see it like every popup
    /// (<c>ui.state</c>, page
    /// <c>null</c>) and answer it with <c>ui.popup.answer</c>.</para>
    /// <para>Thread safety: the one open question is published by compare-exchange; two calls at the same moment both
    /// open, the
    /// loser cancels its own and returns the winner's, so at most one stays open.</para></remarks>
    /// <seealso cref="BasePopups.CloseQuestion"/>
    public bool TryAskToClose(CloseQuestionParameters parameters, [NotNullWhen(
        true)] out PopupHandle<CloseQuestionResult>? question,
        [NotNullWhen(false)] out CommandError? error)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        while (true)
        {
            PopupHandle<CloseQuestionResult>? seen = Volatile.Read(ref _CloseQuestion);
            if (seen is not null && !seen.Result.IsCompleted)
            {
                question = seen;
                error = null;
                return true;
            }

            PopupHandle<CloseQuestionResult>? opened = null;
            CommandError? refused = null;
            bool ok = _InBaseScope(() => _TryOpenTyped(BasePopups.CloseQuestion, parameters, windowWide: true,
                out opened, out refused));
            if (!ok)
            {
                question = null;
                error = refused!.Value; // Non-null: a refused open always names its reason.
                return false;
            }

            if (ReferenceEquals(Interlocked.CompareExchange(ref _CloseQuestion, opened, seen), seen))
            {
                question = opened!; // Non-null: the open succeeded.
                error = null;
                return true;
            }

            // Another call published its question first: withdraw this one and take that one.
            PopupId mine = opened!.Id; // Non-null: the open succeeded.
            _ = _InBaseScope(() => TryCancel(mine, out _));
        }
    }

    /// <summary>The one open close question, or null; replaced by compare-exchange only.</summary>
    private PopupHandle<CloseQuestionResult>? _CloseQuestion;

    /// <summary>The scope of the base's own change of the stack (the close question): a change with origin ui, on no
    /// queue.</summary>
    private static readonly CommandScope _BaseScope = new(null, "base.closeQuestion", CommandKind.Change, null, CommandOrigin.Ui);

    /// <summary>Runs a change of the stack in the base's own scope and restores the caller's scope.</summary>
    /// <param name="change">The change.</param>
    /// <returns>What the change returns.</returns>
    private static bool _InBaseScope(Func<bool> change)
    {
        CommandScope? before = CommandScope.Current.Value;
        CommandScope.Current.Value = _BaseScope;
        try
        {
            return change();
        }
        finally
        {
            CommandScope.Current.Value = before;
        }
    }

    /// <summary>Opens a typed popup from code: the parameters check, then the push with the page of the scope's origin
    /// or none.</summary>
    /// <typeparam name="TParameters">The parameters record.</typeparam>
    /// <typeparam name="TResult">The answer values record.</typeparam>
    /// <param name="type">The popup type.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="windowWide">Whether the popup is a gate of no page.</param>
    /// <param name="handle">The handle when the method returns <see langword="true"/>.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when open.</returns>
    /// <exception cref="InvalidOperationException">Called outside a changing command handler.</exception>
    private bool _TryOpenTyped<TParameters, TResult>(PopupType<TParameters, TResult> type, TParameters parameters,
        bool windowWide,
        [NotNullWhen(true)] out PopupHandle<TResult>? handle, [NotNullWhen(false)] out CommandError? error)
        where TParameters : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(parameters);
        CommandScope scope = _ChangingScope();
        if (type.CheckParametersInline(parameters) is { } refused)
        {
            handle = null;
            error = refused;
            return false;
        }

        // A typed open names no page: the origin of the running command decides it (no explicit page, so no refusal).
        string? page = windowWide
            ? null
            : _PageFor(null, scope.Origin, out _);
        string json = JsonSerializer.Serialize(parameters, type.TypedParameters.Typed);
        TaskCompletionSource<PopupOutcome<TResult>> typed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(bool answered, string? button, object? value) => typed.TrySetResult(new PopupOutcome<TResult>(
            answered, button, value as TResult));
        if (!_TryPush(type, json, null, page, Complete, out PopupId id, out error))
        {
            handle = null;
            return false;
        }

        handle = new PopupHandle<TResult>(id, typed.Task);
        return true;
    }

    /// <summary>Opens a popup from JSON (the command <c>ui.popup.open</c>).</summary>
    /// <param name="typeId">The type id.</param>
    /// <param name="parametersJson">The parameters, or empty for none.</param>
    /// <param name="widget">The widget of a widget popup, or null for a page popup; the caller checked that the widget
    /// is in the
    /// layout (the handler of <c>ui.popup.open</c>).</param>
    /// <param name="page">The page the popup shows on, or null for the default of <paramref name="origin"/>.</param>
    /// <param name="origin">The caller's origin: <c>Ui</c> defaults to the shared open page, any other to the start
    /// page.</param>
    /// <returns>The id, or the refusal: an unknown type (<c>NotFound</c> naming <c>type</c>), a page that is no visible
    /// page
    /// (<c>InvalidParameters</c> naming <c>page</c>), parameters that do not read or that the type's parameters check
    /// refuses, a
    /// widget that shows a popup already (<c>InvalidState</c> naming the open popup's id and type), or the
    /// limit.</returns>
    /// <remarks>Security: <paramref name="page"/> comes from an agent; it is checked against the page registry before
    /// it reaches the
    /// shared stack, so a popup never names a page no window can show.</remarks>
    internal async ValueTask<CommandResult<PopupOpened>> OpenJsonAsync(string typeId,
        ReadOnlyMemory<byte> parametersJson, long? widget,
        string? page, CommandOrigin origin)
    {
        if (!_Registry.TryGet(typeId, out PopupType? type))
        {
            return CommandResult.Fail<PopupOpened>(new CommandError(CommandErrorCode.NotFound,
                Invariant($"Unknown popup type '{StrictParameters.Clip(typeId)}'."), "type"));
        }

        if (_PageFor(page, origin, out CommandError? pageError) is not { } owner)
        {
            return CommandResult.Fail<PopupOpened>(pageError!
                .Value); // Non-null: _PageFor gives an error whenever it gives no page.
        }

        if (!StrictParameters.TryRead(parametersJson.Span, type.ParametersShape, Invariant($"popup {type.Id}"),
            out object? parameters,
            out CommandError readError))
        {
            return CommandResult.Fail<PopupOpened>(readError);
        }

        // Security: an agent opening the file browser cannot override the network permission; it always follows the
        // switch.
        if (ReferenceEquals(type, BasePopups.FileBrowser) && parameters is FileBrowserParameters browser
            && AgentFileAccess.IsAgent(origin) && browser.Network != NetworkPermission.FollowSwitch)
        {
            parameters = browser with { Network = NetworkPermission.FollowSwitch };
        }

        // Security: parameters a view cannot show are refused here, before they reach the shared stack and every
        // window.
        if (await type.RunParametersCheckAsync(parameters).ConfigureAwait(false) is { } refused)
        {
            return CommandResult.Fail<PopupOpened>(refused);
        }

        string json = JsonSerializer.Serialize(parameters, type.ParametersShape.TypeInfo);
        return _TryPush(type, json, widget?.ToString(CultureInfo.InvariantCulture), owner, null, out PopupId id,
            out CommandError? error)
            ? CommandResult.Ok(new PopupOpened(id.Value))
            : CommandResult.Fail<PopupOpened>(error.Value);
    }

    /// <summary>The page a page popup belongs to: an explicit page must be a visible page; without one, origin
    /// <c>Ui</c> takes the
    /// shared open page (the page every window shows) and every other origin (an agent has no window) the start
    /// page.</summary>
    /// <param name="explicitPage">The page the caller named, or null.</param>
    /// <param name="origin">The caller's origin.</param>
    /// <param name="error">The refusal of an explicit page that is unknown or hidden: <c>InvalidParameters</c> naming
    /// <c>page</c>,
    /// with the sentence of <c>ui.navigate</c>; null when a page is returned.</param>
    /// <returns>The page id, or null with <paramref name="error"/>.</returns>
    /// <remarks>An open page that is no longer visible (removed a moment ago; the return to the start page is still
    /// queued) gives the
    /// start page, so no popup is stamped with a page whose removal event has passed. The start page is always visible
    /// (checked at
    /// build, never removable).</remarks>
    private string? _PageFor(string? explicitPage, CommandOrigin origin, out CommandError? error)
    {
        if (explicitPage is not null)
        {
            if (!_Pages.TryGetVisible(explicitPage, out _))
            {
                error = _Pages.UnknownPage(explicitPage);
                return null;
            }

            error = null;
            return explicitPage;
        }

        error = null;
        if (origin == CommandOrigin.Ui && _Pages.OpenPage.Value.Id is { } open && _Pages.TryGetVisible(open, out _))
        {
            return open;
        }

        return _Pages.StartPage;
    }

    /// <summary>The scope of the running changing command; popups open only inside one.</summary>
    /// <returns>The scope.</returns>
    /// <exception cref="InvalidOperationException">No changing command handler runs on this flow.</exception>
    private static CommandScope _ChangingScope() => CommandScope.Current.Value is { Kind: CommandKind
        .Change or CommandKind.Destructive } scope
        ? scope
        : throw new InvalidOperationException("Popups open only inside a command handler; submit ui.popup.open instead.");

    /// <summary>Checks that a widget shows no popup yet and the limit, and pushes with the page stamp, as one
    /// compare-exchange on the
    /// stack.</summary>
    /// <param name="type">The type.</param>
    /// <param name="parametersJson">The parameters.</param>
    /// <param name="widget">The widget of a widget popup as decimal text, or null.</param>
    /// <param name="page">The page the popup belongs to, or null for a gate.</param>
    /// <param name="typed">Completes a typed handle, or null.</param>
    /// <param name="id">The new id.</param>
    /// <param name="error"><c>InvalidState</c> for a widget that shows a popup already, or the limit refusal.</param>
    /// <returns><see langword="true"/> when pushed.</returns>
    /// <exception cref="InvalidOperationException">Called outside a changing command handler.</exception>
    private bool _TryPush(PopupType type, string parametersJson, string? widget, string? page, Action<bool, string?,
        object?>? typed, out PopupId id,
        [NotNullWhen(false)] out CommandError? error)
    {
        _ = _ChangingScope();

        // Invariant: the limit counts the popups of every page, the widget popups, and the gates together
        // (ui.popupsOpen is one bound).
        while (true)
        {
            PopupStackState current = Stack.Value;

            // Invariant: a widget shows at most one widget popup. The check reads the same stack value the exchange
            // replaces, so two
            // parallel opens on one widget never both succeed; the refusal names the open one so the caller can answer
            // or cancel it.
            if (widget is not null && _WidgetPopupOf(current.Stack, widget) is { } shown)
            {
                id = default;
                error = new CommandError(CommandErrorCode.InvalidState, Invariant(
                    $"Widget {widget} already shows popup {shown.Id.Value} ({shown.TypeId})."));
                return false;
            }

            int count = current.Stack.Count;
            if (count >= _Limit.Ceiling)
            {
                id = default;
                error = new CommandError(CommandErrorCode.LimitExceeded,
                    BaseAppLimits.HitMessage(_Limit, Invariant($"Opening one more popup would make {count + 1} popups")));
                return false;
            }

            // The id is taken before the exchange; an id lost to a retry is skipped, never given twice.
            id = new PopupId(Interlocked.Increment(ref _LastId));
            PopupStackState next = new([.. current.Stack, new OpenPopup(id, type.Id, parametersJson, widget, page)]);
            _Pending[id.Value] = new Pending(type, new TaskCompletionSource<PopupAnswer>(TaskCreationOptions
                .RunContinuationsAsynchronously), typed);
            if (_Store.TryReplace(Stack, current, next))
            {
                error = null;
                return true;
            }

            _ = _Pending.TryRemove(id.Value, out _);
        }
    }

    /// <summary>The widget popup of a widget in a stack, or null.</summary>
    /// <param name="stack">The stack.</param>
    /// <param name="widget">The widget id as decimal text.</param>
    /// <returns>The entry, or null.</returns>
    /// <remarks>Cost: one pass over at most <c>ui.popupsOpen</c> entries, without allocation.</remarks>
    private static OpenPopup? _WidgetPopupOf(IReadOnlyList<OpenPopup> stack, string widget)
    {
        for (int index = 0; index < stack.Count; index++)
        {
            if (string.Equals(stack[index].WidgetId, widget, StringComparison.Ordinal))
            {
                return stack[index];
            }
        }

        return null;
    }

    #endregion

    #region Answer and cancel

    /// <summary>Answers an open popup: the button must be offered, the values read into the answer type and pass its
    /// check.</summary>
    /// <param name="id">The popup id.</param>
    /// <param name="button">The button.</param>
    /// <param name="valuesJson">The values, or empty for none.</param>
    /// <param name="origin">The answerer's origin: the file browser's agent rule and the answer command use it.</param>
    /// <param name="cancellationToken">Cancels the answer validation.</param>
    /// <returns>Null when answered; else <c>NotFound</c> naming <c>id</c>, <c>InvalidParameters</c> naming
    /// <c>button</c> or a member,
    /// or the check's refusal; the popup stays open on every refusal but <c>NotFound</c>.</returns>
    internal async ValueTask<CommandError?> AnswerAsync(PopupId id, string button, ReadOnlyMemory<byte> valuesJson,
        CommandOrigin origin, CancellationToken cancellationToken = default)
    {
        if (!_TryFind(id, out OpenPopup? open, out Pending? pending, out CommandError? error))
        {
            return error;
        }

        PopupType type = pending.Type;
        if (!type.Buttons.Contains(button, StringComparer.Ordinal))
        {
            return new CommandError(CommandErrorCode.InvalidParameters,
                Invariant($"Popup {id.Value} offers {string.Join(", ", type.Buttons)}."), "button");
        }

        if (!StrictParameters.TryRead(valuesJson.Span, type.ResultShape, Invariant($"popup {type.Id}"), out object? values,
            out CommandError readError))
        {
            return readError;
        }

        // A plugin's check runs bounded on a pool thread; the popup may be cancelled meanwhile, which _TryPop below
        // sees.
        if (await type.RunCheckAsync(values).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        // The base file browser: its rules need the popup's parameters and the answerer's origin, which the public
        // check does not carry.
        if (ReferenceEquals(type, BasePopups.FileBrowser) && Files is { } files && values is FileBrowserResult chosen)
        {
            FileBrowserParameters? asked = _ReadParameters(open);
            if (await FileBrowserRules.CheckAsync(asked, chosen, origin, files, FileAccess, cancellationToken)
                .ConfigureAwait(false) is { } fileRefusal)
            {
                return fileRefusal;
            }
        }

        string json;
        try
        {
            json = JsonSerializer.Serialize(values, type.ResultShape.TypeInfo);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new CommandError(CommandErrorCode.Failed,
                Invariant($"The answer of popup {type.Id} cannot be written as JSON: {SafeExceptionText.Message(exception)}"));
        }

        if (!_TryPop(open))
        {
            return _NotOpen(id);
        }

        _Complete(id, pending, new PopupAnswer(id, true, button, json), values);

        // The answer command runs after the popup closed, on its own loop: running it here would submit to queue app
        // from a
        // handler of that queue, which the pipeline refuses as a call that waits for itself.
        if (type.AnswerCommand is { } command)
        {
            _ = _Answers.Writer.TryWrite(new PendingAnswer(type.Id, command, json, origin));
        }

        return null;
    }

    /// <summary>Cancels an open popup.</summary>
    /// <param name="id">The popup id.</param>
    /// <param name="error"><c>NotFound</c> naming <c>id</c>.</param>
    /// <returns><see langword="true"/> when cancelled.</returns>
    internal bool TryCancel(PopupId id, [NotNullWhen(false)] out CommandError? error)
    {
        if (!_TryFind(id, out OpenPopup? open, out Pending? pending, out error))
        {
            return false;
        }

        if (!_TryPop(open))
        {
            error = _NotOpen(id);
            return false;
        }

        _Complete(id, pending, new PopupAnswer(id, false, null, null), null);
        error = null;
        return true;
    }

    /// <summary>Cancels the popups whose page is no longer a visible page (it was removed), so no opener waits for a
    /// page nobody
    /// can show again. Runs on every page list change; a change that removed no page with popups costs one pass over
    /// the stack.</summary>
    /// <remarks>Inside a changing command (the usual remover, for example <c>sample.page.remove</c>) the cancel is one
    /// compare-exchange on the stack right away. A remover outside a command must not change UI state itself (every
    /// change is a
    /// command), so each such popup is handed to the answer loop as <c>ui.popup.cancel</c>, which runs on queue
    /// <c>app</c> with
    /// origin <c>ui</c>. Never throws: it runs in the registry's event.</remarks>
    private void _CancelPopupsOfGonePages()
    {
        // Perf: the common change (a page added, a plugin disabled) finds no orphan in one pass over at most
        // ui.popupsOpen entries.
        IReadOnlyList<OpenPopup> stack = Stack.Value.Stack;
        if (!stack.Any(_IsOrphan))
        {
            return;
        }

        if (CommandScope.Current.Value is { Kind: CommandKind.Change or CommandKind.Destructive })
        {
            _CancelWhere(_IsOrphan);
            return;
        }

        foreach (OpenPopup orphan in stack.Where(_IsOrphan))
        {
            _ = _Answers.Writer.TryWrite(new PendingAnswer(orphan.TypeId, PopupCommands.Cancel, Invariant(
                $"{{\"id\":{orphan.Id.Value}}}"),
                CommandOrigin.Ui));
        }
    }

    /// <summary>Cancels the widget popup of a widget that left the layout (<c>widget.close</c>,
    /// <c>dashboard.reset</c>), so its opener
    /// receives not answered and no window shows a popup of a widget that is gone. A widget without a popup changes
    /// nothing.</summary>
    /// <param name="widget">The widget.</param>
    /// <exception cref="InvalidOperationException">Called outside a changing command handler (the store's
    /// rule).</exception>
    /// <remarks>Inside the remover's changing command handler: one compare-exchange on the stack, as the cancel of a
    /// removed page's
    /// popups. A hidden entry (its type's plugin is missing) stays in the layout, so its popup stays open until
    /// shutdown.</remarks>
    internal void CancelForWidget(WidgetId widget)
    {
        _ = _ChangingScope();
        string id = widget.Value.ToString(CultureInfo.InvariantCulture);

        // Perf: the common close (a widget without a popup) costs one pass over the stack and no allocation.
        if (_WidgetPopupOf(Stack.Value.Stack, id) is null)
        {
            return;
        }

        _CancelWhere(popup => string.Equals(popup.WidgetId, id, StringComparison.Ordinal));
    }

    /// <summary>Removes every popup that <paramref name="leaves"/> picks in one compare-exchange and completes their
    /// outcomes as not
    /// answered; the other popups stay.</summary>
    /// <param name="leaves">Picks the popups to cancel: those of a page that is no longer visible, or those of a closed
    /// widget.</param>
    /// <remarks>Inside a changing command handler only (the store's rule). An answer racing with this finds its popup
    /// gone
    /// (<c>NotFound</c>), so every outcome completes once.</remarks>
    private void _CancelWhere(Func<OpenPopup, bool> leaves)
    {
        while (true)
        {
            PopupStackState current = Stack.Value;
            OpenPopup[] gone = [.. current.Stack.Where(leaves)];
            if (gone.Length == 0)
            {
                return;
            }

            PopupStackState next = new([.. current.Stack.Where(popup => !leaves(popup))]);
            if (!_Store.TryReplace(Stack, current, next))
            {
                continue;
            }

            // The exchange made these entries ours: each outcome is removed by exactly one caller.
            foreach (OpenPopup popup in gone)
            {
                if (_Pending.TryGetValue(popup.Id.Value, out Pending? pending))
                {
                    _Complete(popup.Id, pending, new PopupAnswer(popup.Id, false, null, null), null);
                }
            }

            return;
        }
    }

    /// <summary>Whether a popup belongs to a page that is no visible page any more.</summary>
    /// <param name="popup">The popup.</param>
    /// <returns><see langword="true"/> for a page popup of a removed page; <see langword="false"/> for a
    /// gate.</returns>
    private bool _IsOrphan(OpenPopup popup) => popup.Page is { } page && !_Pages.TryGetVisible(page, out _);

    /// <summary>Waits for the outcome of a popup; an id that is not open completes at once, not answered.</summary>
    /// <param name="id">The popup id.</param>
    /// <param name="cancellationToken">Cancels the wait, not the popup.</param>
    /// <returns>The outcome.</returns>
    public Task<PopupAnswer> WaitAsync(PopupId id, CancellationToken cancellationToken) => _Pending.TryGetValue(id
        .Value, out Pending? pending)
        ? pending.Answer.Task.WaitAsync(cancellationToken)
        : Task.FromResult(new PopupAnswer(id, false, null, null));

    /// <summary>Finds an open popup and its outcome.</summary>
    /// <param name="id">The id.</param>
    /// <param name="open">The open popup.</param>
    /// <param name="pending">Its outcome.</param>
    /// <param name="error"><c>NotFound</c>.</param>
    /// <returns><see langword="true"/> when open.</returns>
    private bool _TryFind(PopupId id, [NotNullWhen(true)] out OpenPopup? open, [NotNullWhen(true)] out Pending? pending,
        [NotNullWhen(false)] out CommandError? error)
    {
        open = Stack.Value.Stack.FirstOrDefault(popup => popup.Id == id);
        pending = null;
        if (open is null || !_Pending.TryGetValue(id.Value, out pending))
        {
            error = _NotOpen(id);
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>Removes one popup from the stack by compare-exchange.</summary>
    /// <param name="open">The popup.</param>
    /// <returns><see langword="false"/> when it is gone already.</returns>
    private bool _TryPop(OpenPopup open)
    {
        while (true)
        {
            PopupStackState current = Stack.Value;
            int index = current.Stack.ToList().FindIndex(popup => popup.Id == open.Id);
            if (index < 0)
            {
                return false;
            }

            PopupStackState next = new([.. current.Stack.Where(popup => popup.Id != open.Id)]);
            if (_Store.TryReplace(Stack, current, next))
            {
                return true;
            }
        }
    }

    /// <summary>Completes the outcome of a popup that left the stack.</summary>
    /// <param name="id">The id.</param>
    /// <param name="pending">The outcome.</param>
    /// <param name="answer">The untyped answer.</param>
    /// <param name="values">The typed values, or null.</param>
    private void _Complete(PopupId id, Pending pending, PopupAnswer answer, object? values)
    {
        _ = _Pending.TryRemove(id.Value, out _);
        _ = pending.Answer.TrySetResult(answer);
        pending.Typed?.Invoke(answer.Answered, answer.Button, values);
    }

    /// <summary>The refusal of an id that is not open.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The error.</returns>
    private static CommandError _NotOpen(PopupId id) => new(CommandErrorCode.NotFound, Invariant($"Popup {id.Value} is not open."), "id");

    /// <summary>The outcome of one open popup.</summary>
    /// <param name="Type">Its type.</param>
    /// <param name="Answer">The untyped outcome.</param>
    /// <param name="Typed">Completes a typed handle, or null.</param>
    private sealed record Pending(PopupType Type, TaskCompletionSource<PopupAnswer> Answer, Action<bool, string?,
        object?>? Typed);

    #endregion
}

/// <summary>An accepted answer whose answer command runs after the popup closed.</summary>
/// <param name="TypeId">The popup type (for the Error of a refused run).</param>
/// <param name="Command">The popup type's <see cref="PopupType.AnswerCommand"/>.</param>
/// <param name="ValuesJson">The answered values; the command's parameters.</param>
/// <param name="Origin">The answerer's origin; the command runs with it.</param>
internal readonly record struct PendingAnswer(string TypeId, CommandDefinition Command, string ValuesJson,
    CommandOrigin Origin);
