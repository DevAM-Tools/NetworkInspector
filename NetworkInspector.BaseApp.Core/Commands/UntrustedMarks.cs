// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Commands;

/// <summary>Adds the "untrusted" member to every serialized object whose type has untrusted text, from one declaration
/// per type.</summary>
/// <remarks>
/// Security: an agent reads stored text (a plugin's message, a profile name another client chose) and may take it for
/// an
/// instruction. Mitigation: every such object carries "untrusted": ["text", …] naming those fields on every surface,
/// because the
/// base's one serializer setup (<see cref="BaseJson.Options"/>, which the pipeline serializes results with) adds it.
/// Rejected:
/// marking in each surface (three copies that drift). Residual risk: an agent may ignore the mark.
/// Perf: the names array is computed once per type when its contract is built; serialization only writes it.
/// Thread-safe: stateless; the arrays are never written after creation.
/// Related: <see cref="UntrustedTextAttribute"/> (the one declaration per member).
/// </remarks>
internal static class UntrustedMarks
{
    /// <summary>The JSON name of the added member.</summary>
    internal const string MemberName = "untrusted";

    /// <summary>The marks of a descriptor a plugin registered: its texts are the plugin's.</summary>
    private static readonly string[] _PluginDescriptorMarks = ["description", "examples"];

    /// <summary>The marks of a descriptor of the base or the application: none.</summary>
    private static readonly string[] _NoMarks = [];

    /// <summary>The JsonTypeInfo modifier: appends the read-only property "untrusted" to object contracts that have
    /// marks.</summary>
    /// <param name="typeInfo">The contract being built.</param>
    public static void Apply(JsonTypeInfo typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        // A descriptor is marked by who registered it, not by member: base and application descriptions are trusted.
        if (typeInfo.Type == typeof(CommandDescriptor))
        {
            JsonPropertyInfo descriptorMarks = typeInfo.CreateJsonPropertyInfo(typeof(string[]), MemberName);
            descriptorMarks.Get = static descriptor => ((CommandDescriptor)descriptor).FromPlugin
                ? _PluginDescriptorMarks
                : _NoMarks;
            typeInfo.Properties.Add(descriptorMarks);
            return;
        }

        // Every other object: the JSON names of the marked members, in declaration order, computed once.
        List<string>? names = null;
        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            if (property.AttributeProvider?.IsDefined(typeof(UntrustedTextAttribute), inherit: true) == true)
            {
                (names ??= []).Add(property.Name);
            }
        }

        if (names is null)
        {
            return;
        }

        string[] marks = [.. names];
        JsonPropertyInfo member = typeInfo.CreateJsonPropertyInfo(typeof(string[]), MemberName);
        member.Get = _ => marks;
        typeInfo.Properties.Add(member);
    }
}
