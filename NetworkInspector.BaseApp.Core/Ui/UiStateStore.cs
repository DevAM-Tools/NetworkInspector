// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>
/// One named part of the shared UI state: a value and its version, published together as one immutable pair. Every
/// window and
/// agent reads the same value; only a command handler changes it (<see cref="UiStateStore.Set{T}"/>).
/// </summary>
/// <typeparam name="T">The value type; immutable by contract (records).</typeparam>
/// <remarks>Thread safety: reads are one volatile read of the pair; a change replaces the pair by
/// compare-exchange.</remarks>
/// <seealso cref="UiStateStore"/>
public sealed class UiStatePart<T>
    where T : class
{
    #region State

    /// <summary>The value and its version, replaced as a whole.</summary>
    private PartValue _Current;

    /// <summary>The watches of this part; replaced as a whole by compare-exchange.</summary>
    private StateWatch<T>[] _Watches = [];

    /// <summary>Creates a part; only the store does.</summary>
    /// <param name="store">The store that owns it.</param>
    /// <param name="name">The part name.</param>
    /// <param name="initial">The initial value (version 0).</param>
    /// <param name="owner">Who added it.</param>
    internal UiStatePart(UiStateStore store, string name, T initial, string owner)
    {
        Store = store;
        Name = name;
        Owner = owner;
        _Current = new PartValue(initial, 0);
    }

    /// <summary>The part name, for example <c>ui.page</c>.</summary>
    public string Name { get; }

    /// <summary>The value now.</summary>
    public T Value => Volatile.Read(ref _Current).Value;

    /// <summary>The version now: +1 per change.</summary>
    public long Version => Volatile.Read(ref _Current).Version;

    /// <summary>The store that owns the part.</summary>
    internal UiStateStore Store { get; }

    /// <summary>Who added the part.</summary>
    internal string Owner { get; }

    /// <summary>The value and the version in one read.</summary>
    internal (object Value, long Version) Snapshot
    {
        get
        {
            PartValue current = Volatile.Read(ref _Current);
            return (current.Value, current.Version);
        }
    }

    #endregion

    #region Change

    /// <summary>Replaces the value unless it equals the current one; raises the version by one.</summary>
    /// <param name="value">The new value.</param>
    /// <returns><see langword="true"/> when the value changed.</returns>
    internal bool TrySwap(T value)
    {
        while (true)
        {
            PartValue current = Volatile.Read(ref _Current);
            if (EqualityComparer<T>.Default.Equals(current.Value, value))
            {
                return false;
            }

            PartValue next = new(value, current.Version + 1);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Current, next, current), current))
            {
                return true;
            }
        }
    }

    /// <summary>Replaces the value only when it is still <paramref name="expected"/> (the same reference); raises the
    /// version.</summary>
    /// <param name="expected">The value the caller read.</param>
    /// <param name="next">The new value.</param>
    /// <returns><see langword="false"/> when another change came first.</returns>
    internal bool TryReplace(T expected, T next)
    {
        PartValue current = Volatile.Read(ref _Current);
        return ReferenceEquals(current.Value, expected)
            && ReferenceEquals(Interlocked.CompareExchange(ref _Current, new PartValue(next, current.Version + 1),
                current), current);
    }

    /// <summary>Sets the value of a restore without a version step (the value is the start value of the run).</summary>
    /// <param name="value">The restored value.</param>
    internal void Restore(T value)
    {
        PartValue current = Volatile.Read(ref _Current);
        Volatile.Write(ref _Current, new PartValue(value, current.Version));
    }

    /// <summary>Tells every watch that the value changed.</summary>
    internal void Notify()
    {
        foreach (StateWatch<T> watch in Volatile.Read(ref _Watches))
        {
            watch.OnChanged();
        }
    }

    /// <summary>Adds a watch.</summary>
    /// <param name="watch">The watch.</param>
    internal void AddWatch(StateWatch<T> watch)
    {
        while (true)
        {
            StateWatch<T>[] current = Volatile.Read(ref _Watches);
            StateWatch<T>[] next = [.. current, watch];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Watches, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>Removes a watch.</summary>
    /// <param name="watch">The watch.</param>
    internal void RemoveWatch(StateWatch<T> watch)
    {
        while (true)
        {
            StateWatch<T>[] current = Volatile.Read(ref _Watches);
            int index = Array.IndexOf(current, watch);
            if (index < 0)
            {
                return;
            }

            StateWatch<T>[] next = [.. current[..index], .. current[(index + 1)..]];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Watches, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>The value and its version. Immutable.</summary>
    /// <param name="Value">The value.</param>
    /// <param name="Version">The version.</param>
    private sealed record PartValue(T Value, long Version);

    #endregion
}

/// <summary>
/// The shared UI state of the application: named parts that every window and agent reads, changed only inside command
/// handlers,
/// with coalescing watches so the refresh cost of a window is bounded however often a part changes.
/// </summary>
/// <remarks>Thread safety: parts are added on the build thread before the build (then the list is frozen); values
/// change by
/// compare-exchange; watches are copy-on-write arrays. <see cref="ReadJson"/> reads each part once.
/// <para>Invariant: every change is a command, so every window and agent hears of it.</para>
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para></remarks>
/// <seealso cref="UiStatePart{T}"/>
public sealed class UiStateStore
{
    #region State

    /// <summary>The prefix of the base parts.</summary>
    internal const string BasePrefix = "ui.";

    /// <summary>The longest part name.</summary>
    private const int _MaxNameLength = 100;

    /// <summary>The clock of the watches.</summary>
    private TimeProvider _Time;

    /// <summary>The parts in registration order with their JSON writers.</summary>
    private readonly List<(string Name, Func<(object Value, long Version)> Read, Type Type)> _Parts = [];

    /// <summary>The restore of each part by name, for the state file (written before the build only).</summary>
    private readonly Dictionary<string, Action<object>> _Restorers = new(StringComparer.Ordinal);

    /// <summary>Where a throwing watch is reported; set by <see cref="AttachMessages"/>.</summary>
    private IMessageSink? _Messages;

    /// <summary>Set by the build.</summary>
    private volatile bool _Frozen;

    /// <summary>Creates the store of one builder.</summary>
    /// <param name="time">The clock of the watches.</param>
    internal UiStateStore(TimeProvider time) => _Time = time;

    /// <summary>Attaches the hub that receives the Error of a throwing watch.</summary>
    /// <param name="messages">The hub.</param>
    internal void AttachMessages(IMessageSink messages) => _Messages = messages;

    /// <summary>Freezes the parts; called by the build.</summary>
    internal void Freeze() => _Frozen = true;

    /// <summary>The sink of watch errors.</summary>
    internal IMessageSink? Messages => _Messages;

    /// <summary>The clock; the builder sets it before the build (tests pass a manual clock).</summary>
    internal TimeProvider Time
    {
        get => Volatile.Read(ref _Time);
        set => Volatile.Write(ref _Time, value ?? throw new ArgumentNullException(nameof(value)));
    }

    #endregion

    #region Parts

    /// <summary>Adds an application part before the build.</summary>
    /// <typeparam name="T">The value type (a record that serializes with <see cref="BaseJson.Options"/>).</typeparam>
    /// <param name="name">Dot-separated camel-case words, at most 100 characters; the prefix <c>ui.</c> is the
    /// base's.</param>
    /// <param name="initial">The initial value.</param>
    /// <param name="owner">Who adds it.</param>
    /// <returns>The part.</returns>
    /// <exception cref="ArgumentException">The name breaks the rule, is reserved or taken, or the value does not
    /// serialize.</exception>
    /// <exception cref="InvalidOperationException">Called after the build.</exception>
    public UiStatePart<T> AddPart<T>(string name, T initial, string owner)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.StartsWith(BasePrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException(Invariant($"The part name prefix {BasePrefix} is reserved for the base."), nameof(name));
        }

        return _Add(name, initial, owner);
    }

    /// <summary>Adds a base part (<c>ui.page</c>, <c>ui.popups</c>, <c>ui.dashboard</c>).</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The name with the prefix <c>ui.</c>.</param>
    /// <param name="initial">The initial value.</param>
    /// <returns>The part.</returns>
    internal UiStatePart<T> AddBasePart<T>(string name, T initial)
        where T : class => _Add(name, initial, BaseCommandSet.Owner);

    /// <summary>Checks and adds a part.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The name.</param>
    /// <param name="initial">The initial value.</param>
    /// <param name="owner">The owner.</param>
    /// <returns>The part.</returns>
    private UiStatePart<T> _Add<T>(string name, T initial, string owner)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentException.ThrowIfNullOrWhiteSpace(owner);
        if (_Frozen)
        {
            throw new InvalidOperationException("UI state parts are added before BuildAsync.");
        }

        if (!IsValidName(name, _MaxNameLength))
        {
            throw new ArgumentException(Invariant($"The part name '{StrictParameters.Clip(name)}' is not dot-separated camel-case words of at most {_MaxNameLength} characters."),
                nameof(name));
        }

        if (_Parts.Exists(part => string.Equals(part.Name, name, StringComparison.Ordinal)))
        {
            throw new ArgumentException(Invariant($"The part {name} exists already."), nameof(name));
        }

        // Checked once: a value the JSON options cannot write would break ui.state and the state file later.
        try
        {
            _ = JsonSerializer.SerializeToUtf8Bytes(initial, BaseJson.Options.GetTypeInfo(typeof(T)));
        }
        catch (Exception exception) when (exception is NotSupportedException
            or InvalidOperationException
            or JsonException
            or ArgumentException)
        {
            throw new ArgumentException(Invariant($"The initial value of part {name} cannot be written as JSON: {exception.Message}"), nameof(initial),
                exception);
        }

        UiStatePart<T> part = new(this, name, initial, owner);
        _Parts.Add((name, () => part.Snapshot, typeof(T)));
        _Restorers[name] = value => part.Restore((T)value);
        return part;
    }

    /// <summary>Whether a name is dot-separated words that each start with a lower-case letter and hold letters and
    /// digits.</summary>
    /// <param name="name">The name.</param>
    /// <param name="maxLength">The longest name.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    internal static bool IsValidName(string? name, int maxLength)
    {
        if (string.IsNullOrEmpty(name) || name.Length > maxLength)
        {
            return false;
        }

        bool wordStart = true;
        foreach (char c in name)
        {
            if (wordStart)
            {
                if (!char.IsAsciiLetterLower(c))
                {
                    return false;
                }

                wordStart = false;
            }
            else if (c == '.')
            {
                wordStart = true;
            }
            else if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return !wordStart;
    }

    #endregion

    #region Change and watch

    /// <summary>Sets a part inside a changing command handler; an equal value changes nothing. Every watch hears of the
    /// change.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="part">A part of this store.</param>
    /// <param name="value">The new value.</param>
    /// <exception cref="ArgumentException">The part belongs to another store.</exception>
    /// <exception cref="InvalidOperationException">Called outside a <c>Change</c> or <c>Destructive</c> command
    /// handler.</exception>
    public void Set<T>(UiStatePart<T> part, T value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        _CheckChange(part);
        if (part.TrySwap(value))
        {
            part.Notify();
        }
    }

    /// <summary>Replaces a part's value only when it is still the one the caller read (compare-exchange on the
    /// reference), inside
    /// a changing command handler; a check-then-change (a count against a limit) stays correct under parallel
    /// calls.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="part">A part of this store.</param>
    /// <param name="expected">The value the caller read.</param>
    /// <param name="next">The new value.</param>
    /// <returns><see langword="false"/> when another change came first; the caller reads again.</returns>
    /// <exception cref="ArgumentException">The part belongs to another store.</exception>
    /// <exception cref="InvalidOperationException">Called outside a changing command handler.</exception>
    internal bool TryReplace<T>(UiStatePart<T> part, T expected, T next)
        where T : class
    {
        _CheckChange(part);
        if (!part.TryReplace(expected, next))
        {
            return false;
        }

        part.Notify();
        return true;
    }

    /// <summary>The checks of a change: own part, inside a changing handler.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="part">The part.</param>
    private void _CheckChange<T>(UiStatePart<T> part)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(part);
        if (!ReferenceEquals(part.Store, this))
        {
            throw new ArgumentException(Invariant($"The part {part.Name} belongs to another store."), nameof(part));
        }

        // Invariant: every change is a command, so every window and agent hears of it (the log, the journal, the
        // watches).
        if (CommandScope.Current.Value is not { Kind: CommandKind.Change or CommandKind.Destructive })
        {
            throw new InvalidOperationException("UI state changes only inside a command handler; submit a command instead.");
        }
    }

    /// <summary>Sets a part from the persistence path at build, before any window exists; not a command.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="part">The part.</param>
    /// <param name="value">The restored value.</param>
    internal static void Restore<T>(UiStatePart<T> part, T value)
        where T : class => part.Restore(value);

    /// <summary>Watches a part: <paramref name="onChange"/> gets the newest value at most
    /// <paramref name="maxPerSecond"/> times a
    /// second, and once more after the last change (trailing delivery). Dispose the watch when the view
    /// hides.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="part">A part of this store.</param>
    /// <param name="onChange">Receives the newest value on a timer thread; a throw gives one Error per watch.</param>
    /// <param name="maxPerSecond">1 to 100.</param>
    /// <returns>The watch; dispose it to stop.</returns>
    /// <exception cref="ArgumentException">The part belongs to another store.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPerSecond"/> is outside 1 to 100.</exception>
    /// <remarks>Perf: with no pending change no timer is armed, and a disposed watch costs nothing.</remarks>
    public IDisposable Watch<T>(UiStatePart<T> part, Action<T> onChange, int maxPerSecond = 10)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(onChange);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPerSecond, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxPerSecond, 100);
        if (!ReferenceEquals(part.Store, this))
        {
            throw new ArgumentException(Invariant($"The part {part.Name} belongs to another store."), nameof(part));
        }

        StateWatch<T> watch = new(part, onChange, TimeSpan.FromSeconds(1d / maxPerSecond), this);
        part.AddWatch(watch);
        return watch;
    }

    /// <summary>All parts as JSON: <c>{"parts":{"name":{"version":n,"value":…},…}}</c> in registration order.</summary>
    /// <returns>The JSON text.</returns>
    public string ReadJson()
    {
        using MemoryStream buffer = new();
        using (Utf8JsonWriter writer = new(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("parts");
            foreach ((string name, Func<(object Value, long Version)> read, Type type) in _Parts)
            {
                (object value, long version) = read();
                writer.WriteStartObject(name);
                writer.WriteNumber("version", version);
                writer.WritePropertyName("value");
                JsonSerializer.Serialize(writer, value, BaseJson.Options.GetTypeInfo(type));
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>Restores a part by name from the state file at build.</summary>
    /// <param name="name">The part name.</param>
    /// <param name="value">A value of the part's type.</param>
    /// <returns><see langword="false"/> when no part has the name or the value has another type.</returns>
    internal bool TryRestore(string name, object value)
    {
        if (!_Restorers.TryGetValue(name, out Action<object>? restore))
        {
            return false;
        }

        try
        {
            restore(value);
            return true;
        }
        catch (InvalidCastException)
        {
            return false;
        }
    }

    /// <summary>The parts' names, readers of value and version, and types in registration order (for the state
    /// file).</summary>
    internal IReadOnlyList<(string Name, Func<(object Value, long Version)> Read, Type Type)> Parts => _Parts;

    #endregion
}

/// <summary>
/// One coalescing watch of a part. Phase word: Idle → Scheduled (a change arms the timer one period ahead) → Delivering
/// (the
/// timer delivers the newest value) → Idle, or ChangedWhileDelivering → re-armed; Disposed ends it.
/// </summary>
/// <typeparam name="T">The value type.</typeparam>
/// <remarks>Thread safety: the phase changes only by compare-exchange; the timer is created once, disabled.</remarks>
internal sealed class StateWatch<T> : IDisposable
    where T : class
{
    #region State

    /// <summary>Nothing pending, no timer armed.</summary>
    private const int _Idle = 0;

    /// <summary>A change is pending; the timer is armed.</summary>
    private const int _Scheduled = 1;

    /// <summary>The timer is delivering.</summary>
    private const int _Delivering = 2;

    /// <summary>A change came while delivering; deliver once more.</summary>
    private const int _ChangedWhileDelivering = 3;

    /// <summary>Disposed.</summary>
    private const int _Disposed = 4;

    /// <summary>The part.</summary>
    private readonly UiStatePart<T> _Part;

    /// <summary>The receiver.</summary>
    private readonly Action<T> _OnChange;

    /// <summary>The shortest time between deliveries.</summary>
    private readonly TimeSpan _Period;

    /// <summary>The store (its message sink).</summary>
    private readonly UiStateStore _Store;

    /// <summary>The timer, created disabled.</summary>
    private readonly ITimer _Timer;

    /// <summary>The phase word.</summary>
    private int _Phase;

    /// <summary>1 after the first throw was reported.</summary>
    private int _Reported;

    /// <summary>Creates the watch with a disabled timer.</summary>
    /// <param name="part">The part.</param>
    /// <param name="onChange">The receiver.</param>
    /// <param name="period">The shortest time between deliveries.</param>
    /// <param name="store">The store.</param>
    internal StateWatch(UiStatePart<T> part, Action<T> onChange, TimeSpan period, UiStateStore store)
    {
        _Part = part;
        _OnChange = onChange;
        _Period = period;
        _Store = store;
        _Timer = store.Time.CreateTimer(static state => ((StateWatch<T>)state!)._Deliver(), this, Timeout
            .InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    #endregion

    #region Phases

    /// <summary>A change: arm the timer when idle, note it while delivering.</summary>
    internal void OnChanged()
    {
        if (Interlocked.CompareExchange(ref _Phase, _Scheduled, _Idle) == _Idle)
        {
            _ = _Timer.Change(_Period, Timeout.InfiniteTimeSpan);
            return;
        }

        _ = Interlocked.CompareExchange(ref _Phase, _ChangedWhileDelivering, _Delivering);
    }

    /// <summary>The timer: deliver the newest value, then go idle or re-arm.</summary>
    private void _Deliver()
    {
        if (Interlocked.CompareExchange(ref _Phase, _Delivering, _Scheduled) != _Scheduled)
        {
            return;
        }

        try
        {
            _OnChange(_Part.Value);
        }
        catch (Exception exception)
        {
            // Catch everything: a watcher is a view's code; one Error per watch, then the watch goes on.
            if (Interlocked.Exchange(ref _Reported, 1) == 0)
            {
                _Store.Messages?.Emit(MessageType.Error, "ui", Invariant(
                    $"A watch of {_Part.Name} failed: {SafeExceptionText.Message(exception)}"), exception);
            }
        }

        if (Interlocked.CompareExchange(ref _Phase, _Idle, _Delivering) == _Delivering)
        {
            return;
        }

        // A change came while delivering: deliver once more after one period.
        if (Interlocked.CompareExchange(ref _Phase, _Scheduled, _ChangedWhileDelivering) == _ChangedWhileDelivering)
        {
            _ = _Timer.Change(_Period, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Stops the watch: no further delivery, the timer is released.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _Phase, _Disposed) == _Disposed)
        {
            return;
        }

        _Part.RemoveWatch(this);
        _Timer.Dispose();
    }

    #endregion
}
