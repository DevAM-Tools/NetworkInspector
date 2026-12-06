// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shared;

/// <summary>The bundled icon set: every icon of Lucide 1.73.0 (ISC) by its Lucide name (<c>plug</c>,
/// <c>flask-conical</c>), for the base,
/// applications, and plugins alike. The constants name the icons the base itself uses, one name per meaning. Pages,
/// menu entries, and
/// icon buttons name an icon of the set or an application icon (<see cref="ShellBuilder.AddIcon"/>); every icon place
/// draws through the
/// <see cref="IconCatalog"/> and shows the neutral <see cref="File"/> icon for an unknown name.</summary>
/// <remarks>Immutable; thread-safe. One meaning per icon in the base: a second meaning gets a second icon. The drawings
/// are the inner
/// elements of the vendored SVG files, verbatim, in one embedded JSON file
/// (<c>Components/Shared/Icons/lucide-1.73.0.json</c>) that is
/// read once per process at the first lookup. Cost: one frozen-dictionary lookup per drawing, no allocation after the
/// first read.
/// Sync: NetworkInspector.BaseApp/README.md § Style values (icon names),
/// docs/decisions/bundled-assets.md § Fonts and icons (count and
/// SHA-256 of the generated file, checked by the test class IconSetTests).</remarks>
/// <seealso cref="IconCatalog"/>
public static class Icons
{
    #region Names

    /// <summary>The icon <c>menu</c>.</summary>
    public const string Menu = "menu";

    /// <summary>The icon <c>x</c>.</summary>
    public const string Close = "x";

    /// <summary>The icon <c>house</c>.</summary>
    public const string Home = "house";

    /// <summary>The icon <c>info</c>.</summary>
    public const string About = "info";

    /// <summary>The icon <c>scroll-text</c>.</summary>
    public const string Licenses = "scroll-text";

    /// <summary>The icon <c>message-square</c>.</summary>
    public const string Messages = "message-square";

    /// <summary>The icon <c>list-checks</c>.</summary>
    public const string Jobs = "list-checks";

    /// <summary>The icon <c>terminal</c>.</summary>
    public const string Commands = "terminal";

    /// <summary>The icon <c>puzzle</c>.</summary>
    public const string Plugins = "puzzle";

    /// <summary>The icon <c>settings</c>.</summary>
    public const string Settings = "settings";

    /// <summary>The icon <c>sun</c>.</summary>
    public const string Light = "sun";

    /// <summary>The icon <c>moon</c>.</summary>
    public const string Dark = "moon";

    /// <summary>The icon <c>user</c>.</summary>
    public const string Profile = "user";

    /// <summary>The icon <c>chevron-right</c>.</summary>
    public const string Expand = "chevron-right";

    /// <summary>The icon <c>chevron-down</c>.</summary>
    public const string Collapse = "chevron-down";

    /// <summary>The icon <c>panel-left-close</c>.</summary>
    public const string PanelCollapse = "panel-left-close";

    /// <summary>The icon <c>panel-left-open</c>.</summary>
    public const string PanelExpand = "panel-left-open";

    /// <summary>The icon <c>check</c>.</summary>
    public const string Check = "check";

    /// <summary>The icon <c>copy</c>.</summary>
    public const string Copy = "copy";

    /// <summary>The icon <c>trash-2</c>.</summary>
    public const string Delete = "trash-2";

    /// <summary>The icon <c>square</c>: the classic stop sign of a player, for an action that stops running work (the
    /// Cancel of a
    /// job).</summary>
    public const string Stop = "square";

    /// <summary>The icon <c>rotate-ccw</c>.</summary>
    public const string Retry = "rotate-ccw";

    /// <summary>The icon <c>folder</c>.</summary>
    public const string Folder = "folder";

    /// <summary>The icon <c>folder-up</c>.</summary>
    public const string FolderUp = "folder-up";

    /// <summary>The icon <c>file</c>.</summary>
    public const string File = "file";

    /// <summary>The icon <c>search</c>.</summary>
    public const string Search = "search";

    /// <summary>The icon <c>plus</c>.</summary>
    public const string Add = "plus";

    /// <summary>The icon <c>minus</c>.</summary>
    public const string Remove = "minus";

