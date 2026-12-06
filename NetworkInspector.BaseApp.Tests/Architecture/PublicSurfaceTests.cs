// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using XDocument = System.Xml.Linq.XDocument;
using XElement = System.Xml.Linq.XElement;

namespace NetworkInspector.BaseApp.Tests.Architecture;

/// <summary>The public and protected API of the three base packages holds no test aid and no demonstration: no member
/// whose name or
/// XML doc calls it a test seam, test hook, probe, or demo, no type named for a demonstration, and no reference to an
/// assembly of the
/// sample or of a test project.</summary>
/// <remarks>
/// <para>How: every documentation entry of the packages' XML doc files (copied next to the referenced assemblies in the
/// build output)
/// is matched against the words; each matching entry is resolved to its member by the documentation id, and a member
/// that other
/// assemblies can see fails the scan unless the allow list names it. An entry that resolves to no member fails too, so
/// a gap in the
/// id computation can never hide a match. Member names are matched without the spaces of the words
/// (<c>ForTests</c>).</para>
/// <para>Test aids stay internal, reached by the base's own test projects through <c>InternalsVisibleTo</c>; an
/// application author
/// sees only what an application uses.</para>
/// </remarks>
/// <seealso cref="TypedSeamsTests"/>
public sealed class PublicSurfaceTests
{
    #region Rule

    /// <summary>The three base packages.</summary>
    private static readonly Assembly[] _BasePackages =
    [
        typeof(CoreComposition).Assembly, typeof(BaseApplication).Assembly, typeof(DesktopExtensions).Assembly,
    ];

    /// <summary>The words that call a member a test aid or a demonstration, lowercase; matched as substrings of the
    /// normalized doc.</summary>
    private static readonly string[] _Words = ["test seam", "test hook", "tests only", "for tests", "probe", "demo"];

    /// <summary>Public members that match a word but are approved options of an application, by <c>Type.FullName</c> or
    /// <c>Type.FullName + "." + member</c>, each with its reason.</summary>
    private static readonly (string Member, string Reason)[] _AllowList =
    [
        ("NetworkInspector.BaseApp.Desktop.IExternalOpener",
            "An approved application option: it replaces the system handler of external links, which a test run uses too."),
    ];

    /// <summary>The binding of the scanned members: every visibility, static and instance, declared only.</summary>
    private const BindingFlags _Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
        | BindingFlags.Static
        | BindingFlags.DeclaredOnly;

    #endregion

    #region Scan

