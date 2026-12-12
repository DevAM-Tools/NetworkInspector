// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>A kind of dashboard widget: id, title, smallest width, and its state. Typed by
/// <see cref="WidgetType{TState}"/> (a plain
/// widget: its state lives only while the application runs) and <see cref="PersistentWidgetType{TState}"/> (its state
/// is stored with
/// the layout and restored by the type). Immutable.</summary>
/// <remarks>The kind is the type, never a flag: a plain type cannot be asked to store, and a persistent type cannot
/// exist without a
/// state version. Domain: docs/domain/ui-terms.md § Persistent widget.</remarks>
public abstract class WidgetType
{
    /// <summary>Checks and stores the common members.</summary>
    /// <param name="id">Dot-separated camel-case words, at most 100 characters.</param>
    /// <param name="title">The title.</param>
    /// <param name="minWidthRem">The smallest width, 1 to 200 rem.</param>
    /// <param name="owner">Who declares it.</param>
    /// <param name="hasStatusLine">Whether its widgets show a status line.</param>
    /// <exception cref="ArgumentException">A value breaks its rule.</exception>
    private protected WidgetType(string id, LocalText title, double minWidthRem, string owner, bool hasStatusLine)
    {
        HasStatusLine = hasStatusLine;
        ArgumentNullException.ThrowIfNull(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        if (!UiStateStore.IsValidName(id, PopupType.MaxIdLength))
        {
            throw new ArgumentException(Invariant(
                $"The widget type id '{StrictParameters.Clip(id ?? string.Empty)}' is not dot-separated camel-case words of at most {PopupType.MaxIdLength} characters."),
                nameof(id));
        }

        if (!double.IsFinite(minWidthRem) || minWidthRem is < 1 or > 200)
        {
            throw new ArgumentException(Invariant($"The smallest width of widget type {id} must be 1 to 200 rem."), nameof(minWidthRem));
        }

        Id = id;
        Title = title;
        MinWidthRem = minWidthRem;
        Owner = owner;
    }

    /// <summary>The id, for example <c>sample.counter</c>.</summary>
    public string Id { get; }

    /// <summary>The title.</summary>
    public LocalText Title { get; }

    /// <summary>The smallest width in rem.</summary>
    public double MinWidthRem { get; }

    /// <summary>Who declares it.</summary>
    public string Owner { get; }

    /// <summary>Whether its widgets show a status line (a state and text parts under the body). Without one the frame
    /// draws no line,
    /// the body takes the space, and a status set for its widgets is refused.</summary>
    public bool HasStatusLine { get; }

    /// <summary>The state as compact JSON when a widget is created without one.</summary>
    internal abstract string DefaultStateJson { get; }

    /// <summary>The shape of the state.</summary>
    internal abstract ParameterShape StateShape { get; }

    /// <summary>The state version written with the state of its widgets:
    /// <see cref="PersistentWidgetType{TState}.StateVersion"/> for a
    /// persistent type, 0 for a plain type, whose state is never stored.</summary>
    internal virtual int StoredStateVersion => 0;

    /// <summary>Whether the state of its widgets is stored with the layout (a
    /// <see cref="PersistentWidgetType{TState}"/>).</summary>
    internal bool IsPersistent => StoredStateVersion > 0;

    /// <summary>Turns a stored state into the current state of a widget of this type, at the restore of the UI state
    /// file. A plain type
    /// refuses every stored state silently: its widgets start with the default state.</summary>
    /// <param name="widget">The widget, named in the Warning.</param>
    /// <param name="version">The stored state version, 1 or more (a state stored without one is version 1).</param>
    /// <param name="json">The stored state as JSON text (untrusted: it comes from a file a person can edit).</param>
    /// <param name="state">The current state as compact JSON when the method returns <see langword="true"/>.</param>
    /// <param name="warning">Why the stored state is not used, as one Warning sentence; null for a silent
    /// refusal.</param>
    /// <returns><see langword="true"/> when <paramref name="state"/> replaces the default state.</returns>
    internal virtual bool TryRestore(long widget, int version, string json, [NotNullWhen(true)] out string? state,
        out string? warning)
    {
        state = null;
        warning = null;
        return false;
    }

    /// <summary>The state a widget of this type starts with, given what the layout stored for it: the one restore path
    /// of the UI state
    /// file at the start and of the dashboard when a plugin's type registers later. A plain type takes its default
    /// without a Warning
    /// (a stored state is dropped); a persistent type hands the stored state and its version to
    /// <see cref="TryRestore"/>, and an
    /// unreadable version, a refusal, or a restore step that throws gives the default and one Warning naming the widget
    /// and the
    /// reason.</summary>
    /// <param name="widget">The widget, named in the Warning.</param>
    /// <param name="version">The stored state version: 1 or more, or 0 when the stored value is no whole number from
    /// 1.</param>
    /// <param name="state">The stored state text (untrusted), or empty when none is stored.</param>
    /// <param name="warn">Receives the one Warning sentence, if any.</param>
    /// <returns>The state as compact JSON.</returns>
    /// <remarks>Security: only this type's strict read or its own restore step turns the stored text into a state;
    /// every refusal
    /// costs only this widget. A Warning echoes the version as a parsed number and the reason of the type's code, never
    /// stored text;
    /// its length is bounded by <c>messages.textSize</c>.</remarks>
    internal string RestoreStored(long widget, int version, string state, Action<string> warn)
    {
        if (!IsPersistent || state.Length == 0)
        {
            return DefaultStateJson;
        }

        // A version that is no whole number from 1 is damage; the reader passes 0 for it.
        if (version < 1)
        {
            warn(Invariant($"The state of widget {widget} ({Id}) has no valid state version; its default state is used."));
            return DefaultStateJson;
        }

        if (TryRestore(widget, version, state, out string? restored, out string? warning))
        {
            return restored;
        }

        if (warning is not null)
        {
            warn(warning);
        }

        return DefaultStateJson;
    }

    /// <summary>The state of a widget of this type as a layout export carries it. A plain type exports no state; a
    /// persistent type
    /// runs its <see cref="PersistentWidgetType{TState}.Export"/> step, which leaves out what must not leave this
    /// machine.</summary>
    /// <param name="stateJson">The current state as compact JSON (written by this type, so it reads).</param>
    /// <param name="exported">The state to export as compact JSON, or null for none (a plain type).</param>
    /// <param name="problem">Why the state cannot be exported (the export step failed); null on success.</param>
    /// <returns><see langword="true"/> unless the export step failed.</returns>
    internal virtual bool TryExportState(string stateJson, out string? exported, [NotNullWhen(
        false)] out string? problem)
    {
        exported = null;
        problem = null;
        return true;
    }
}

/// <summary>A widget type with a typed state that lives only while the application runs (a plain widget): its widgets
/// start with the
/// default state, or the state the creation chose, and every window shows a change of it; the state is never written to
/// the stored
/// layout. Derive a stored state with <see cref="PersistentWidgetType{TState}"/>.</summary>
/// <typeparam name="TState">The state record.</typeparam>
/// <example>
/// <code>
/// builder.Widgets.Add&lt;ClockWidget, ClockWidgetState&gt;(new WidgetType&lt;ClockWidgetState&gt;("sample.clock",
/// title, 16, new("local"), owner));
/// </code>
/// </example>
public class WidgetType<TState> : WidgetType
    where TState : class
{
    /// <summary>Declares a widget type.</summary>
    /// <param name="id">Dot-separated camel-case words, at most 100 characters.</param>
    /// <param name="title">The title.</param>
    /// <param name="minWidthRem">The smallest width, 1 to 200 rem.</param>
    /// <param name="defaultState">The state of a new widget; must serialize.</param>
    /// <param name="owner">Who declares it.</param>
    /// <param name="creationPopup">The popup that asks for the state of a new widget, or null.</param>
    /// <param name="hasStatusLine">Whether its widgets show a status line; default true. False: the frame draws none
    /// and the body
    /// takes its space.</param>
    /// <exception cref="ArgumentException">A value breaks its rule or the default state cannot be written as
    /// JSON.</exception>
    public WidgetType(string id, LocalText title, double minWidthRem, TState defaultState, string owner,
        PopupType<TState, TState>? creationPopup = null, bool hasStatusLine = true)
        : base(id, title, minWidthRem, owner, hasStatusLine)
    {
        ArgumentNullException.ThrowIfNull(defaultState);
        DefaultState = defaultState;
        CreationPopup = creationPopup;

        // Serialized once here: a state the JSON options cannot write would break the layout file later.
        try
        {
            Shape = new();
            DefaultStateJson = JsonSerializer.Serialize(defaultState, Shape.Typed);
        }
        catch (Exception exception) when (exception is NotSupportedException
            or InvalidOperationException
            or JsonException
            or ArgumentException)
        {
            throw new ArgumentException(Invariant($"The default state of widget type {id} cannot be written as JSON: {exception.Message}"),
                nameof(defaultState), exception);
        }
    }

    /// <summary>The state of a new widget.</summary>
    public TState DefaultState { get; }

    /// <summary>The popup that asks for the state of a new widget, or null.</summary>
    public PopupType<TState, TState>? CreationPopup { get; }

    /// <summary>The typed shape of the state.</summary>
    internal ParameterShape<TState> Shape { get; }

    /// <inheritdoc/>
    internal override string DefaultStateJson { get; }

    /// <inheritdoc/>
    internal override ParameterShape StateShape => Shape;
}

/// <summary>A widget type whose state is stored with the layout and travels in exports (a persistent widget); it owns
/// the version
/// of that state and its restore: at the next start the type checks, converts, or refuses what was stored.</summary>
/// <typeparam name="TState">The state record of the current version.</typeparam>
/// <remarks>Restore contract, run once per stored widget when the UI state file is read at the start: a stored version
/// newer than
/// <see cref="StateVersion"/> is never handed to the type; otherwise <see cref="Restore"/> gets the stored version and
/// text, or,
/// without a restore step, the current version is read strictly and an older one is refused. A refusal or an exception
/// gives the
/// widget at its place with the default state and one Warning naming the widget and the reason; the other widgets stay
/// unchanged.
/// A state stored before versions existed is version 1. Immutable once constructed; thread-safe.</remarks>
/// <example>
/// <code>
/// builder.Widgets.Add&lt;CounterWidget, CounterWidgetState&gt;(new PersistentWidgetType&lt;CounterWidgetState&gt;(
///     "sample.counter", title, 18, new CounterWidgetState(0), owner, stateVersion: 2)
/// {
///     Restore = stored =&gt; CounterWidgetState.TryRead(stored.Json, out CounterWidgetState? state)
///         ? WidgetRestore.Ok(state)
///         : WidgetRestore.Refused&lt;CounterWidgetState&gt;("not a counter state"),
/// });
/// </code>
/// </example>
/// <seealso cref="StoredWidgetState"/>
/// <seealso cref="WidgetRestore{TState}"/>
public sealed class PersistentWidgetType<TState> : WidgetType<TState>
    where TState : class
{
    /// <summary>Declares a persistent widget type.</summary>
    /// <param name="id">Dot-separated camel-case words, at most 100 characters.</param>
    /// <param name="title">The title.</param>
    /// <param name="minWidthRem">The smallest width, 1 to 200 rem.</param>
    /// <param name="defaultState">The state of a new widget and of a widget whose stored state is refused; must
    /// serialize.</param>
    /// <param name="owner">Who declares it.</param>
    /// <param name="stateVersion">The version of <typeparamref name="TState"/>, 1 or more; raise it when the stored
    /// shape or meaning
    /// changes, and convert the older versions in <see cref="Restore"/>.</param>
    /// <param name="creationPopup">The popup that asks for the state of a new widget, or null.</param>
    /// <param name="hasStatusLine">Whether its widgets show a status line; default true.</param>
    /// <exception cref="ArgumentException">A value breaks its rule or the default state cannot be written as
    /// JSON.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="stateVersion"/> is less than 1.</exception>
    public PersistentWidgetType(string id, LocalText title, double minWidthRem, TState defaultState, string owner,
        int stateVersion,
        PopupType<TState, TState>? creationPopup = null, bool hasStatusLine = true)
        : base(id, title, minWidthRem, defaultState, owner, creationPopup, hasStatusLine)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(stateVersion, 1);
        StateVersion = stateVersion;
    }

