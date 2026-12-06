// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core.Tests.Commands;

/// <summary>A record with two marked members and one plain member.</summary>
/// <param name="First">Marked.</param>
/// <param name="Second">Marked.</param>
/// <param name="Plain">Not marked.</param>
public sealed record TwoMarks([property: UntrustedText] string First, [property: UntrustedText] string? Second,
    string Plain);

/// <summary>A record without marks.</summary>
/// <param name="Plain">Not marked.</param>
public sealed record NoMarks(string Plain);

/// <summary>The untrusted member: added once per marked type, never declared, and present on every read of the
/// base.</summary>
public sealed class UntrustedMarksTests
{
    /// <summary>String members of read results that hold no foreign text, each with the reason it is trusted.</summary>
    /// <remarks>Every entry is a fact of the base or the application: a name the code declared, a fixed code word, a
    /// hash, or
    /// a number written as text. A new string member of a read result must be marked or added here with its
    /// reason.</remarks>
    private static readonly FrozenDictionary<string, string> _TrustedFields = new Dictionary<string, string>(
        StringComparer.Ordinal)
    {
        ["name"] = "command, setting, or entry names are declared by code and checked by the name rules",
        ["kind"] = "enum or kind words declared by code",
        ["type"] = "enum words or JSON schema type words",
        ["state"] = "enum words",
        ["activation"] = "enum words",
        ["origin"] = "enum words",
        ["outcome"] = "enum words",
        ["error"] = "enum words",
        ["key"] = "setting keys declared by code",
        ["scope"] = "enum words",
        ["hash"] = "hexadecimal hash the base computed",
        ["hashShort"] = "hexadecimal hash the base computed",
        ["id"] = "ids declared by code (pages, widget types, popup types)",
        ["icon"] = "icon names declared by code",
        ["place"] = "enum words",
        ["owner"] = "owner names given by the application or the plugin loader",
        ["version"] = "versions read from assembly metadata of the application",
        ["theme"] = "enum words of the appearance",
        ["language"] = "language codes the base checks",
        ["groupUiName"] = "group names declared by the base and the application",
        ["unit"] = "unit words of the limits library",
        ["description"] = "base and application descriptions are code; plugin descriptions carry their own mark",
        ["parametersSchemaJson"] = "schemas the base exported from types",
        ["resultSchemaJson"] = "schemas the base exported from types",
        ["targetKind"] = "target kinds declared by code",
        ["title"] = "example titles declared by code",
        ["parametersJson"] = "examples declared by code (log entries carry their own mark)",
        ["displayName"] = "the application's identity",
        ["mode"] = "enum words",
        ["cursor"] = "an opaque cursor the base sealed",
        ["cut"] = "a sentence of the base",
        ["text"] = "texts of the text registry are code (messages carry their own mark)",
        ["value"] = "status values the base or the application wrote",
        ["range"] = "range sentences of the limits library",
        ["defaultValue"] = "limit facts of the limits library",
        ["kinds"] = "plugin kind names declared by the application",
        ["time"] = "times the base wrote",
        ["first"] = "times the base wrote",
        ["last"] = "times the base wrote",
        ["default"] = "a limit default formatted by the limits library",
        ["code"] = "language codes declared by the application",
        ["nativeName"] = "language names declared by the application with its translations",
        ["startPage"] = "a page id declared by code",
        ["parameters"] = "property names of page parameter types declared by code",
        ["pathKind"] = "enum words of SettingPathKind declared by code",
        ["pathFilters"] = "validated '*.alnum+' file filters declared by code",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    [Test]
    public async Task TwoMarkedMembersSerializeOnce()
    {
        string json = JsonSerializer.Serialize(new TwoMarks("a", null, "c"), BaseJson.Options);

        await Assert.That(json).IsEqualTo("{\"first\":\"a\",\"second\":null,\"plain\":\"c\",\"untrusted\":[\"first\",\"second\"]}");
    }

    [Test]
    public async Task NoMarksNoMember()
    {
        string json = JsonSerializer.Serialize(new NoMarks("a"), BaseJson.Options);

        await Assert.That(json).IsEqualTo("{\"plain\":\"a\"}");
    }

    [Test]
    public async Task NoRecordDeclaresAnUntrustedMember()
    {
        Type[] declaring = [.. typeof(CoreComposition).Assembly.GetTypes()
            .Where(static type => type.GetProperty("Untrusted", System.Reflection.BindingFlags.Public | System.Reflection
                .BindingFlags.Instance) is not null)];

        await Assert.That(declaring).IsEmpty();
    }

    [Test]
    public async Task PluginDescriptorMarkedBaseNot()
    {
        CommandDescriptor fromBase = new("a.b", "Base.", CommandKind.Read, null, false, "{}", "{}", [], "base", false, false);
        CommandDescriptor plugin = fromBase with { FromPlugin = true };

        using JsonDocument baseJson = JsonDocument.Parse(JsonSerializer.Serialize(fromBase, BaseJson.Options));
        using JsonDocument pluginJson = JsonDocument.Parse(JsonSerializer.Serialize(plugin, BaseJson.Options));

        await Assert.That(baseJson.RootElement.GetProperty("untrusted").GetArrayLength()).IsEqualTo(0);
        await Assert.That(pluginJson.RootElement.GetProperty("untrusted").EnumerateArray().Select(static name => name
            .GetString()!).ToArray())
            .IsEquivalentTo(["description", "examples"], CollectionOrdering.Matching);
    }

    [Test]
    [Category("Slow")] // Slow by design: composes the whole core once and runs every read.
    public async Task EveryStringOfEveryReadResultIsClassified()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await TestComposition.BuildAsync(folder.Path);
        _ = await core.Commands.Run(LicenseCommands.Accept, new LicenseAcceptParameters(core.Licenses.Hash));
        core.Messages.Emit(MessageType.Warning, "probe", "a probe message");

        List<string> problems = [];
        foreach (CommandDescriptor descriptor in core.Commands.Catalog.All.Where(static descriptor => descriptor.Kind
            == CommandKind.Read))
        {
            string parameters = descriptor.Examples.Count > 0 ? descriptor.Examples[0].ParametersJson : "{}";
            JsonCommandAnswer answer = await core.Commands.Run(descriptor.Name, parameters, CommandOrigin.Ui);
            if (!answer.Ok)
            {
                continue;
            }

            using JsonDocument result = JsonDocument.Parse(answer.ResultJson!);
            _Classify(result.RootElement, descriptor.Name, problems);
        }

        await Assert.That(problems.Distinct(StringComparer.Ordinal).ToArray()).IsEmpty();
    }

