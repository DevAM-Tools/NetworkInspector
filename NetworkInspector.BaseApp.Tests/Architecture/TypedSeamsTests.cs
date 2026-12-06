// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Architecture;

/// <summary>The public surface of the base assemblies has no untyped seam: no <see cref="object"/>, no JSON value type,
/// no
/// string-keyed bag of strings or objects.</summary>
/// <remarks>Scope: every public or protected member declared by an exported type of the base assemblies (constructor
/// and method
/// parameters and returns, properties, fields, the type arguments of event handler types). Skipped: members whose base
/// definition is
/// declared by <see cref="object"/>, compiler-generated members, and members inherited from framework base types (only
/// members
/// declared by the type itself are read). Strings that hold JSON pass the rule; the allow list names the agent JSON
/// members and
/// fails when an entry no longer names a member.</remarks>
public sealed class TypedSeamsTests
{
    /// <summary>The agent JSON readers and writers that may carry JSON, by <c>Type.FullName + "." + member</c>; a type
    /// name alone
    /// allows all its members.</summary>
    private static readonly string[] _AllowList =
    [
        "NetworkInspector.BaseApp.Core.Ui.UiStateStore.ReadJson",
        "NetworkInspector.BaseApp.Core.Commands.CommandPipeline.RunJsonAsync",
        "NetworkInspector.BaseApp.Core.Commands.JsonCommandAnswer",
        "NetworkInspector.BaseApp.Core.Ui.OpenPopup.ParametersJson",
        "NetworkInspector.BaseApp.Core.Ui.DashboardColumn.StateJson",
        "NetworkInspector.BaseApp.Core.Ui.PageRef.ParametersJson",
        "NetworkInspector.BaseApp.AppMenuEntry.ParametersJson",

        // Agent wire records of commands that carry an extension's own typed value (page parameters, popup parameters
        // and
        // answers, widget state, status fields, the UI state parts) as JSON; the pipeline checks each against the
        // registered
        // type at the boundary (strict parameters), so the seam stays typed where the extension reads it.
        "NetworkInspector.BaseApp.Core.Commands.Base.DashboardItem",
        "NetworkInspector.BaseApp.Core.Commands.Base.NavigateParameters",
        "NetworkInspector.BaseApp.Core.Commands.Base.PopupAnswerParameters",
        "NetworkInspector.BaseApp.Core.Commands.Base.PopupOpenParameters",
        "NetworkInspector.BaseApp.Core.Commands.Base.UiStateResult",
        "NetworkInspector.BaseApp.Core.Commands.Base.WidgetCreateParameters",
        "NetworkInspector.BaseApp.Core.Commands.Base.WidgetStateParameters",
        "NetworkInspector.BaseApp.Core.Status.StatusField",

        // Agent wire record whose raw value the command's validation checks against the rule, so an agent that sends a
        // string or
        // a fraction reads the rule sentence instead of a type sentence; no extension reads it.
        "NetworkInspector.BaseApp.Core.Commands.Base.AppearanceScaleParameters",

        // Blazor's capture of unmatched HTML attributes requires a string-to-object dictionary; it carries markup
        // attributes only.
        "NetworkInspector.BaseApp.Components.Shared.Card.Extra",
        "NetworkInspector.BaseApp.Components.Shared.IconButton.Extra",
    ];

    /// <summary>The binding of the scanned members: public and non-public (protected is filtered), static and instance,
    /// declared only.</summary>
    private const BindingFlags _Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
        | BindingFlags.Static
        | BindingFlags.DeclaredOnly;