    /// <summary>The version of the state this type writes and reads, 1 or more.</summary>
    public int StateVersion { get; }

    /// <summary>The restore step: checks a stored state of version 1 to <see cref="StateVersion"/>, converts an older
    /// one, or refuses it
    /// with a reason. Null: only the current version is read (strictly, with the base's JSON rules), and an older one
    /// is refused. The
    /// stored text is untrusted input: read it strictly and check every value as at any trust boundary. A throw counts
    /// as a refusal.
    /// Runs on the start thread while the UI state file is read, or, for a type that registers later (a plugin's), on
    /// queue
    /// <c>app</c> right after the plugins load; either way it must return promptly.</summary>
    public Func<StoredWidgetState, WidgetRestore<TState>>? Restore { get; init; }

    /// <summary>Leaves parts of the state out of a layout export (a path of this machine, a cache, a secret). Null: the
    /// whole state
    /// travels. The stored layout keeps the whole state; only the document of <c>dashboard.export</c> (a file, the
    /// clipboard, an
    /// agent's answer) carries what this step returns. It runs when the layout is exported, on the thread of the
    /// command, and must
    /// return promptly; a throw or a null answer refuses the export with a sentence naming the type.</summary>
    public Func<TState, TState>? Export { get; init; }

    /// <inheritdoc/>
    internal override int StoredStateVersion => StateVersion;