    /// <summary>Walks an answer: each string member of an object is marked by the object's untrusted list or a trusted
    /// field.</summary>
    /// <param name="node">The node.</param>
    /// <param name="where">The command and path, for problems.</param>
    /// <param name="problems">Receives unclassified members.</param>
    private static void _Classify(JsonElement node, string where, List<string> problems)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in node.EnumerateArray())
            {
                _Classify(item, where, problems);
            }

            return;
        }

        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        HashSet<string> marked = node.TryGetProperty("untrusted", out JsonElement marks)
            ? [.. marks.EnumerateArray().Select(static mark => mark.GetString()!)]
            : [];
        foreach (JsonProperty member in node.EnumerateObject())
        {
            if (member.Name == "untrusted" || marked.Contains(member.Name))
            {
                continue;
            }

            bool text = member.Value.ValueKind == JsonValueKind.String
                || (member.Value.ValueKind == JsonValueKind.Array && member.Value.EnumerateArray().Any(static item =>
                    item.ValueKind == JsonValueKind.String));
            if (text && !_TrustedFields.ContainsKey(member.Name))
            {
                problems.Add(Invariant($"{where}.{member.Name}"));
            }

            _Classify(member.Value, Invariant($"{where}.{member.Name}"), problems);
        }
    }
}
