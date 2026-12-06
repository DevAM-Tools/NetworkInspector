// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Status;

/// <summary>One field of <c>app.status</c> as read at one moment.</summary>
/// <param name="Name">The field name, dot-separated camel case (<c>licenses.state</c>).</param>
/// <param name="Owner">Who added the field (display text).</param>
/// <param name="Value">The value as JSON, or <see langword="null"/> when it could not be read.</param>
/// <param name="Problem">Why there is no value (English, a bare fact), or <see langword="null"/>.</param>
public sealed record StatusField(string Name, string Owner, JsonElement? Value, string? Problem);

/// <summary>
/// The fields of <c>app.status</c>: the base, the application, and plugins each add named values that the status bar
/// and agents
/// read. Thread-safe: add publishes a new array by compare-exchange (no lock); a read works on the array it saw.
/// </summary>
/// <remarks>
/// A field's value is serialized by the core with <see cref="BaseJson.Options"/> on the reading thread. Readers of the
/// base and the
/// application run inline, each in its own <c>try</c>; readers of a plugin run through <see cref="PluginContainment"/>,
/// all started
/// together, so a read waits at most one <c>plugins.callTimeout</c> in total.
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para>
/// </remarks>
/// <seealso cref="StatusField"/>
public sealed class StatusRegistry
{
    #region State

    /// <summary>Longest field name.</summary>
    private const int _MaxNameLength = 100;

    /// <summary>The fields in registration order; replaced as a whole on add.</summary>
    private FieldEntry[] _Fields = [];

    /// <summary>Where the first problem of a field is reported; attached when the hub exists (fields are read only
    /// after that).</summary>
    private IMessageSink? _Messages;

    /// <summary>Creates an empty registry; <see cref="CoreBuilder.Status"/> holds the one of an application, which adds
    /// its fields
    /// before the build.</summary>
    internal StatusRegistry()
    {
    }

    /// <summary>Attaches the hub that receives the first problem of each field; called once by the build.</summary>
    /// <param name="messages">The hub.</param>
    internal void AttachMessages(IMessageSink messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        Volatile.Write(ref _Messages, messages);
    }

    /// <summary>Reports the first problem of a field once.</summary>
    /// <param name="field">The field.</param>
    /// <param name="problem">The problem text.</param>
    /// <param name="exception">The exception.</param>
    private void _ReportOnce(FieldEntry field, string problem, Exception exception)
    {
        if (Interlocked.Exchange(ref field.Reported, 1) == 0)
        {
            Volatile.Read(ref _Messages)?.Emit(MessageType.Error, field.Owner, Invariant(
                $"{problem} {SafeExceptionText.Message(exception)}"), exception);
        }
    }

    #endregion

    #region Add