    /// <inheritdoc/>
    /// <remarks>Security: the export step decides what leaves the machine; the base adds nothing of its own (no path,
    /// user, machine,
    /// or token). Threat: a state that holds a local path or a secret travels to another person. Mitigation: the type's
    /// own step
    /// strips it before the document is written, and a step that fails refuses the whole export instead of writing the
    /// state it
    /// could not strip. Rejected: exporting the state unchanged when the step throws (the private part would leave).
    /// Residual
    /// risk: a type without an export step exports its whole state; its author decides.</remarks>
    internal override bool TryExportState(string stateJson, out string? exported, [NotNullWhen(
        false)] out string? problem)
    {
        if (Export is null)
        {
            exported = stateJson;
            problem = null;
            return true;
        }

        // The type's own step runs on the typed state; a throw or a null answer is its failure, so nothing it meant to
        // strip leaves.
        try
        {
            TState? state = JsonSerializer.Deserialize(stateJson, Shape.Typed);
            TState? kept = state is null
                ? null
                : Export(state);
            if (kept is not null)
            {
                exported = JsonSerializer.Serialize(kept, Shape.Typed);
                problem = null;
                return true;
            }

            problem = Invariant($"The export step of widget type {Id} returned no state; the layout is not exported.");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            problem = Invariant($"The export step of widget type {Id} failed: {SafeExceptionText.Message(exception)}. The layout is not exported.");
        }

        exported = null;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>Security: the stored text comes from a file a person can edit. It is valid JSON of bounded size and
    /// depth here (the
    /// file was parsed under <c>ui.stateFileSize</c> and depth 64), and only this type's strict read or its own restore
    /// step turns it
    /// into a state. Threat: a tampered state smuggles values past the type, or a restore step that throws stops the
    /// start or drops
    /// the layout. Mitigation: a version newer than the type reads is refused before the type sees the text; the
    /// restore step runs
    /// inside a catch that turns any exception into a refusal of this widget only. Rejected: trusting the text as the
    /// current version
    /// (an older or newer shape would be read as if it were current), and letting the exception escape (one plugin's
    /// defect would
    /// cost every widget). Residual risk: a restore step that hangs delays the start or holds queue <c>app</c>; no call
    /// bound applies (an abandoned restore
    /// could not be undone), and the step is trusted in-process code.</remarks>
    internal override bool TryRestore(long widget, int version, string json, [NotNullWhen(true)] out string? state,
        out string? warning)
    {
        state = null;

        // A newer version: written by a newer build of the type; reading it as the current one would misread it.
        if (version > StateVersion)
        {
            warning = Invariant($"The state of widget {widget} ({Id}) has version {version}; this type reads up to {StateVersion}. Its default state is used.");
            return false;
        }

        if (Restore is null)
        {
            return _TryReadCurrent(widget, version, json, out state, out warning);
        }

        // The type's own step decides; a throw is its refusal, so one defect costs only this widget.
        WidgetRestore<TState> outcome;
        try
        {
            outcome = Restore(new StoredWidgetState(version, json));
            if (outcome.State is not null)
            {
                state = JsonSerializer.Serialize(outcome.State, Shape.Typed);
                warning = null;
                return true;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            warning = Invariant($"The restore step of widget {widget} ({Id}) failed: {SafeExceptionText.Message(exception)}. Its default state is used.");
            return false;
        }

        warning = _Refused(widget, outcome.Refusal ?? "the restore step returned no state");
        return false;
    }

    /// <summary>Without a restore step: the current version is read strictly; an older one is refused.</summary>
    /// <param name="widget">The widget, named in the Warning.</param>
    /// <param name="version">The stored version, at most <see cref="StateVersion"/>.</param>
    /// <param name="json">The stored state (untrusted).</param>
    /// <param name="state">The compact state when read.</param>
    /// <param name="warning">Why not, when not read.</param>
    /// <returns><see langword="true"/> when read.</returns>
    private bool _TryReadCurrent(long widget, int version, string json, [NotNullWhen(true)] out string? state,
        out string? warning)
    {
        state = null;
        if (version < StateVersion)
        {
            warning = _Refused(widget, Invariant($"version {version} is older than {StateVersion}, and the type has no restore step"));
            return false;
        }

        if (!StrictParameters.TryRead(Encoding.UTF8.GetBytes(json), Shape, Invariant($"widget type {Id}"), out TState? typed,
            out _))
        {
            warning = Invariant($"The state of widget {widget} ({Id}) cannot be read; its default state is used.");
            return false;
        }

        state = JsonSerializer.Serialize(typed, Shape.Typed);
        warning = null;
        return true;
    }

    /// <summary>The Warning of a refused state.</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="reason">The reason, from the restore step or the base.</param>
    /// <returns>The sentence.</returns>
    private string _Refused(long widget, string reason) =>
        Invariant($"The state of widget {widget} ({Id}) was refused: {reason}. Its default state is used.");
}

/// <summary>A state as the layout stored it, handed to <see cref="PersistentWidgetType{TState}.Restore"/>.</summary>
/// <param name="Version">The stored state version, 1 to the type's
/// <see cref="PersistentWidgetType{TState}.StateVersion"/>; a state
/// stored before versions existed is 1.</param>
/// <param name="Json">The stored state as JSON text: valid JSON of bounded size, otherwise untrusted (a person can edit
/// the file).</param>
public readonly record struct StoredWidgetState(int Version, string Json);

/// <summary>The answer of a restore step: the state to use, or the reason it is refused.</summary>
/// <typeparam name="TState">The state record.</typeparam>
/// <param name="State">The state of the current version, or null when refused.</param>
/// <param name="Refusal">Why the stored state is refused, named in the Warning; null when <paramref name="State"/> is
/// set.</param>
/// <remarks>Create it with <see cref="WidgetRestore.Ok{TState}"/> or <see cref="WidgetRestore.Refused{TState}"/>; a
/// default value
/// counts as a refusal without a reason.</remarks>
/// <seealso cref="WidgetRestore"/>
public readonly record struct WidgetRestore<TState>(TState? State, string? Refusal)
    where TState : class;

/// <summary>Creates the answers of a restore step. The factories live here because a static member on the generic
/// struct breaks
/// CA1000 (as <see cref="CommandResult"/> does for command answers). Stateless; thread-safe.</summary>
public static class WidgetRestore
{
    /// <summary>Uses <paramref name="state"/> as the widget's state.</summary>
    /// <typeparam name="TState">The state record.</typeparam>
    /// <param name="state">The checked or converted state.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    public static WidgetRestore<TState> Ok<TState>(TState state)
        where TState : class
    {
        ArgumentNullException.ThrowIfNull(state);
        return new WidgetRestore<TState>(state, null);
    }

    /// <summary>Refuses the stored state: the widget gets its default state, and one Warning names it and
    /// <paramref name="reason"/>.</summary>
    /// <typeparam name="TState">The state record.</typeparam>
    /// <param name="reason">Why, in English, for example <c>the value is negative</c>.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is null, empty, or white space.</exception>
    public static WidgetRestore<TState> Refused<TState>(string reason)
        where TState : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new WidgetRestore<TState>(null, reason);
    }
}

/// <summary>The id of a widget; never reused.</summary>
/// <param name="Value">The number, from 1.</param>
public readonly record struct WidgetId(long Value);

/// <summary>Where a widget is shown.</summary>
public enum WidgetPlacement : byte
{
    /// <summary>In a dashboard column.</summary>
    Docked,