    /// <summary>The icon <c>arrow-up</c>.</summary>
    public const string MoveUp = "arrow-up";

    /// <summary>The icon <c>arrow-down</c>.</summary>
    public const string MoveDown = "arrow-down";

    /// <summary>The icon <c>eye</c>.</summary>
    public const string Show = "eye";

    /// <summary>The icon <c>eye-off</c>.</summary>
    public const string Hide = "eye-off";

    /// <summary>The icon <c>refresh-cw</c>.</summary>
    public const string Rotate = "refresh-cw";

    /// <summary>The icon <c>triangle-alert</c>.</summary>
    public const string Warning = "triangle-alert";

    /// <summary>The icon <c>circle-x</c>.</summary>
    public const string Error = "circle-x";

    /// <summary>The icon <c>circle-alert</c>.</summary>
    public const string Info = "circle-alert";

    /// <summary>The icon <c>ellipsis-vertical</c>.</summary>
    public const string More = "ellipsis-vertical";

    /// <summary>The icon <c>hash</c>.</summary>
    public const string Hash = "hash";

    /// <summary>The icon <c>clipboard-paste</c>.</summary>
    public const string Paste = "clipboard-paste";

    /// <summary>The icon <c>list</c>.</summary>
    public const string List = "list";

    /// <summary>The icon <c>layout-dashboard</c>.</summary>
    public const string Dashboard = "layout-dashboard";

    /// <summary>The icon <c>grip-vertical</c>: the drag handle of a widget header.</summary>
    public const string Grip = "grip-vertical";

    /// <summary>The icon <c>chevron-left</c>: move a widget one column left.</summary>
    public const string MoveLeft = "chevron-left";

    /// <summary>The icon <c>chevron-right</c>: move a widget one column right; the drawing of <see cref="Expand"/>
    /// under a second
    /// meaning, so the name maps to the one drawing.</summary>
    public const string MoveRight = "chevron-right";

    /// <summary>The icon <c>external-link</c>: show a widget in a window of its own.</summary>
    public const string Detach = "external-link";

    /// <summary>The icon <c>columns-3</c>: the dashboard's widget chooser.</summary>
    public const string Columns = "columns-3";

    /// <summary>The icon <c>arrow-right-left</c>: switch to another one of a kind, such as another profile.</summary>
    public const string Switch = "arrow-right-left";

    /// <summary>The icon <c>pencil</c>: rename.</summary>
    public const string Rename = "pencil";

    /// <summary>The icon <c>power</c>: end the application (the Exit control at the foot of the page rail and the
    /// drawer).</summary>
    public const string Exit = "power";

    /// <summary>The icon <c>text-search</c>: how a filter text matches (the mode button of the filter field).</summary>
    public const string TextSearch = "text-search";

    #endregion

    #region Bundled set

    /// <summary>The logical name of the embedded drawings file.</summary>
    /// <remarks>
    /// Sync: the <c>EmbeddedResource</c> item of NetworkInspector.BaseApp.csproj (its <c>LogicalName</c>).
    /// </remarks>
    private const string _ResourceName = "NetworkInspector.BaseApp.Icons.lucide-1.73.0.json";

