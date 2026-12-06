// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Ui;

/// <summary>What the reader of a layout document checks a document against.</summary>
/// <param name="ApplicationName">The name of this application (<see cref="ApplicationIdentity.Name"/>); a document of
/// another
/// application is refused.</param>
/// <param name="SizeLimit">The live <c>ui.layoutImportSize</c>.</param>
/// <param name="WidgetLimit">The live <c>ui.widgets</c>.</param>
/// <param name="Registry">The widget types registered this run.</param>
/// <param name="CurrentCount">The widgets of the dashboard now (shown and kept for missing plugins); an import replaces
/// them all.</param>
internal sealed record LayoutReadContext(string ApplicationName, Limit SizeLimit, Limit WidgetLimit,
    WidgetRegistry Registry, int CurrentCount);

/// <summary>A checked layout document, ready to replace the dashboard.</summary>
/// <param name="Layout">The columns in document order, every one docked; the ids are 0 until
/// <c>DashboardState.TryImport</c> gives each
/// column a new id. A column of a type no one registered this run keeps its stored state and version for its
/// plugin.</param>
/// <param name="Goes">The widgets of the dashboard the import replaces.</param>
/// <param name="Comes">The widgets of the document that show (their type is registered).</param>
/// <param name="Hidden">The widgets of the document whose type is not registered: kept in the layout, not
/// shown.</param>
/// <param name="Warnings">One sentence per part the reader left out or defaulted, in document order.</param>
internal sealed record ImportPlan(DashboardLayout Layout, int Goes, int Comes, int Hidden,
    IReadOnlyList<string> Warnings);

/// <summary>
/// The layout document: the dashboard as one JSON document that leaves the application by file, clipboard, or command
/// and comes
/// back checked. Stateless; thread-safe.
/// </summary>
/// <remarks>
/// Format (members in this order, indented):
/// <c>{"format":"base-app.layout","formatVersion":1,"application":{"name":…,"version":…},
/// "widgets":[{"type":…,"plugin":…|null,"share":…,"color":…,"stateVersion":…,"state":{…}}]}</c>. <c>color</c> is
/// written only when
/// set; <c>stateVersion</c> and <c>state</c> only for a persistent type (<see cref="PersistentWidgetType{TState}"/>),
/// after its
/// <see cref="PersistentWidgetType{TState}.Export"/> step. No widget id, placement, path, user, machine, or token: a
/// detached widget
/// is exported like a docked one, and an import docks every widget with a new id.
/// <para>
/// Domain: docs/domain/ui-terms.md § Layout document. Sync: NetworkInspector.BaseApp.Core/README.md § Layout document
/// (the
/// members and rules), and the warnings of <see cref="UiStateFile"/>'s dashboard restore (the same tolerant rules per
/// entry).</para>
/// </remarks>
/// <seealso cref="ImportPlan"/>
/// <seealso cref="WidgetType.RestoreStored"/>
internal static class LayoutDocument
{
    #region Format

    /// <summary>The value of <c>format</c>.</summary>
    internal const string FormatName = "base-app.layout";

    /// <summary>The format version this application writes and reads.</summary>
    internal const int FormatVersion = 1;

    /// <summary>The deepest nesting read: a format fact of the document (widget states nest a few levels), the same as
    /// the UI state
    /// file.</summary>
    private const int _MaxDepth = 64;

    /// <summary>The longest plugin name: the length of a plugin's unique name (a format fact of the plugin
    /// identity).</summary>
    private const int _MaxPluginLength = 256;

    /// <summary>The UTF-8 byte order mark a text editor may put before the document.</summary>
    private static ReadOnlySpan<byte> _ByteOrderMark => [0xEF, 0xBB, 0xBF];

    /// <summary>The writer options: indented, and only the characters that HTML or JSON need are escaped.</summary>
    private static readonly JsonWriterOptions _Writer = new() { Indented = true };

    /// <summary>The bit of each member of the document object, for the closed-set and duplicate checks.</summary>
    [Flags]
    private enum DocumentMember
    {
        /// <summary>None seen.</summary>
        None = 0,

        /// <summary><c>format</c>.</summary>
        Format = 1,

        /// <summary><c>formatVersion</c>.</summary>
        FormatVersion = 2,