    /// <summary>In a window of its own.</summary>
    Detached,
}

/// <summary>One widget of the dashboard.</summary>
/// <param name="Widget">The id.</param>
/// <param name="TypeId">The widget type (also of a type no one registered this run).</param>
/// <param name="WidthShare">The share of the width, positive.</param>
/// <param name="Placement">Docked or detached.</param>
/// <param name="StateJson">The state as compact JSON.</param>
/// <param name="Color">The widget color from the palette, 1 to <see cref="DataPalette.Count"/>, or null for none. Sync:
/// <c>WidgetCommands.SetColor</c> (the range), the web frame's palette (<c>WidgetFrame</c>, the classes
/// <c>ni-widget-c{n}</c>), and the
/// tokens <c>data-1</c> to <c>data-10</c> of <c>StyleValues</c>.</param>
public sealed record DashboardColumn(WidgetId Widget, string TypeId, double WidthShare, WidgetPlacement Placement,
    string StateJson,
    int? Color = null)
{
    /// <summary>The stored version of <see cref="StateJson"/> while it is still the text the UI state file held,
    /// because its type was
    /// not registered when the file was read (a plugin that loads later or is missing): 1 or more, or 0 for a stored
    /// value that is no
    /// whole number from 1. Null once the state is the current version of its type (restored, created, or set). The
    /// file writes this
    /// version back, so a state the type never restored keeps its version and is never labelled as the current
    /// one.</summary>
    /// <remarks>
    /// Sync: <c>UiStateFile</c> (sets it at the restore, writes it as <c>stateVersion</c>),
    /// <c>DashboardState.RestoreKept</c>
    /// (restores and clears it when the type registers), and <c>DashboardState.TrySetState</c> (clears it).</remarks>
    internal int? KeptStateVersion { get; init; }
}

/// <summary>The dashboard: its widgets in column order.</summary>
/// <param name="Columns">The widgets.</param>
public sealed record DashboardLayout(IReadOnlyList<DashboardColumn> Columns)
{
    /// <summary>Equal when the columns are equal in order (a record compares a list by reference otherwise).</summary>
    /// <param name="other">The other layout.</param>
    /// <returns><see langword="true"/> when equal.</returns>
    public bool Equals(DashboardLayout? other) => other is not null && Columns.SequenceEqual(other.Columns);