    /// <summary>The set, read from the embedded file at the first lookup.</summary>
    /// <remarks>Perf: about 2,400 drawings are parsed once per process and only when an icon is first drawn or named; a
    /// class of
    /// compile-time constants would put every drawing into the assembly's metadata. Thread safety:
    /// <see cref="Lazy{T}"/> in
    /// <see cref="LazyThreadSafetyMode.ExecutionAndPublication"/> runs the read once, also when several circuits draw
    /// at once.</remarks>
    private static readonly Lazy<IconSet> _Set = new(_Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The names of the bundled set, each once, in ordinal order (<see cref="MoveRight"/> and
    /// <see cref="Expand"/> are the
    /// one name <c>chevron-right</c>).</summary>
    /// <remarks>Any of these names is a valid icon for a page, an app-menu entry, a tool, or a status item of the
    /// application or a
    /// plugin; <see cref="IconCatalog"/> builds its bundled drawings from it once, and the sample's Gallery lists and
    /// searches it. Cost:
    /// the first call reads the set; later calls copy one reference.</remarks>
    /// <exception cref="InvalidOperationException">The embedded file is missing or malformed: a build defect, never
    /// user input.</exception>
    /// <example>
    /// <code>
    /// bool known = Icons.Names.Contains("plug");
    /// builder.Pages.Add&lt;PluginPage&gt;(new PageDeclaration("my-page", title, "plug", MenuPlace.Application, 300,
    /// …));
    /// </code>
    /// </example>
    public static ImmutableArray<string> Names => _Set.Value.Names;

    /// <summary>Finds the drawing of an icon of the set.</summary>
    /// <param name="name">Any name of the set (<see cref="Names"/>), such as a constant of this class.</param>
    /// <param name="svgInner">The inner SVG elements of the vendored file when found.</param>
    /// <returns><see langword="true"/> when the name is in the set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The embedded file is missing or malformed: a build defect, never
    /// user input.</exception>
    /// <remarks>Cost: one frozen-dictionary lookup, no allocation (the rail draws through it on every
    /// render).</remarks>
    internal static bool TryGetDrawing(string name, [NotNullWhen(true)] out string? svgInner)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _Set.Value.Drawings.TryGetValue(name, out svgInner);
    }

    /// <summary>The bundled set: the sorted names and the drawing of each name.</summary>
    /// <param name="Names">Every name once, in ordinal order.</param>
    /// <param name="Drawings">Name → inner SVG elements.</param>
    private sealed record IconSet(ImmutableArray<string> Names, FrozenDictionary<string, string> Drawings);

    /// <summary>Reads the embedded drawings file.</summary>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidOperationException">The file is missing or malformed: a build defect, never user
    /// input.</exception>
    /// <remarks>Security: the file is a build asset of this assembly, vendored from one recorded archive; the test
    /// class IconSetTests runs
    /// every drawing through <see cref="ApplicationIconCheck"/>, so a drawing with active content fails the build's
    /// tests before it
    /// ships. Rejected: checking every drawing at run time (the same result on every start, for about 2,400 parses).
    /// Perf: the file has
    /// a fixed size known at build (about 0.5 MB), read into one pooled buffer and parsed without a copy.</remarks>
    private static IconSet _Load()
    {
        using Stream stream = typeof(Icons).Assembly.GetManifestResourceStream(_ResourceName)
            ?? throw new InvalidOperationException(Invariant($"The icon set {_ResourceName} is not embedded."));
        int length = checked((int)stream.Length);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            stream.ReadExactly(buffer, 0, length);
            return _Parse(buffer.AsSpan(0, length));
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(Invariant($"The icon set {_ResourceName} is not valid JSON."), exception);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Parses the drawings file: one JSON object of name → inner SVG elements.</summary>
    /// <param name="json">The UTF-8 file content.</param>
    /// <returns>The set with its names sorted.</returns>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    /// <exception cref="InvalidOperationException">The JSON is not one object of string values, or a name appears
    /// twice.</exception>
    private static IconSet _Parse(ReadOnlySpan<byte> json)
    {
        Utf8JsonReader reader = new(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new InvalidOperationException(Invariant($"The icon set {_ResourceName} is not one JSON object."));
        }

        // One property per icon: the name, then its drawing as a string. Invariant: a name appears once, so a lookup
        // has one answer.
        Dictionary<string, string> drawings = new(StringComparer.Ordinal);
        ImmutableArray<string>.Builder names = ImmutableArray.CreateBuilder<string>();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string name = reader.GetString()!; // Non-null: a property name is a string.
            if (!reader.Read() || reader.TokenType != JsonTokenType.String)
            {
                throw new InvalidOperationException(Invariant($"The icon {name} of {_ResourceName} has no drawing text."));
            }

            if (!drawings.TryAdd(name, reader.GetString()!)) // Non-null: the token is a string.
            {
                throw new InvalidOperationException(Invariant($"The icon {name} appears twice in {_ResourceName}."));
            }

            names.Add(name);
        }

        if (reader.TokenType != JsonTokenType.EndObject)
        {
            throw new InvalidOperationException(Invariant($"The icon set {_ResourceName} is not one JSON object."));
        }

        names.Sort(StringComparer.Ordinal);
        return new IconSet(names.ToImmutable(), drawings.ToFrozenDictionary(StringComparer.Ordinal));
    }

    #endregion
}