    /// <summary>Adds a field of the base or the application.</summary>
    /// <typeparam name="T">The value type; serialized with <see cref="BaseJson.Options"/>.</typeparam>
    /// <param name="name">The field name: <c>[a-z][a-zA-Z0-9]*</c> segments joined by dots, at most 100
    /// characters.</param>
    /// <param name="read">Reads the value; called on every status read, so it must be cheap and must not block.</param>
    /// <param name="owner">Who adds it (display text).</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The name breaks the rule or exists already.</exception>
    public void AddField<T>(string name, Func<T> read, string owner)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(read);
        _Add(name, owner, null, () => read(), typeof(T));
    }

    /// <summary>Adds the field of a plugin (called when the plugin commits).</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The field name, as in <see cref="AddField{T}"/>.</param>
    /// <param name="read">The plugin's reader; runs bounded on a pool thread.</param>
    /// <param name="owner">The display text of the plugin.</param>
    /// <param name="pluginName">The plugin's unique name; disabled plugins' fields are left out.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The name breaks the rule or exists already.</exception>
    internal void AddPluginField<T>(string name, Func<T> read, string owner, string pluginName)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(pluginName);
        _Add(name, owner, pluginName, () => read(), typeof(T));
    }

    /// <summary>Checks and publishes one field.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="owner">The owner.</param>
    /// <param name="pluginName">The plugin, or null.</param>
    /// <param name="read">The boxed reader.</param>
    /// <param name="type">The declared value type.</param>
    private void _Add(string name, string owner, string? pluginName, Func<object> read, Type type)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(owner);
        if (!IsValidName(name))
        {
            throw new ArgumentException(Invariant($"The status field name '{StrictParameters.Clip(name)}' is not 1–100 characters of dot-separated camel-case words."), nameof(name));
        }

        FieldEntry entry = new(name, owner, pluginName, read, type);

        // Copy-on-write by compare-exchange: the new array is built outside any lock; a racing add retries with the
        // array it lost
        // to, so the duplicate check always sees every published field.
        while (true)
        {
            FieldEntry[] current = Volatile.Read(ref _Fields);
            foreach (FieldEntry existing in current)
            {
                if (string.Equals(existing.Name, name, StringComparison.Ordinal))
                {
                    throw new ArgumentException(Invariant($"The status field {name} of {owner} is added already by {existing.Owner}."), nameof(name));
                }
            }

            FieldEntry[] next = [.. current, entry];
            if (ReferenceEquals(Interlocked.CompareExchange(ref _Fields, next, current), current))
            {
                return;
            }
        }
    }

    /// <summary>Whether a field of this name exists.</summary>
    /// <param name="name">The field name.</param>
    /// <returns><see langword="true"/> when it exists.</returns>
    internal bool Contains(string name) => Array.Exists(Volatile.Read(ref _Fields), field => string.Equals(field.Name,
        name, StringComparison.Ordinal));

    /// <summary>Whether a field name follows <c>[a-z][a-zA-Z0-9]*(\.[a-z][a-zA-Z0-9]*)*</c> with at most 100
    /// characters.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when valid.</returns>
    internal static bool IsValidName(string name)
    {
        if (name.Length is 0 or > _MaxNameLength)
        {
            return false;
        }

        bool segmentStart = true;
        foreach (char c in name)
        {
            if (segmentStart)
            {
                if (c is < 'a' or > 'z')
                {
                    return false;
                }

                segmentStart = false;
            }
            else if (c == '.')
            {
                segmentStart = true;
            }
            else if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return !segmentStart;
    }

    #endregion

    #region Read

    /// <summary>Reads every field. Readers of the base and the application run inline, each in its own <c>try</c>.
    /// Readers that a
    /// plugin supplied run on pool threads through <see cref="PluginContainment.RunAsync{T}"/>, all started together,
    /// so the answer
    /// waits at most one <c>plugins.callTimeout</c> in total, not one per field.</summary>
    /// <param name="containment">The plugin seam of this run.</param>
    /// <returns>All fields in registration order; a field that threw, timed out, was refused, or is still busy has
    /// <c>Value == null</c> and a <c>Problem</c>; a field of a disabled plugin is left out.</returns>
    internal async ValueTask<IReadOnlyList<StatusField>> ReadAsync(PluginContainment containment)
    {
        ArgumentNullException.ThrowIfNull(containment);
        FieldEntry[] fields = Volatile.Read(ref _Fields);
        StatusField?[] read = new StatusField?[fields.Length];

        // Start every plugin reader first, so their waits overlap.
        Task<PluginCallResult<object>>?[] pending = new Task<PluginCallResult<object>>?[fields.Length];
        for (int index = 0; index < fields.Length; index++)
        {
            FieldEntry field = fields[index];
            if (field.PluginName is not { } plugin)
            {
                continue;
            }

            if (containment.IsDisabled(plugin, out _))
            {
                continue; // Left out: the disable reason is on the Plugins page.
            }

            // Perf/Security: a reader whose previous call has not ended is not started again. Threat: polling
            // app.status while a
            // field hangs would pile up one abandoned pool thread per poll; with the flag a hung reader holds one
            // thread at most.
            // Rejected: starting every time and relying on plugins.abandonedCalls, which would disable the plugin for a
            // slow field.
            if (Interlocked.CompareExchange(ref field.Busy, 1, 0) != 0)
            {
                read[index] = new StatusField(field.Name, field.Owner, null, Invariant($"The status field {field.Name} is still running its previous read."));
                continue;
            }

            pending[index] = containment.RunAsync(plugin, Invariant($"status field {field.Name}"), field.ReadAndRelease).AsTask();
        }

        // Base and application readers inline.
        for (int index = 0; index < fields.Length; index++)
        {
            FieldEntry field = fields[index];
            if (field.PluginName is null)
            {
                read[index] = _ReadInline(field);
            }
        }

        // Collect the plugin readers.
        for (int index = 0; index < fields.Length; index++)
        {
            if (pending[index] is not { } task)
            {
                continue;
            }

            FieldEntry field = fields[index];
            PluginCallResult<object> call = await task.ConfigureAwait(false);
            read[index] = _FromCall(field, call, containment);
        }

        List<StatusField> result = new(fields.Length);
        foreach (StatusField? field in read)
        {
            if (field is not null)
            {
                result.Add(field);
            }
        }

        return result;
    }

    /// <summary>Reads a field of the base or the application on the caller's thread.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The field with its value or its problem.</returns>
    private StatusField _ReadInline(FieldEntry field)
    {
        // Catch everything: a reader is foreign code of the application; one throwing field must not fail the whole
        // status.
        try
        {
            return new StatusField(field.Name, field.Owner, JsonSerializer.SerializeToElement(field.Read(), field.Type,
                BaseJson.Options), null);
        }
        catch (Exception exception)
        {
            string problem = _CouldNotRead(field);
            _ReportOnce(field, problem, exception);

            return new StatusField(field.Name, field.Owner, null, problem);
        }
    }

    /// <summary>Turns the outcome of a plugin reader into a field.</summary>
    /// <param name="field">The field.</param>
    /// <param name="call">The outcome.</param>
    /// <param name="containment">The seam (for the timeout and the report).</param>
    /// <returns>The field.</returns>
    private StatusField _FromCall(FieldEntry field, PluginCallResult<object> call, PluginContainment containment)
    {
        if (call.Refused)
        {
            // The reader never ran, so nothing holds the busy flag.
            Volatile.Write(ref field.Busy, 0);
            return new StatusField(field.Name, field.Owner, null, call.Reason ?? _CouldNotRead(field));
        }

        if (call.TimedOut)
        {
            return new StatusField(field.Name, field.Owner, null,
                Invariant($"The status field {field.Name} did not answer within {containment.TimeoutSeconds} s."));
        }

        if (!call.Succeeded || call.Value is null)
        {
            // The containment counted the fault and reported it once per contributor.
            return new StatusField(field.Name, field.Owner, null, _CouldNotRead(field));
        }

        // The plugin's value is serialized here, on the reading thread, by the core's options.
        try
        {
            return new StatusField(field.Name, field.Owner, JsonSerializer.SerializeToElement(call.Value, field.Type,
                BaseJson.Options), null);
        }
        catch (Exception exception) when (exception is JsonException
            or NotSupportedException
            or InvalidOperationException
            or ArgumentException)
        {
            string problem = _CouldNotRead(field);
            _ReportOnce(field, problem, exception);
            return new StatusField(field.Name, field.Owner, null, problem);
        }
    }

    /// <summary>The problem text of a field that threw or could not be serialized.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The text.</returns>
    private static string _CouldNotRead(FieldEntry field) => Invariant($"The status field {field.Name} could not be read.");

    #endregion

    #region Entry

    /// <summary>One registered field and its run state.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="owner">The owner text.</param>
    /// <param name="pluginName">The plugin, or null.</param>
    /// <param name="read">The boxed reader.</param>
    /// <param name="type">The declared value type.</param>
    private sealed class FieldEntry(string name, string owner, string? pluginName, Func<object> read, Type type)
    {
        /// <summary>1 while a plugin read of this field has not ended; Interlocked access.</summary>
        internal int Busy;

        /// <summary>1 after the first problem was reported; Interlocked access.</summary>
        internal int Reported;

        /// <summary>The field name.</summary>
        internal string Name { get; } = name;

        /// <summary>The owner text.</summary>
        internal string Owner { get; } = owner;

        /// <summary>The plugin, or null.</summary>
        internal string? PluginName { get; } = pluginName;

        /// <summary>The boxed reader.</summary>
        internal Func<object> Read { get; } = read;

        /// <summary>The declared value type.</summary>
        internal Type Type { get; } = type;

        /// <summary>Runs the reader and clears <see cref="Busy"/> when it ends, also when it ends long after its call
        /// was abandoned.</summary>
        /// <returns>The value.</returns>
        internal object ReadAndRelease()
        {
            try
            {
                return Read();
            }
            finally
            {
                Volatile.Write(ref Busy, 0);
            }
        }
    }

    #endregion
}