    /// <summary>The hash of the columns.</summary>
    /// <returns>The hash.</returns>
    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (DashboardColumn column in Columns)
        {
            hash.Add(column);
        }

        return hash.ToHashCode();
    }
}

/// <summary>The rules of the dashboard that windows apply. Stateless; thread-safe.</summary>
public static class DashboardRules
{
    /// <summary>The visible prefix of the columns for one window: the longest prefix whose smallest widths fit, at
    /// least one.</summary>
    /// <param name="minWidthsPx">The smallest widths of the columns in pixels, in column order.</param>
    /// <param name="availablePx">The width of the window; not finite or negative counts as 0 (it comes from a window
    /// script).</param>
    /// <returns>0 for no column, else 1 to the number of columns.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="minWidthsPx"/> is null.</exception>
    public static int VisibleCount(IReadOnlyList<double> minWidthsPx, double availablePx)
    {
        ArgumentNullException.ThrowIfNull(minWidthsPx);
        if (minWidthsPx.Count == 0)
        {
            return 0;
        }

        double available = double.IsFinite(availablePx) && availablePx > 0
            ? availablePx
            : 0;
        double sum = 0;
        int count = 0;
        foreach (double width in minWidthsPx)
        {
            sum += width;
            if (sum > available)
            {
                break;
            }

            count++;
        }

        return Math.Max(1, count);
    }
}