        /// <summary><c>application</c>.</summary>
        Application = 4,

        /// <summary><c>widgets</c>.</summary>
        Widgets = 8,
    }

    #endregion

    #region Writing

    /// <summary>Writes a layout as a document: its columns in order, each with its type, the plugin that published the
    /// type, share,
    /// colour, and, for a persistent type, its exported state and state version.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="registry">The widget types and their plugins.</param>
    /// <param name="identity">The application, named in the document.</param>
    /// <param name="utf8">The document as UTF-8 when the method returns <see langword="true"/>.</param>
    /// <param name="error"><c>Failed</c> when the export step of a persistent type fails.</param>
    /// <returns><see langword="true"/> when written.</returns>
    /// <remarks>A column whose state is not the current version of a registered type (a type no one registered this
    /// run, or one that
    /// registered and still waits for <c>dashboard.restoreKept</c>) is written without a state: its type's export step
    /// cannot run
    /// on that text, and a state that skipped the step could carry what the type keeps private. Cost: one buffer of the
    /// document.</remarks>
    internal static bool TryWrite(DashboardLayout layout, WidgetRegistry registry, ApplicationIdentity identity,
        [NotNullWhen(true)] out byte[]? utf8,
        [NotNullWhen(false)] out CommandError? error)
    {
        ArrayBufferWriter<byte> buffer = new(4096);
        using (Utf8JsonWriter writer = new(buffer, _Writer))
        {
            writer.WriteStartObject();
            writer.WriteString("format", FormatName);
            writer.WriteNumber("formatVersion", FormatVersion);
            writer.WriteStartObject("application");
            writer.WriteString("name", identity.Name);
            writer.WriteString("version", identity.Version);
            writer.WriteEndObject();
            writer.WriteStartArray("widgets");
            foreach (DashboardColumn column in layout.Columns)
            {
                if (!_TryWriteColumn(writer, column, registry, out error))
                {
                    utf8 = null;
                    return false;
                }
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        utf8 = buffer.WrittenSpan.ToArray();
        error = null;
        return true;
    }

    /// <summary>Writes one column.</summary>
    /// <param name="writer">The writer, inside the widget array.</param>
    /// <param name="column">The column.</param>
    /// <param name="registry">The widget types and their plugins.</param>
    /// <param name="error">The failure of the type's export step.</param>
    /// <returns><see langword="true"/> when written.</returns>
    private static bool _TryWriteColumn(Utf8JsonWriter writer, DashboardColumn column, WidgetRegistry registry,
        [NotNullWhen(false)] out CommandError? error)
    {
        writer.WriteStartObject();
        writer.WriteString("type", column.TypeId);
        if (registry.PluginOf(column.TypeId) is { } plugin)
        {
            writer.WriteString("plugin", plugin);
        }
        else
        {
            writer.WriteNull("plugin");
        }

        writer.WriteNumber("share", column.WidthShare);
        if (column.Color is { } color)
        {
            writer.WriteNumber("color", color);
        }

        // A persistent type's state passes its export step; a plain type's state never leaves the running application.
        if (registry.TryGet(column.TypeId, out WidgetType? type) && type.IsPersistent && column
            .KeptStateVersion is null)
        {
            if (!type.TryExportState(column.StateJson, out string? exported, out string? problem))
            {
                error = new CommandError(CommandErrorCode.Failed, problem);
                return false;
            }

            if (exported is not null)
            {
                writer.WriteNumber("stateVersion", type.StoredStateVersion);
                writer.WritePropertyName("state");
                using JsonDocument state = JsonDocument.Parse(exported);
                state.RootElement.WriteTo(writer);
            }
        }

        writer.WriteEndObject();
        error = null;
        return true;
    }

    #endregion

    #region Reading

    /// <summary>The refusal of a document above <c>ui.layoutImportSize</c>: the hit sentence with the measured size,
    /// the limit, and
    /// its key.</summary>
    /// <param name="limit">The live <c>ui.layoutImportSize</c>.</param>
    /// <param name="bytes">The measured size of the document in bytes.</param>
    /// <returns>The refusal.</returns>
    internal static CommandError SizeRefusal(Limit limit, long bytes) => new(CommandErrorCode.LimitExceeded,
        BaseAppLimits.HitMessage(limit, Invariant($"The layout is {limit.Definition.Format(LimitValue.Of(bytes))}")));

    /// <summary>Reads a document as untrusted input and builds the import plan, in this order: size, UTF-8, JSON form
    /// and depth,
    /// format, format version, the closed member set, application, widget count, then each widget tolerantly.</summary>
    /// <param name="utf8">The document (from a file, the clipboard, or an agent).</param>
    /// <param name="context">What the document is checked against.</param>
    /// <param name="plan">The plan when the method returns <see langword="true"/>.</param>
    /// <param name="error">One sentence naming why the document is refused: <c>LimitExceeded</c> for the size and the
    /// widget count,
    /// <c>InvalidParameters</c> for everything else.</param>
    /// <returns><see langword="true"/> when the document is a layout of this application.</returns>
    /// <remarks>Security: threat — a hostile or broken document (a file a colleague sent, a clipboard text, an agent's
    /// parameter)
    /// exhausts memory or the stack, smuggles values past a widget type, mixes into the dashboard half-applied, or
    /// claims to be a
    /// layout of this application. Mitigation — the size is checked before any byte is parsed; the parser stops at
    /// depth 64; the
    /// document and each widget are a closed member set (an unknown or repeated member refuses the document); the
    /// widget count is
    /// checked against <c>ui.widgets</c> before any column is built; every value is checked per member (type id
    /// grammar, plugin
    /// name grammar, finite positive share, palette colour, whole state version), and a persistent state reaches only
    /// its type's
    /// restore step (<see cref="WidgetType.RestoreStored"/>), the same path as the stored layout; markup in a state is
    /// data the
    /// type checks, never interpreted here. Sentences echo parsed numbers and checked names, and other document text
    /// only clipped to
    /// 64 characters. Rejected — trusting the application name (it is checked, but a document can claim any name; the
    /// checks above
    /// hold for every document, whatever it claims), and dropping unknown members silently (a newer document would lose
    /// data
    /// without a word). Residual risk — a persistent type's restore step must check its state as untrusted input; a
    /// type that
    /// trusts it accepts what the document says.</remarks>
    internal static bool TryRead(ReadOnlySpan<byte> utf8, LayoutReadContext context, [NotNullWhen(
        true)] out ImportPlan? plan,
        [NotNullWhen(false)] out CommandError? error)
    {
        plan = null;

        // Size first: a document above the limit is never parsed.
        if (utf8.Length > context.SizeLimit.Ceiling)
        {
            error = SizeRefusal(context.SizeLimit, utf8.Length);
            return false;
        }

        // A text editor's byte order mark is no part of the document; text that is no UTF-8 is refused before the
        // parser sees it, so
        // no later read of a string can fail on its encoding.
        if (utf8.StartsWith(_ByteOrderMark))
        {
            utf8 = utf8[_ByteOrderMark.Length..];
        }

        if (!System.Text.Unicode.Utf8.IsValid(utf8))
        {
            error = _Refused("The layout is not UTF-8 text.");
            return false;
        }

        JsonDocument document;
        try
        {
            Utf8JsonReader reader = new(utf8, new JsonReaderOptions { MaxDepth = _MaxDepth });
            document = JsonDocument.ParseValue(ref reader);

            // One value only: text after the document makes the reader throw.
            _ = reader.Read();
        }
        catch (JsonException exception)
        {
            error = _Refused(Invariant($"The layout is not valid JSON: {exception.Message}"));
            return false;
        }

        using (document)
        {
            return _TryReadDocument(document.RootElement, context, out plan, out error);
        }
    }

    /// <summary>The document object: format, version, members, application, widget count, then the widgets.</summary>
    /// <param name="root">The parsed document.</param>
    /// <param name="context">What it is checked against.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when read.</returns>
    private static bool _TryReadDocument(JsonElement root, LayoutReadContext context, [NotNullWhen(
        true)] out ImportPlan? plan,
        [NotNullWhen(false)] out CommandError? error)
    {
        plan = null;
        if (root.ValueKind != JsonValueKind.Object)
        {
            error = _Refused("The layout is not a JSON object.");
            return false;
        }

        // The members once: a repeated or unknown member is held back until the format and its version are known, so a
        // document of
        // a newer format is named as such instead of by the member it added.
        DocumentMember seen = DocumentMember.None;
        string? unknown = null;
        string? repeated = null;
        JsonElement format = default;
        JsonElement version = default;
        JsonElement application = default;
        JsonElement widgets = default;
        foreach (JsonProperty member in root.EnumerateObject())
        {
            DocumentMember bit = _Bit(member);
            if (bit == DocumentMember.None)
            {
                unknown ??= member.Name;
                continue;
            }

            if ((seen & bit) != 0)
            {
                repeated ??= member.Name;
                continue;
            }

            seen |= bit;
            switch (bit)
            {
                case DocumentMember.Format:
                    format = member.Value;
                    break;
                case DocumentMember.FormatVersion:
                    version = member.Value;
                    break;
                case DocumentMember.Application:
                    application = member.Value;
                    break;
                default:
                    widgets = member.Value;
                    break;
            }
        }

        if (!_TryCheckFormat(seen, format, version, out error))
        {
            return false;
        }

        if (repeated is not null)
        {
            error = _Refused(Invariant($"The layout has the member {StrictParameters.Clip(repeated)} twice."));
            return false;
        }

        if (unknown is not null)
        {
            error = _Refused(Invariant($"The layout has the unknown member {StrictParameters.Clip(unknown)}."));
            return false;
        }

        if (!_TryCheckApplication(application, context.ApplicationName, out error))
        {
            return false;
        }

        if (widgets.ValueKind != JsonValueKind.Array)
        {
            error = _Refused("The layout has no widget list.");
            return false;
        }

        // The count before any column is built: a document of a million entries allocates nothing for them.
        int count = widgets.GetArrayLength();
        if (count > context.WidgetLimit.Ceiling)
        {
            error = new CommandError(CommandErrorCode.LimitExceeded,
                BaseAppLimits.HitMessage(context.WidgetLimit, Invariant($"The layout holds {count} widgets")));
            return false;
        }

        return _TryReadWidgets(widgets, count, context, out plan, out error);
    }

    /// <summary>The bit of a document member by its name.</summary>
    /// <param name="member">The member.</param>
    /// <returns>Its bit, or <see cref="DocumentMember.None"/> for a name the format does not know.</returns>
    private static DocumentMember _Bit(JsonProperty member)
    {
        if (member.NameEquals("format"))
        {
            return DocumentMember.Format;
        }

        if (member.NameEquals("formatVersion"))
        {
            return DocumentMember.FormatVersion;
        }

        if (member.NameEquals("application"))
        {
            return DocumentMember.Application;
        }

        return member.NameEquals("widgets")
            ? DocumentMember.Widgets
            : DocumentMember.None;
    }

    /// <summary>The format and its version: the format must be <see cref="FormatName"/>; the version a whole number
    /// from 1 to
    /// <see cref="FormatVersion"/>.</summary>
    /// <param name="seen">The members present.</param>
    /// <param name="format">The value of <c>format</c>.</param>
    /// <param name="version">The value of <c>formatVersion</c>.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when both hold.</returns>
    private static bool _TryCheckFormat(DocumentMember seen, JsonElement format, JsonElement version, [NotNullWhen(
        false)] out CommandError? error)
    {
        if ((seen & DocumentMember.Format) == 0 || format.ValueKind != JsonValueKind.String || !format.ValueEquals(
            FormatName))
        {
            error = _Refused(Invariant($"The text is not a layout: its member format is not {FormatName}."));
            return false;
        }

        if ((seen & DocumentMember.FormatVersion) == 0)
        {
            error = _Refused("The layout has no format version.");
            return false;
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int number) || number < 1)
        {
            error = _Refused("The layout has no valid format version.");
            return false;
        }

        // Security: the sentence echoes the parsed number only.
        if (number > FormatVersion)
        {
            error = _Refused(Invariant($"This layout has format version {number}; this application reads version {FormatVersion}."));
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>The application: an object of exactly <c>name</c> and <c>version</c>, both text; the name must be this
    /// application's.</summary>
    /// <param name="application">The value of <c>application</c> (default when absent).</param>
    /// <param name="expected">This application's name.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when the document belongs to this application.</returns>
    private static bool _TryCheckApplication(JsonElement application, string expected, [NotNullWhen(
        false)] out CommandError? error)
    {
        if (application.ValueKind != JsonValueKind.Object)
        {
            error = _Refused("The layout names no application.");
            return false;
        }

        JsonElement name = default;
        bool hasVersion = false;
        foreach (JsonProperty member in application.EnumerateObject())
        {
            if (member.NameEquals("name") && name.ValueKind == JsonValueKind.Undefined)
            {
                name = member.Value;
            }
            else if (member.NameEquals("version") && !hasVersion && member.Value.ValueKind == JsonValueKind.String)
            {
                hasVersion = true;
            }
            else
            {
                error = _Refused(Invariant($"The application of the layout has the unknown, repeated, or invalid member {StrictParameters.Clip(member.Name)}."));
                return false;
            }
        }

        if (name.ValueKind != JsonValueKind.String || !hasVersion)
        {
            error = _Refused("The layout names no application.");
            return false;
        }

        if (!name.ValueEquals(expected))
        {
            error = _Refused(Invariant($"This layout belongs to {StrictParameters.Clip(_Text(name))}."));
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>The widgets, each tolerantly: a bad share or colour gets its default, a refused state its type's
    /// default, a type no
    /// one registered is kept for its plugin, and an entry without a valid type is left out; one Warning each. An entry
    /// that is no
    /// object, or that has an unknown or repeated member, refuses the document.</summary>
    /// <param name="widgets">The widget array.</param>
    /// <param name="count">Its length, at most the widget limit.</param>
    /// <param name="context">The types and the current dashboard.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when read.</returns>
    private static bool _TryReadWidgets(JsonElement widgets, int count, LayoutReadContext context, [NotNullWhen(
        true)] out ImportPlan? plan,
        [NotNullWhen(false)] out CommandError? error)
    {
        plan = null;
        List<DashboardColumn> columns = new(count);
        List<string> warnings = [];
        int comes = 0;
        int position = 0;
        foreach (JsonElement entry in widgets.EnumerateArray())
        {
            position++;
            if (!_TryReadWidget(entry, position, context.Registry, warnings, out DashboardColumn? column, out error))
            {
                return false;
            }

            if (column is null)
            {
                continue;
            }

            columns.Add(column);
            if (column.KeptStateVersion is null)
            {
                comes++;
            }
        }

        plan = new ImportPlan(new DashboardLayout(columns), context.CurrentCount, comes, columns.Count - comes,
            warnings);
        error = null;
        return true;
    }

    /// <summary>One widget entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="position">Its 1-based position in the document; the Warnings name the widget by it ("widget
    /// 3").</param>
    /// <param name="registry">The widget types.</param>
    /// <param name="warnings">Receives the Warnings.</param>
    /// <param name="column">The column, or null when the entry is left out.</param>
    /// <param name="error">The refusal of the whole document.</param>
    /// <returns><see langword="false"/> when the entry refuses the document.</returns>
    private static bool _TryReadWidget(JsonElement entry, int position, WidgetRegistry registry, List<string> warnings,
        out DashboardColumn? column,
        [NotNullWhen(false)] out CommandError? error)
    {
        column = null;
        if (!_TryMembers(entry, position, out WidgetMembers members, out error))
        {
            return false;
        }

        // The type: dot-separated camel-case words like every type id; anything else is left out, as in the stored
        // layout.
        string? typeId = members.Type.ValueKind == JsonValueKind.String
            ? _Text(members.Type)
            : null;
        if (typeId is null || !UiStateStore.IsValidName(typeId, PopupType.MaxIdLength))
        {
            warnings.Add(Invariant($"Widget {position} of the layout has no valid type; it is left out."));
            return true;
        }

        string? plugin = _Plugin(members.Plugin, position, warnings);
        double share = _Share(members, position, warnings);
        int? color = _Color(members.Color, position, warnings);
        string state = members.State.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            ? string.Empty
            : members.State.GetRawText();
        int version = _StateVersion(members.StateVersion);

        // A type no one registered keeps its text and version for its plugin, like a stored layout; the dashboard
        // restores it when the
        // plugin's type registers (DashboardState.RestoreKept), through the type's own restore step.
        if (!registry.TryGet(typeId, out WidgetType? type))
        {
            warnings.Add(plugin is null
                ? Invariant($"Widget type {typeId} is not loaded; it is kept and shows when its plugin is loaded.")
                : Invariant($"Widget type {typeId} of plugin {plugin} is not loaded; it is kept and shows when the plugin is loaded."));
            column = new DashboardColumn(default, typeId, share, WidgetPlacement.Docked, state,
                color) { KeptStateVersion = version };
            return true;
        }

        // The one restore path of the stored layout: the type checks, converts, or refuses the state.
        string restored = type.RestoreStored(position, version, state, warnings.Add);
        column = new DashboardColumn(default, typeId, share, WidgetPlacement.Docked, restored, color);
        return true;
    }

    /// <summary>The members of one widget entry.</summary>
    /// <param name="Type">The value of <c>type</c>, or default.</param>
    /// <param name="Plugin">The value of <c>plugin</c>, or default.</param>
    /// <param name="Share">The value of <c>share</c>, or default.</param>
    /// <param name="Color">The value of <c>color</c>, or default.</param>
    /// <param name="StateVersion">The value of <c>stateVersion</c>, or default.</param>
    /// <param name="State">The value of <c>state</c>, or default.</param>
    private readonly record struct WidgetMembers(JsonElement Type, JsonElement Plugin, JsonElement Share,
        JsonElement Color, JsonElement StateVersion,
        JsonElement State);

    /// <summary>The closed member set of a widget entry: an entry that is no object, or that has an unknown or repeated
    /// member,
    /// refuses the document.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="position">Its position.</param>
    /// <param name="members">The members.</param>
    /// <param name="error">The refusal.</param>
    /// <returns><see langword="true"/> when the entry is an object of known members.</returns>
    private static bool _TryMembers(JsonElement entry, int position, out WidgetMembers members, [NotNullWhen(
        false)] out CommandError? error)
    {
        members = default;
        if (entry.ValueKind != JsonValueKind.Object)
        {
            error = _Refused(Invariant($"Widget {position} of the layout is not a JSON object."));
            return false;
        }

        JsonElement type = default;
        JsonElement plugin = default;
        JsonElement share = default;
        JsonElement color = default;
        JsonElement stateVersion = default;
        JsonElement state = default;
        foreach (JsonProperty member in entry.EnumerateObject())
        {
            ref JsonElement slot = ref _Slot(member, ref type, ref plugin, ref share, ref color, ref stateVersion,
                ref state, out bool known);
            if (!known)
            {
                error = _Refused(Invariant($"Widget {position} of the layout has the unknown member {StrictParameters.Clip(member.Name)}."));
                return false;
            }

            if (slot.ValueKind != JsonValueKind.Undefined)
            {
                error = _Refused(Invariant($"Widget {position} of the layout has the member {member.Name} twice."));
                return false;
            }

            slot = member.Value;
        }

        members = new WidgetMembers(type, plugin, share, color, stateVersion, state);
        error = null;
        return true;
    }

    /// <summary>The slot of a widget member by its name.</summary>
    /// <param name="member">The member.</param>
    /// <param name="type">The slot of <c>type</c>.</param>
    /// <param name="plugin">The slot of <c>plugin</c>.</param>
    /// <param name="share">The slot of <c>share</c>.</param>
    /// <param name="color">The slot of <c>color</c>.</param>
    /// <param name="stateVersion">The slot of <c>stateVersion</c>.</param>
    /// <param name="state">The slot of <c>state</c>.</param>
    /// <param name="known">Whether the name is a member of the format.</param>
    /// <returns>The slot; <paramref name="state"/> for an unknown name (not written then).</returns>
    private static ref JsonElement _Slot(JsonProperty member, ref JsonElement type, ref JsonElement plugin,
        ref JsonElement share, ref JsonElement color,
        ref JsonElement stateVersion, ref JsonElement state, out bool known)
    {
        known = true;
        if (member.NameEquals("type"))
        {
            return ref type;
        }

        if (member.NameEquals("plugin"))
        {
            return ref plugin;
        }

        if (member.NameEquals("share"))
        {
            return ref share;
        }

        if (member.NameEquals("color"))
        {
            return ref color;
        }

        if (member.NameEquals("stateVersion"))
        {
            return ref stateVersion;
        }

        known = member.NameEquals("state");
        return ref state;
    }

    /// <summary>The plugin of an entry: absent or null is none; a plugin's unique name (dot-separated identifiers, at
    /// most 256
    /// characters) is that plugin; anything else is none with one Warning.</summary>
    /// <param name="plugin">The value of <c>plugin</c>.</param>
    /// <param name="position">The entry's position.</param>
    /// <param name="warnings">Receives the Warning.</param>
    /// <returns>The plugin name, or null.</returns>
    /// <remarks>Security: the name is echoed in a Warning only when it passes the identifier grammar, so no markup or
    /// control
    /// character of the document reaches a sentence.</remarks>
    private static string? _Plugin(JsonElement plugin, int position, List<string> warnings)
    {
        if (plugin.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        string? name = plugin.ValueKind == JsonValueKind.String
            ? _Text(plugin)
            : null;
        if (name is { Length: > 0 and <= _MaxPluginLength } && SettingNames.IsValidName(name))
        {
            return name;
        }

        warnings.Add(Invariant($"Widget {position} of the layout names no valid plugin; the plugin is not named."));
        return null;
    }

    /// <summary>The share of an entry: absent is the default; a finite positive number is that share; anything else is
    /// the default
    /// with one Warning (the rule of the stored layout).</summary>
    /// <param name="members">The entry's members.</param>
    /// <param name="position">The entry's position.</param>
    /// <param name="warnings">Receives the Warning.</param>
    /// <returns>The share.</returns>
    private static double _Share(WidgetMembers members, int position, List<string> warnings)
    {
        JsonElement share = members.Share;
        if (share.ValueKind == JsonValueKind.Undefined)
        {
            return DashboardState.DefaultShare;
        }

        if (share.ValueKind == JsonValueKind.Number && share.TryGetDouble(out double read) && double.IsFinite(read)
            && read > 0)
        {
            return read;
        }

        warnings.Add(Invariant($"Widget {position} of the layout has no valid width share; the default share is used."));
        return DashboardState.DefaultShare;
    }

    /// <summary>The colour of an entry: absent or null is none; a whole number in the palette is that colour; anything
    /// else is none
    /// with one Warning (the rule of the stored layout).</summary>
    /// <param name="color">The value of <c>color</c>.</param>
    /// <param name="position">The entry's position.</param>
    /// <param name="warnings">Receives the Warning.</param>
    /// <returns>The colour, or null.</returns>
    private static int? _Color(JsonElement color, int position, List<string> warnings)
    {
        if (color.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return null;
        }

        if (color.ValueKind == JsonValueKind.Number && color.TryGetInt32(out int read))
        {
            if (DataPalette.IsColor(read))
            {
                return read;
            }

            // Security: the value is a parsed integer, so the sentence echoes no text of the document.
            warnings.Add(Invariant($"Widget {position} of the layout has the color {read}, which is not in the palette; it shows without color."));
            return null;
        }

        warnings.Add(Invariant($"Widget {position} of the layout has no valid color; it shows without one."));
        return null;
    }

    /// <summary>The <c>stateVersion</c> of an entry: absent or null is 1; a value that is no whole number from 1 is 0,
    /// which
    /// <see cref="WidgetType.RestoreStored"/> reports as damage (the rule of the stored layout).</summary>
    /// <param name="version">The value.</param>
    /// <returns>The version, 1 or more, or 0.</returns>
    private static int _StateVersion(JsonElement version)
    {
        if (version.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return 1;
        }

        return version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int read) && read >= 1
            ? read
            : 0;
    }

    /// <summary>The text of a string element; a string whose escapes form no valid UTF-16 text (a lone surrogate) reads
    /// as the empty
    /// text, which no check accepts.</summary>
    /// <param name="element">A string element.</param>
    /// <returns>The text.</returns>
    private static string _Text(JsonElement element)
    {
        try
        {
            string? text = element.GetString();
            return text is null
                ? string.Empty
                : text;
        }
        catch (InvalidOperationException)
        {
            // An escape like \uD800 without its pair: the reader cannot form text; the empty text fails every check
            // that follows.
            return string.Empty;
        }
    }

    /// <summary>A refusal of the document with <c>InvalidParameters</c>.</summary>
    /// <param name="sentence">Why.</param>
    /// <returns>The refusal.</returns>
    private static CommandError _Refused(string sentence) => new(CommandErrorCode.InvalidParameters, sentence);

    #endregion
}