    /// <summary>Scans assemblies with their XML docs.</summary>
    /// <param name="assemblies">The assemblies.</param>
    /// <param name="docsOf">The documentation entries of an assembly by documentation id (empty when it has no doc
    /// file).</param>
    /// <returns>One line per finding: <c>{member}: {why} — {summary}</c>.</returns>
    internal static List<string> Scan(IEnumerable<Assembly> assemblies, Func<Assembly, IReadOnlyDictionary<string,
        XElement>> docsOf)
    {
        List<string> found = [];
        foreach (Assembly assembly in assemblies)
        {
            Type[] types = _TypesOf(assembly);
            Dictionary<string, MemberInfo> byId = _MembersById(types);

            // Docs: every entry that names a word resolves to a member; a visible one is a finding.
            foreach ((string id, XElement entry) in docsOf(assembly))
            {
                string text = _Normalize(entry.Value);
                if (_Word(text) is not { } word)
                {
                    continue;
                }

                if (!byId.TryGetValue(id, out MemberInfo? member))
                {
                    found.Add(Invariant($"{id}: documented as '{word}' but no member has this documentation id — {_Summary(entry)}"));
                }
                else if (_Visible(member))
                {
                    found.Add(Invariant($"{_Key(member)}: documented as '{word}' — {_Summary(entry)}"));
                }
            }

            // Names: a visible member named for a word, and a type of any visibility named for a demonstration.
            foreach (Type type in types)
            {
                if (type.Name.Contains("demo", StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(Invariant($"{_Key(type)}: a type named for a demonstration"));
                }

                foreach (MemberInfo member in type.GetMembers(_Declared).Prepend(type))
                {
                    if (_Visible(member) && _NameWord(member.Name) is { } word && !(member is Type && word == "demo"))
                    {
                        found.Add(Invariant($"{_Key(member)}: named '{word}'"));
                    }
                }
            }

            // References: a type of the sample or of a test project needs a reference to its assembly.
            foreach (AssemblyName reference in assembly.GetReferencedAssemblies())
            {
                string name = reference.Name ?? string.Empty;
                if (name.StartsWith("Sample", StringComparison.OrdinalIgnoreCase) || name.Contains("Test", StringComparison
                    .Ordinal))
                {
                    found.Add(Invariant($"{assembly.GetName().Name}: references {name}"));
                }
            }
        }

        return [.. found.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The documentation entries of an assembly from the XML doc file beside it.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The entries by documentation id; empty when the file is missing.</returns>
    internal static IReadOnlyDictionary<string, XElement> DocsBeside(Assembly assembly)
    {
        string path = Path.ChangeExtension(assembly.Location, ".xml");
        if (!File.Exists(path))
        {
            return new Dictionary<string, XElement>(StringComparer.Ordinal);
        }

        Dictionary<string, XElement> entries = new(StringComparer.Ordinal);
        foreach (XElement member in XDocument.Load(path).Descendants("member"))
        {
            if (member.Attribute("name")?.Value is { Length: > 0 } id)
            {
                entries[id] = member;
            }
        }

        return entries;
    }

    /// <summary>The types of an assembly, every visibility (the loadable ones when some cannot load).</summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The types.</returns>
    private static Type[] _TypesOf(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return [.. exception.Types.OfType<Type>()];
        }
    }

    /// <summary>Every type and declared member by documentation id.</summary>
    /// <param name="types">The types.</param>
    /// <returns>The map.</returns>
    private static Dictionary<string, MemberInfo> _MembersById(Type[] types)
    {
        Dictionary<string, MemberInfo> byId = new(StringComparer.Ordinal);
        foreach (Type type in types)
        {
            foreach (MemberInfo member in type.GetMembers(_Declared).Prepend(type))
            {
                if (DocId(member) is { } id)
                {
                    _ = byId.TryAdd(id, member);
                }
            }
        }

        return byId;
    }

    /// <summary>Whether other assemblies see a member: a public or protected member of a public or protected type
    /// chain.</summary>
    /// <param name="member">The member, or a type.</param>
    /// <returns><see langword="true"/> when it is part of the public surface.</returns>
    private static bool _Visible(MemberInfo member)
    {
        if (member is Type type)
        {
            return _TypeVisible(type);
        }

        if (member.DeclaringType is not { } declaring || !_TypeVisible(declaring) || member.IsDefined(
            typeof(CompilerGeneratedAttribute), false))
        {
            return false;
        }

        return member switch
        {
            MethodBase method => _Open(method),
            PropertyInfo property => property.GetAccessors(nonPublic: true).Any(_Open),
            FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
            EventInfo handler => handler.AddMethod is { } add && _Open(add),
            _ => false,
        };
    }

    /// <summary>Whether a type and every type around it are public or protected.</summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> when other assemblies see it.</returns>
    private static bool _TypeVisible(Type type) => type.IsNested
        ? (type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamORAssem) && _TypeVisible(type
            .DeclaringType!) // Nested: has one.
        : type.IsPublic;

    /// <summary>Public or protected (also protected internal).</summary>
    /// <param name="method">The method, accessor, or constructor.</param>
    /// <returns><see langword="true"/> when visible to other assemblies.</returns>
    private static bool _Open(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;

    /// <summary>The first word in a normalized doc text, or null.</summary>
    /// <param name="text">The text, lowercase with single spaces.</param>
    /// <returns>The word.</returns>
    private static string? _Word(string text) => _Words.FirstOrDefault(word => text.Contains(word, StringComparison
        .Ordinal));

    /// <summary>The first word in a member name (the words without spaces, ignoring case), or null.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The word.</returns>
    private static string? _NameWord(string name) =>
        _Words.FirstOrDefault(word => name.Contains(word.Replace(" ", string.Empty, StringComparison.Ordinal),
            StringComparison.OrdinalIgnoreCase));

    /// <summary>Lowercase text with every run of white space as one space.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalized text.</returns>
    private static string _Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>The summary of an entry, normalized white space, for the finding line.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The summary, or an empty text.</returns>
    private static string _Summary(XElement entry) =>
        string.Join(' ', (entry.Element("summary")?.Value ?? string.Empty).Split((char[]?)null, StringSplitOptions
            .RemoveEmptyEntries));

    /// <summary>The allow-list key of a member: <c>Type.FullName</c> for a type, else
    /// <c>Type.FullName + "." + name</c>.</summary>
    /// <param name="member">The member.</param>
    /// <returns>The key.</returns>
    private static string _Key(MemberInfo member)
    {
        if (member is Type type)
        {
            return type.FullName
                ?? type.Name;
        }

        return Invariant($"{member.DeclaringType?.FullName}.{member.Name}");
    }

    /// <summary>Whether a finding line is covered by the allow list.</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    private static bool _Allowed(string line)
    {
        string member = line[..line.IndexOf(':', StringComparison.Ordinal)];
        return _AllowList.Any(entry => member == entry.Member || member.StartsWith(entry.Member + ".", StringComparison
            .Ordinal));
    }

    /// <summary>Whether an allow-list entry still names a public type or a public member of one.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when it resolves.</returns>
    private static bool _Resolves(string entry)
    {
        Type[] types = [.. _BasePackages.SelectMany(static assembly => assembly.GetExportedTypes())];
        if (types.Any(type => type.FullName == entry))
        {
            return true;
        }

        int dot = entry.LastIndexOf('.');
        return dot > 0 && types.Any(type => type.FullName == entry[..dot] && type.GetMember(entry[(dot + 1)..],
            _Declared).Any(_Visible));
    }

    #endregion

    #region Documentation ids

    /// <summary>The documentation id the compiler writes for a member into the XML doc file (<c>T:</c>, <c>M:</c>,
    /// <c>P:</c>,
    /// <c>F:</c>, <c>E:</c>), or null for a member kind without one.</summary>
    /// <param name="member">The member or type.</param>
    /// <returns>The id.</returns>
    /// <remarks>The C# documentation id rules: nested types joined by <c>.</c>, generic arity as <c>`n</c> on a
    /// declaration,
    /// constructed parameter types as <c>{…}</c>, type parameters as <c>`n</c> (type) and <c>``n</c> (method), <c>@</c>
    /// for by-ref,
    /// <c>#ctor</c>, and <c>.</c> in an explicit implementation's name as <c>#</c>.</remarks>
    internal static string? DocId(MemberInfo member) => member switch
    {
        Type type => "T:" + _Declaration(type),
        ConstructorInfo constructor => Invariant(
            $"M:{_Declaration(constructor.DeclaringType!)}.{(constructor.IsStatic ? "#cctor" : "#ctor")}")
            + _Parameters(constructor.GetParameters()), // Declared members always have their type.
        MethodInfo method => Invariant($"M:{_Declaration(method.DeclaringType!)}.{_MemberName(method.Name)}") + _Arity(
            method)
            + _Parameters(method.GetParameters()) + _Conversion(method),
        PropertyInfo property => Invariant($"P:{_Declaration(property.DeclaringType!)}.{_MemberName(property.Name)}")
            + _Parameters(property.GetIndexParameters()),
        FieldInfo field => Invariant($"F:{_Declaration(field.DeclaringType!)}.{field.Name}"),
        EventInfo handler => Invariant($"E:{_Declaration(handler.DeclaringType!)}.{_MemberName(handler.Name)}"),
        _ => null,
    };

    /// <summary>A declared type's name: the full name of its definition with <c>.</c> between nesting levels.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    private static string _Declaration(Type type)
    {
        Type definition = type.IsGenericType
            ? type.GetGenericTypeDefinition()
            : type;
        return (definition.FullName ?? definition.Name).Replace('+', '.');
    }

    /// <summary>A member name in id form: an explicit implementation's dots and angle brackets become <c>#</c> and
    /// braces.</summary>
    /// <param name="name">The reflected name.</param>
    /// <returns>The id form.</returns>
    private static string _MemberName(string name) => name.Replace('.', '#').Replace('<', '{').Replace('>', '}');

    /// <summary>The <c>``n</c> suffix of a generic method.</summary>
    /// <param name="method">The method.</param>
    /// <returns>The suffix, or an empty text.</returns>
    private static string _Arity(MethodInfo method) => method.IsGenericMethodDefinition
        ? Invariant($"``{method.GetGenericArguments().Length}")
        : string.Empty;

    /// <summary>The <c>~Return</c> suffix of a conversion operator.</summary>
    /// <param name="method">The method.</param>
    /// <returns>The suffix, or an empty text.</returns>
    private static string _Conversion(MethodInfo method) => method.Name is "op_Implicit" or "op_Explicit"
        ? "~" + _ParameterType(method.ReturnType)
        : string.Empty;

    /// <summary>The parameter list in id form.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns><c>(A,B)</c>, or an empty text without parameters.</returns>
    private static string _Parameters(ParameterInfo[] parameters) => parameters.Length == 0
        ? string.Empty
        : "(" + string.Join(',', parameters.Select(static parameter => _ParameterType(parameter.ParameterType))) + ")";

    /// <summary>A parameter type in id form.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The id form.</returns>
    private static string _ParameterType(Type type)
    {
        if (type.IsByRef)
        {
            return _ParameterType(type.GetElementType()!) + "@"; // A by-ref type has an element type.
        }

        if (type.IsPointer)
        {
            return _ParameterType(type.GetElementType()!) + "*"; // A pointer type has an element type.
        }

        if (type.IsArray)
        {
            string element = _ParameterType(type.GetElementType()!); // An array type has an element type.
            return type.IsSZArray
                ? element + "[]"
                : element + "[" + string.Join(',', Enumerable.Repeat("0:", type.GetArrayRank())) + "]";
        }

        if (type.IsGenericParameter)
        {
            return type.DeclaringMethod is not null
                ? Invariant($"``{type.GenericParameterPosition}")
                : Invariant($"`{type.GenericParameterPosition}");
        }

        return type.IsGenericType
            ? _Constructed(type.GetGenericTypeDefinition(), type.GetGenericArguments())
            : (type.FullName ?? type.Name).Replace('+', '.');
    }

    /// <summary>A constructed generic type in id form; the arguments of an enclosing generic type go to that
    /// level.</summary>
    /// <param name="definition">The generic type definition.</param>
    /// <param name="arguments">Every type argument, outermost level first.</param>
    /// <returns>The id form, for example <c>System.Func{System.String,System.IO.Stream}</c>.</returns>
    private static string _Constructed(Type definition, Type[] arguments)
    {
        string prefix;
        int used = 0;
        if (definition.DeclaringType is { } outer)
        {
            used = outer.IsGenericTypeDefinition
                ? outer.GetGenericArguments().Length
                : 0;
            prefix = (used > 0
                ? _Constructed(outer, arguments[..used])
                : _Declaration(outer)) + ".";
        }
        else
        {
            prefix = definition.Namespace is { Length: > 0 } space
                ? space + "."
                : string.Empty;
        }

        int tick = definition.Name.IndexOf('`', StringComparison.Ordinal);
        return tick < 0
            ? prefix + definition.Name
            : prefix + definition.Name[..tick] + "{" + string.Join(',', arguments[used..].Select(_ParameterType)) + "}";
    }

    #endregion

    #region Tests

    [Test, Property("Card", "TEST-BASE-TEST-AIDS-INTERNAL")]
    public async Task NoTestOnlyMemberIsPublic()
    {
        List<string> found = Scan(_BasePackages, DocsBeside);
        string[] offenders = [.. found.Where(static line => !_Allowed(line))];

        // Every finding goes to the test output too: an assertion message shortens long texts.
        foreach (string line in offenders)
        {
            Console.WriteLine(line);
        }

        await Assert.That(string.Join(" | ", offenders)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AllowListEntriesNamePublicMembers()
    {
        string[] stale = [.. _AllowList.Where(static entry => !_Resolves(entry.Member)).Select(static entry => entry
            .Member)];

        await Assert.That(string.Join(" | ", stale)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task AllowListEntriesGiveAReason() =>
        await Assert.That(_AllowList.Where(static entry => string.IsNullOrWhiteSpace(entry.Reason))).IsEmpty();

    [Test]
    public async Task BaseDocFilesAreBesideTheAssemblies()
    {
        int[] counts = [.. _BasePackages.Select(static assembly => DocsBeside(assembly).Count)];

        await Assert.That(counts.All(static count => count > 0)).IsTrue();
    }

    [Test]
    [Arguments("M:NetworkInspector.BaseApp.Core.Messages.LogFile.TryOpen(System.String,System.String,NetworkInspector.Limits.Limit,"
        + "NetworkInspector.Limits.Limit,System.TimeProvider,System.Func{System.String,System.IO.Stream},System.Func{System.Int32,System.Boolean},"
        + "NetworkInspector.BaseApp.Core.Messages.LogFile@,System.String@)")]
    [Arguments("M:NetworkInspector.BaseApp.Hosting.HostSeams.#ctor(System.IO.TextWriter,System.IO.TextWriter,System.IO.TextReader,"
        + "NetworkInspector.BaseApp.Hosting.IBrowserLauncher,System.TimeProvider,System.Boolean,System.Nullable{System.Int32},System.Net.IPAddress,"
        + "System.Action{NetworkInspector.BaseApp.Hosting.RunningApp},System.IO.Stream,System.IO.Stream,System.String,System.String)")]
    [Arguments("P:NetworkInspector.BaseApp.Lists.VirtualList`1.Source")]
    [Arguments("T:NetworkInspector.BaseApp.Lists.VirtualList`1")]
    [Arguments("M:NetworkInspector.BaseApp.Core.Messages.MessageHub.Read")]
    public async Task DocIdsResolveAsTheCompilerWritesThem(string id)
    {
        bool documented = _BasePackages.Any(assembly => DocsBeside(assembly).ContainsKey(id));
        bool computed = _BasePackages.SelectMany(_TypesOf).SelectMany(static type => type.GetMembers(_Declared).Prepend(
            type))
            .Any(member => DocId(member) == id);

        await Assert.That(documented).IsTrue();
        await Assert.That(computed).IsTrue();
    }

    [Test]
    public async Task GenericMethodAndByRefIdsUseTheCompilerForm()
    {
        MethodInfo method = typeof(IdFixture).GetMethod(nameof(IdFixture.Map))!; // Declared below.

        await Assert.That(DocId(method)).IsEqualTo(
            "M:NetworkInspector.BaseApp.Tests.Architecture.PublicSurfaceTests.IdFixture.Map``1(``0[],System.Collections.Generic.List{``0}@,System.Int32[0:,0:])");
    }

    [Test]
    public async Task ScannerFindsADocumentedSeamAndNotItsHiddenOverload()
    {
        Dictionary<string, XElement> docs = new(StringComparer.Ordinal)
        {
            ["M:NetworkInspector.BaseApp.Tests.Architecture.PublicSurfaceTests.SeamFixture.Open(System.String)"] =
                new("member", new XElement("summary", "Opens the file.")),
            ["M:NetworkInspector.BaseApp.Tests.Architecture.PublicSurfaceTests.SeamFixture.Open(System.String,System.Int32)"] =
                new("member", new XElement("summary", "Test seam: opens with a size.")),
            ["P:NetworkInspector.BaseApp.Tests.Architecture.PublicSurfaceTests.SeamFixture.Count"] =
                new("member", new XElement("summary", "Waiting, for   Tests.")),
            ["M:NetworkInspector.BaseApp.Tests.Architecture.PublicSurfaceTests.SeamFixture.Reset"] =
                new("member", new XElement("summary", "Clears the state."), new XElement("remarks", "A Test Hook of the journeys.")),
        };

        List<string> found = Scan([typeof(SeamFixture).Assembly], _ => docs);
        string[] fixture = [.. found.Where(static line => line.Contains("documented", StringComparison.Ordinal))];

        await Assert.That(fixture).IsEquivalentTo(new[]
        {
            Invariant($"{typeof(SeamFixture).FullName}.Count: documented as 'for tests' — Waiting, for Tests."),
            Invariant($"{typeof(SeamFixture).FullName}.Reset: documented as 'test hook' — Clears the state."),
        });
    }

    [Test]
    public async Task ScannerFindsAnUnresolvedEntry()
    {
        Dictionary<string, XElement> docs = new(StringComparer.Ordinal)
        {
            ["M:Nowhere.Gone.Probe"] = new("member", new XElement("summary", "A probe.")),
        };

        List<string> found = Scan([typeof(SeamFixture).Assembly], _ => docs);

        await Assert.That(found).Contains("M:Nowhere.Gone.Probe: documented as 'probe' but no member has this documentation id — A probe.");
    }

    [Test]
    public async Task ScannerFindsAMemberNamedForAWord()
    {
        List<string> found = Scan([typeof(SeamFixture).Assembly], static _ => new Dictionary<string, XElement>(
            StringComparer.Ordinal));

        await Assert.That(found).Contains(Invariant($"{typeof(SeamFixture).FullName}.ListProbe: named 'probe'"));
        await Assert.That(found.Any(static line => line.Contains("HiddenProbe", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task ScannerFindsATypeNamedForADemonstration()
    {
        List<string> found = Scan([typeof(SeamFixture).Assembly], static _ => new Dictionary<string, XElement>(
            StringComparer.Ordinal));

        await Assert.That(found).Contains(Invariant($"{typeof(DemoFixture).FullName}: a type named for a demonstration"));
    }

    [Test]
    public async Task ScannerFindsAReferenceToATestOrSampleAssembly()
    {
        List<string> found = Scan([typeof(SeamFixture).Assembly], static _ => new Dictionary<string, XElement>(
            StringComparer.Ordinal));

        // The sample's assembly is named "sample" (its executable name).
        await Assert.That(found).Contains("NetworkInspector.BaseApp.Tests: references sample");
    }

    /// <summary>A fixture with a public overload and a hidden one, a counter, a reset, and a member named for a
    /// probe.</summary>
    public sealed class SeamFixture
    {
        /// <summary>Waits.</summary>
        public static int Count => 0;

        /// <summary>Clears nothing.</summary>
        public static void Reset()
        {
        }

        /// <summary>A public member named for a probe.</summary>
        public static bool ListProbe => false;

        /// <summary>A hidden member named for a probe.</summary>
        internal static bool HiddenProbe => false;

        /// <summary>Opens.</summary>
        /// <param name="path">The path.</param>
        /// <returns>The length.</returns>
        public static int Open(string path) => path.Length;

        /// <summary>Opens with a size.</summary>
        /// <param name="path">The path.</param>
        /// <param name="size">The size.</param>
        /// <returns>The sum.</returns>
        internal static int Open(string path, int size) => path.Length + size;
    }

    /// <summary>A fixture named for a demonstration.</summary>
    internal sealed class DemoFixture;

    /// <summary>A fixture with a generic method, a by-ref generic list, and a two-dimensional array.</summary>
    public static class IdFixture
    {
        /// <summary>Returns the first item.</summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="items">The items.</param>
        /// <param name="list">The list, replaced.</param>
        /// <param name="grid">A grid.</param>
        /// <returns>The first item.</returns>
        public static T Map<T>(T[] items, ref List<T> list, int[,] grid)
        {
            list = [.. items];
            return grid.Length > 0
                ? items[0]
                : items[^1];
        }
    }

    #endregion
}