/// <summary>Where the dashboard commands read and set the status lines of widgets: the web package keeps them (one
/// latest value per
/// widget for every window) and connects itself through <see cref="WidgetRegistry.StatusRoute"/> at build. Not for
/// applications:
/// an application sets a line through the web package's widget statuses.</summary>
/// <remarks>Implementations are thread-safe: the commands call them from any thread.</remarks>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public interface IWidgetStatusRoute
{
    /// <summary>The status line a widget shows now.</summary>
    /// <param name="widget">The widget.</param>
    /// <returns>The status, or null when none was set or its type has no line.</returns>
    WidgetStatusItem? Read(WidgetId widget);

    /// <summary>Sets a widget's status line for every window.</summary>
    /// <param name="widget">The widget.</param>
    /// <param name="status">The status; its state is one of <see cref="WidgetStatusItem.States"/>.</param>
    /// <param name="error">Why not: the widget does not exist, its type has no line, or the state is unknown.</param>
    /// <returns><see langword="true"/> when set.</returns>
    bool TrySet(WidgetId widget, WidgetStatusItem status, [NotNullWhen(false)] out CommandError? error);

    /// <summary>Drops the status line of a widget that left the dashboard (<c>widget.close</c>,
    /// <c>dashboard.reset</c>), so a closed
    /// widget keeps no memory; a widget without a line is no error.</summary>
    /// <param name="widget">The widget.</param>
    void Forget(WidgetId widget);
}

/// <summary>
/// The widget types of the application, the base, and the plugins (added at commit), and the default dashboard.
/// Thread-safe: an
/// immutable dictionary replaced by compare-exchange.
/// </summary>
public sealed class WidgetRegistry
{
    /// <summary>One registered type and the plugin that published it.</summary>
    /// <param name="Type">The type.</param>
    /// <param name="Plugin">The unique name of the plugin that published it, or null for the application's and the
    /// base's types.</param>
    private sealed record Registered(WidgetType Type, string? Plugin);

    /// <summary>The types by id, each with its plugin; one dictionary, so a reader never sees a type without its
    /// plugin.</summary>
    private FrozenDictionary<string, Registered> _Types = FrozenDictionary<string, Registered>.Empty;

    /// <summary>The value of <see cref="StatusRoute"/>.</summary>
    private IWidgetStatusRoute? _StatusRoute;

    /// <summary>Where <c>dashboard.read</c> reads and <c>widget.setStatus</c> sets the status lines; null without a web
    /// package (the
    /// read then answers no status and the set is refused). The web package sets it at build; not for
    /// applications.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public IWidgetStatusRoute? StatusRoute
    {
        get => Volatile.Read(ref _StatusRoute);
        set => Volatile.Write(ref _StatusRoute, value);
    }