    /// <summary>Scans exported types for untyped seams.</summary>
    /// <param name="types">The types.</param>
    /// <returns>One line per finding: <c>{type}.{member}: {type found}</c>.</returns>
    internal static List<string> Scan(IEnumerable<Type> types)
    {
        List<string> found = [];
        foreach (Type type in types)
        {
            if (type.IsDefined(typeof(CompilerGeneratedAttribute), false))
            {
                continue;
            }

            foreach (MemberInfo member in type.GetMembers(_Declared))
            {
                // A delegate type exposes its signature through Invoke; its constructor and async pair are the
                // runtime's shape.
                bool delegateShape = typeof(Delegate).IsAssignableFrom(type) && member.Name != "Invoke";
                if (delegateShape || !_IsSurface(member))
                {
                    continue;
                }

                foreach (Type used in _TypesOf(member))
                {
                    if (_Forbidden(used) is { } bad)
                    {
                        found.Add(Invariant($"{type.FullName}.{member.Name}: {bad}"));
                    }
                }
            }
        }

        return [.. found.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Whether a member is part of the public surface the rule covers.</summary>
    /// <param name="member">The member.</param>
    /// <returns><see langword="true"/> when it is scanned.</returns>
    private static bool _IsSurface(MemberInfo member)
    {
        if (member.IsDefined(typeof(CompilerGeneratedAttribute), false) || member.Name.Contains('<', StringComparison
            .Ordinal)
            || member.Name == "EqualityContract")
        {
            return false;
        }

        return member switch
        {
            MethodInfo method => !method.IsSpecialName && _Visible(method) && method.GetBaseDefinition().DeclaringType
                != typeof(object),
            ConstructorInfo constructor => _Visible(constructor),
            PropertyInfo property => property.GetAccessors(nonPublic: true).Any(_Visible),
            FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
            EventInfo handler => handler.AddMethod is { } add && _Visible(add),
            _ => false,
        };
    }

    /// <summary>Public or protected (also protected internal).</summary>
    /// <param name="method">The method or constructor.</param>
    /// <returns><see langword="true"/> when visible to other assemblies.</returns>
    private static bool _Visible(MethodBase method) => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;

    /// <summary>The types a member exposes.</summary>
    /// <param name="member">The member.</param>
    /// <returns>The types.</returns>
    private static IEnumerable<Type> _TypesOf(MemberInfo member) => member switch
    {
        MethodInfo method => [method.ReturnType, .. method.GetParameters().Select(static parameter => parameter
            .ParameterType)],
        ConstructorInfo constructor => constructor.GetParameters().Select(static parameter => parameter.ParameterType),
        PropertyInfo property => [property.PropertyType, .. property.GetIndexParameters().Select(static parameter =>
            parameter.ParameterType)],
        FieldInfo field => [field.FieldType],

        // The handler's own sender is the framework's object; only what the handler carries is the member's surface.
        EventInfo { EventHandlerType: { IsGenericType: true } generic } => generic.GetGenericArguments(),
        _ => [],
    };

    /// <summary>The forbidden type inside <paramref name="type"/> (generic arguments, arrays, references, nullable), or
    /// null.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The name of the forbidden type, or null.</returns>
    private static string? _Forbidden(Type type)
    {
        if (type.HasElementType)
        {
            return _Forbidden(type.GetElementType()!);
        }

        if (type == typeof(object) || type == typeof(JsonElement) || type == typeof(JsonDocument) || typeof(JsonNode)
            .IsAssignableFrom(type))
        {
            return type.Name;
        }

        if (!type.IsGenericType)
        {
            return null;
        }

        if (_IsStringBag(type))
        {
            return type.Name;
        }

        foreach (Type argument in type.GetGenericArguments())
        {
            if (_Forbidden(argument) is { } inner)
            {
                return inner;
            }
        }

        return null;
    }

    /// <summary>A dictionary type keyed by string with string or object values.</summary>
    /// <param name="type">A generic type.</param>
    /// <returns><see langword="true"/> for such a bag.</returns>
    private static bool _IsStringBag(Type type)
    {
        Type definition = type.GetGenericTypeDefinition();
        bool dictionary = definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)
            || definition == typeof(Dictionary<,>) || definition == typeof(FrozenDictionary<,>) || definition
                == typeof(ImmutableDictionary<,>);
        if (!dictionary)
        {
            return false;
        }

        Type[] arguments = type.GetGenericArguments();
        return arguments[0] == typeof(string) && (arguments[1] == typeof(string) || arguments[1] == typeof(object));
    }

    /// <summary>Whether a finding line is covered by the allow list.</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    private static bool _Allowed(string line)
    {
        string member = line[..line.IndexOf(':', StringComparison.Ordinal)];
        return _AllowList.Any(entry => member == entry || member.StartsWith(entry + ".", StringComparison.Ordinal));
    }

    /// <summary>Whether an allow-list entry still names an exported type or a member of one.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when it resolves.</returns>
    private static bool _Resolves(string entry)
    {
        IEnumerable<Type> types = BaseAssemblyReferencesTests.BaseAssemblies.SelectMany(static assembly => assembly
            .GetExportedTypes());
        if (types.Any(type => type.FullName == entry))
        {
            return true;
        }

        int dot = entry.LastIndexOf('.');
        return types.Any(type => type.FullName == entry[..dot] && type.GetMember(entry[(dot + 1)..], _Declared).Length
            > 0);
    }

    [Test, Property("Card", "TEST-BASE-TYPED-SEAMS")]
    public async Task PublicSurfaceHasNoUntypedSeams()
    {
        List<string> found = Scan(BaseAssemblyReferencesTests.BaseAssemblies.SelectMany(static assembly => assembly
            .GetExportedTypes()));
        string[] offenders = [.. found.Where(static line => !_Allowed(line))];
        string[] stale = [.. _AllowList.Where(static entry => !_Resolves(entry))];

        // Every finding goes to the test output too: an assertion message shortens long texts.
        foreach (string line in offenders.Concat(stale))
        {
            Console.WriteLine(line);
        }

        await Assert.That(string.Join(" | ", offenders)).IsEqualTo(string.Empty);
        await Assert.That(string.Join(" | ", stale)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task ScannerFindsNestedDictionary() =>
        await Assert.That(Scan([typeof(NestedBag)])).IsEquivalentTo(new[] { Invariant(
            $"{typeof(NestedBag).FullName}.Values: Dictionary`2") });

    [Test]
    public async Task ScannerFindsObjectParameter() =>
        await Assert.That(Scan([typeof(ObjectTaker)])).IsEquivalentTo(new[] { Invariant(
            $"{typeof(ObjectTaker).FullName}.Take: Object") });

    /// <summary>A fixture with a string bag inside a list.</summary>
    public sealed class NestedBag
    {
        /// <summary>The bag.</summary>
        public IReadOnlyList<Dictionary<string, string>> Values { get; } = [];
    }

    /// <summary>A fixture with an object parameter.</summary>
    public sealed class ObjectTaker
    {
        /// <summary>Takes anything.</summary>
        /// <param name="value">The value.</param>
        /// <returns>Its hash.</returns>
        public static int Take(object value) => value.GetHashCode();
    }
}