    /// <summary>The default dashboard.</summary>
    private DashboardLayout _DefaultLayout = new(Array.AsReadOnly(Array.Empty<DashboardColumn>()));

    /// <summary>1 once layout configuration is frozen at build; <see cref="TryAdd(WidgetType, out string?)"/> stays
    /// open for plugins.</summary>
    private int _LayoutConfigFrozen;

    /// <summary>1 after <see cref="DisableLayoutPersistence"/> was called.</summary>
    private int _LayoutPersistenceDisabled;

    /// <summary>Creates the empty registry of one builder.</summary>
    internal WidgetRegistry()
    {
    }

    /// <summary>Whether dashboard layout persistence is enabled (the default); <see langword="false"/> after
    /// <see cref="DisableLayoutPersistence"/>.</summary>
    public bool IsLayoutPersistenceEnabled => Volatile.Read(ref _LayoutPersistenceDisabled) == 0;

    /// <summary>Disables dashboard layout persistence for this application run: the dashboard starts from
    /// <see cref="DefaultLayout"/>, neither reads nor writes <c>"dashboard"</c> in <c>ui-state.json</c>, and omits the
    /// dashboard layout menu, layout transfer/reset commands, and <c>ui.layoutImportSize</c>. Idempotent before
    /// build.</summary>
    /// <exception cref="InvalidOperationException">Called after the core was built.</exception>
    public void DisableLayoutPersistence()
    {
        _ThrowIfLayoutConfigFrozen();
        Volatile.Write(ref _LayoutPersistenceDisabled, 1);
    }

    /// <summary>The dashboard of a first start and of <c>dashboard.reset</c>; every type must be registered at
    /// build.</summary>
    /// <exception cref="ArgumentNullException">Set to null.</exception>
    /// <exception cref="InvalidOperationException">Set after the core was built.</exception>
    public DashboardLayout DefaultLayout
    {
        get => Volatile.Read(ref _DefaultLayout);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _ThrowIfLayoutConfigFrozen();
            Volatile.Write(ref _DefaultLayout, value);
        }
    }

    /// <summary>Throws when layout configuration was frozen by build.</summary>
    private void _ThrowIfLayoutConfigFrozen()
    {
        if (Volatile.Read(ref _LayoutConfigFrozen) != 0)
        {
            throw new InvalidOperationException("Dashboard layout configuration cannot be changed after build.");
        }
    }

    /// <summary>Adds a widget type.</summary>
    /// <param name="type">The type.</param>
    /// <param name="problem"><c>Widget type '{id}' exists already (owner {owner}).</c></param>
    /// <returns><see langword="true"/> when added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    public bool TryAdd(WidgetType type, [NotNullWhen(false)] out string? problem) => TryAdd(type, null, out problem);

    /// <summary>Adds a widget type and remembers the plugin that published it, so a layout export names the plugin a
    /// colleague needs.</summary>
    /// <param name="type">The type.</param>
    /// <param name="plugin">The unique name of the publishing plugin, or null for the application's and the base's
    /// types.</param>
    /// <param name="problem"><c>Widget type '{id}' exists already (owner {owner}).</c></param>
    /// <returns><see langword="true"/> when added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is null.</exception>
    internal bool TryAdd(WidgetType type, string? plugin, [NotNullWhen(false)] out string? problem)
    {
        ArgumentNullException.ThrowIfNull(type);
        while (true)
        {
            FrozenDictionary<string, Registered> current = Volatile.Read(ref _Types);
            if (current.TryGetValue(type.Id, out Registered? existing))
            {
                problem = Invariant($"Widget type '{type.Id}' exists already (owner {existing.Type.Owner}).");
                return false;
            }

            Dictionary<string, Registered> next = new(current, StringComparer.Ordinal) { [type.Id] = new Registered(
                type, plugin) };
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
    /// <remarks>One volatile read and a lookup; thread-safe.</remarks>
    public bool TryGet(string id, [NotNullWhen(true)] out WidgetType? type)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (Volatile.Read(ref _Types).TryGetValue(id, out Registered? registered))
        {
            type = registered.Type;
            return true;
        }

        type = null;
        return false;
    }

    /// <summary>The unique name of the plugin that published a type, for the <c>plugin</c> member of a layout
    /// export.</summary>
    /// <param name="id">The type id.</param>
    /// <returns>The plugin name, or null for a type of the application or the base and for a type no one
    /// registered.</returns>
    /// <remarks>One volatile read and a lookup; thread-safe.</remarks>
    internal string? PluginOf(string id) => Volatile.Read(ref _Types).TryGetValue(id, out Registered? registered)
        ? registered.Plugin
        : null;

    /// <summary>Checks the default dashboard at build, copies it into immutable owned storage, and freezes layout
    /// configuration (while keeping <see cref="TryAdd(WidgetType, out string?)"/> open for plugins).</summary>
    /// <param name="problem">One sentence naming the first invalid property.</param>
    /// <returns><see langword="false"/> when any rule is broken.</returns>
    internal bool TryCheckDefault([NotNullWhen(false)] out string? problem)
    {
        DashboardLayout layout = Volatile.Read(ref _DefaultLayout);
        IReadOnlyList<DashboardColumn>? columns = layout.Columns;
        if (columns is null)
        {
            problem = "The default dashboard has no column list.";
            return false;
        }

        long maxWidgets = BaseAppLimits.UiWidgets.DefaultValue.Ceiling;
        if (columns.Count > maxWidgets)
        {
            problem = Invariant($"The default dashboard holds {columns.Count} widgets; the built-in limit is {maxWidgets}.");
            return false;
        }

        DashboardColumn[] snapshot = new DashboardColumn[columns.Count];
        HashSet<long> seenIds = [];
        for (int index = 0; index < columns.Count; index++)
        {
            DashboardColumn? column = columns[index];
            if (column is null)
            {
                problem = Invariant($"Default dashboard entry {index + 1} is null.");
                return false;
            }

            if (column.Widget.Value <= 0 || !seenIds.Add(column.Widget.Value))
            {
                problem = "The default dashboard needs unique positive widget IDs.";
                return false;
            }

            if (string.IsNullOrEmpty(column.TypeId) || !TryGet(column.TypeId, out WidgetType? type))
            {
                problem = Invariant($"The default dashboard names the widget type {column.TypeId}, which no one registered.");
                return false;
            }

            if (column.Placement != WidgetPlacement.Docked)
            {
                problem = Invariant($"Default dashboard widget {column.Widget.Value} must be docked.");
                return false;
            }

            if (!double.IsFinite(column.WidthShare) || column.WidthShare <= 0)
            {
                problem = Invariant($"Default dashboard widget {column.Widget.Value} has no valid width share.");
                return false;
            }

            if (!DataPalette.IsColor(column.Color))
            {
                problem = Invariant($"Default dashboard widget {column.Widget.Value} has no valid palette color.");
                return false;
            }

            if (column.StateJson is null)
            {
                problem = Invariant($"Default dashboard widget {column.Widget.Value} has no state JSON.");
                return false;
            }

            if (!_TryNormalizeDefaultState(type, column.Widget.Value, column.StateJson, out string? normalizedState,
                out problem))
            {
                return false;
            }

            snapshot[index] = new DashboardColumn(column.Widget, type.Id, column.WidthShare, WidgetPlacement.Docked,
                normalizedState, column.Color);
        }

        Volatile.Write(ref _DefaultLayout, new DashboardLayout(Array.AsReadOnly(snapshot)));
        Volatile.Write(ref _LayoutConfigFrozen, 1);
        problem = null;
        return true;
    }

    /// <summary>Validates and normalizes one default column's state JSON.</summary>
    /// <param name="type">The registered widget type.</param>
    /// <param name="widgetId">The widget id, for error messages.</param>
    /// <param name="stateJson">The declared state JSON (non-null).</param>
    /// <param name="normalized">The compact normalized state JSON.</param>
    /// <param name="problem">Why the state is invalid.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    private static bool _TryNormalizeDefaultState(WidgetType type, long widgetId, string stateJson,
        [NotNullWhen(true)] out string? normalized, [NotNullWhen(false)] out string? problem)
    {
        if (stateJson.Length == 0)
        {
            normalized = type.DefaultStateJson;
            problem = null;
            return true;
        }

        if (type.IsPersistent)
        {
            if (type.TryRestore(widgetId, type.StoredStateVersion, stateJson, out string? restored,
                out string? warning))
            {
                normalized = restored;
                problem = null;
                return true;
            }

            normalized = null;
            problem = warning ?? Invariant($"The default state of widget {widgetId} ({type.Id}) is not valid.");
            return false;
        }

        if (!StrictParameters.TryRead(Encoding.UTF8.GetBytes(stateJson), type.StateShape,
            Invariant($"widget type {type.Id}"), out object? value, out CommandError readError))
        {
            normalized = null;
            problem = Invariant($"Default dashboard widget {widgetId} ({type.Id}): {readError.Message}");
            return false;
        }

        normalized = JsonSerializer.Serialize(value, type.StateShape.TypeInfo);
        problem = null;
        return true;
    }
}
