// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Agents;

/// <summary>The display name rule of an instance on every surface: REST, MCP, the command line, and application code
/// accept and
/// refuse the same names with the same sentence, and a refused name changes nothing.</summary>
/// <remarks>Host effect: contained. The sample runs in process on a loopback port the system picks; the command line
/// runs as an
/// in-process verb that attaches to it with the printed token.</remarks>
[Category("Slow")] // Slow by design: starts the web host in process and runs command-line verbs against it.
public sealed class InstanceNameRuleTests
{
    #region Cases

    /// <summary>The sentence of a name outside 1 to 64 characters.</summary>
    private const string _LengthRule = "An instance name needs 1 to 64 characters.";

    /// <summary>The sentence of a name with a space at either end.</summary>
    private const string _EdgeRule = "An instance name may not start or end with a space.";

    /// <summary>The sentence of a name with a character outside the allowed set.</summary>
    private const string _CharacterRule = "An instance name may hold letters, digits, spaces, and . _ - ( ) # only.";

    /// <summary>The name counter 2 of the sample carries.</summary>
    private const string _SecondName = "Workshop";

    /// <summary>The sentence of a name counter 2 carries already.</summary>
    private const string _UniqueRule = "An instance name must be unique within its kind; counter:2 has the name Workshop.";

    /// <summary>The names every surface accepts, in the order they are tried; the last one stays.</summary>
    private static readonly string[] _Accepted = ["a", new string('m', 64), "Tür 1 (Süd) #2"];

    /// <summary>The names every surface refuses, each with the sentence of the rule it breaks.</summary>
    private static readonly (string Name, string Sentence)[] _Refused =
    [
        (new string('m', 65), _LengthRule),
        (string.Empty, _LengthRule),
        (" x", _EdgeRule),
        ("x ", _EdgeRule),
        ("a<b", _CharacterRule),
        ("a\nb", _CharacterRule),
        ("a\u0007b", _CharacterRule),
        (_SecondName, _UniqueRule),
    ];

    /// <summary>Counter 1 of the sample.</summary>
    private static readonly TargetInstanceId _First = new("counter", "1");

    #endregion

    #region Surfaces

    /// <summary>One rename and its answer: ok, or the code and the sentence of the refusal.</summary>
    /// <param name="Ok">Whether the name was taken.</param>
    /// <param name="Code">The error code text, or null when ok (code has no code: <c>InvalidParameters</c> stands for a
    /// refusal).</param>
    /// <param name="Sentence">The refusal sentence, or null when ok.</param>
    private sealed record RenameAnswer(bool Ok, string? Code, string? Sentence);

    /// <summary>Starts the sample with the access token on, so the command line attaches with it, and accepts the
    /// licenses.</summary>
    /// <returns>The running sample.</returns>
    private static async Task<InProcessSample> _StartAsync()
    {
        InProcessSample sample = await InProcessSample.StartAsync(arguments: ["--set", "access.requireToken=true"]);
        sample.Token = sample.PrintedToken();
        await sample.AcceptLicensesAsync();
        return sample;
    }

    /// <summary>The parameters of a rename of counter 1.</summary>
    /// <param name="name">The new name.</param>
    /// <returns>The JSON text.</returns>
    private static string _RenameJson(string name) =>
        JsonSerializer.Serialize(new Dictionary<string, string> { ["target"] = _First.ToString(), ["name"] = name });

    /// <summary>Reads an answer body of REST or MCP: ok, or the error's code and message.</summary>
    /// <param name="answer">The answer: the REST body, or the MCP structured content.</param>
    /// <returns>The answer.</returns>
    private static RenameAnswer _Read(JsonElement answer) => answer.TryGetProperty("error", out JsonElement error)
        ? new RenameAnswer(false, error.GetProperty("code").GetString(), error.GetProperty("message").GetString())
        : new RenameAnswer(true, null, null);

    /// <summary>Renames counter 1 over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The answer.</returns>
    private static async Task<RenameAnswer> _RestAsync(InProcessSample sample, string name)
    {
        using JsonDocument body = (await sample.SendAsync(HttpMethod.Post, "/api/commands/instances.rename", _RenameJson(name))).Json();
        return _Read(body.RootElement);
    }

    /// <summary>Renames counter 1 over MCP.</summary>
    /// <param name="mcp">The client.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The answer.</returns>
    private static async Task<RenameAnswer> _McpAsync(McpClient mcp, string name)
    {
        using JsonDocument body = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "instances.rename", _RenameJson(name))));
        return _Read(body.RootElement);
    }

    /// <summary>Renames counter 1 on the command line, attached to the running sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The answer: the code and sentence from the error line
    /// <c>{Code}: {sentence} (parameter name)</c>.</returns>
    private static async Task<RenameAnswer> _CliAsync(InProcessSample sample, string name)
    {
        ProcessResult result = await InProcessVerb.RunAsync(sample.SettingsPath, new StringReader(sample.Token + "\n"),
            "run", "instances.rename",
            "--param", "target=" + _First, "--param", "name=" + name, "--json", "--token-stdin");
        if (result.ExitCode == 0)
        {
            return new RenameAnswer(true, null, null);
        }

        string line = result.Error.Trim();
        int colon = line.IndexOf(": ", StringComparison.Ordinal);
        const string Suffix = " (parameter name)";
        string sentence = line.EndsWith(Suffix, StringComparison.Ordinal)
            ? line[(colon + 2)..^Suffix.Length]
            : line[(colon + 2)..];
        return new RenameAnswer(false, line[..colon], sentence);
    }

    /// <summary>Renames counter 1 from application code.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The answer; a refusal carries <c>InvalidParameters</c> as its code, since code gets the sentence
    /// only.</returns>
    private static Task<RenameAnswer> _CodeAsync(InProcessSample sample, string name) =>
        Task.FromResult(sample.Composition.Targets.TrySetName(_First, name, out string? problem)
            ? new RenameAnswer(true, null, null)
            : new RenameAnswer(false, "InvalidParameters", problem));

    /// <summary>The name of counter 1 as <c>instances.list</c> answers it over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The name.</returns>
    private static async Task<string?> _ListedNameAsync(InProcessSample sample)
    {
        using JsonDocument body = (await sample.SendAsync(HttpMethod.Post, "/api/commands/instances.list", "{}")).Json();
        return _NameIn(body.RootElement.GetProperty("result"));
    }

    /// <summary>The name of counter 1 in a result of <c>instances.list</c>.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The name, or null when counter 1 is not listed.</returns>
    private static string? _NameIn(JsonElement result) => result.GetProperty("entries").EnumerateArray()
        .Where(static row => row.GetProperty("target").GetString() == "counter:1")
        .Select(static row => row.GetProperty("name").GetString())
        .FirstOrDefault();

    #endregion

    [Test]
    [Property("Card", "TEST-INSTANCE-NAME-RULE")]
    public async Task EverySurfaceAcceptsAndRefusesTheSameNames()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        (string Surface, Func<string, Task<RenameAnswer>> Rename)[] surfaces =
        [
            ("rest", name => _RestAsync(sample, name)),
            ("mcp", name => _McpAsync(mcp, name)),
            ("cli", name => _CliAsync(sample, name)),
            ("code", name => _CodeAsync(sample, name)),
        ];
        List<string> wrong = [];

        foreach ((string surface, Func<string, Task<RenameAnswer>> rename) in surfaces)
        {
            // Accepted: one character, 64 characters, and letters beyond ASCII with digits, spaces, and ( ) #.
            foreach (string name in _Accepted)
            {
                RenameAnswer answer = await rename(name);
                string? listed = await _ListedNameAsync(sample);
                if (!answer.Ok || listed != name)
                {
                    wrong.Add(Invariant($"{surface} '{name}': {answer} listed '{listed}'"));
                }
            }

            // Refused: each with InvalidParameters and the sentence of its rule; the last accepted name stays.
            string kept = _Accepted[^1];
            foreach ((string name, string sentence) in _Refused)
            {
                RenameAnswer answer = await rename(name);
                string? listed = await _ListedNameAsync(sample);
                _ = sample.Composition.Targets.TryGetFace(_First, out InstanceFace? face);
                if (answer != new RenameAnswer(false, "InvalidParameters", sentence) || listed != kept || face?.Name != kept)
                {
                    wrong.Add(Invariant($"{surface} '{name}': {answer} listed '{listed}' face '{face?.Name}'"));
                }
            }
        }

        // The old name stays on every surface: REST, MCP, the command line, and code read the same.
        using JsonDocument overMcp = JsonDocument.Parse(McpHttp.Json(await McpHttp.RunAsync(mcp, "instances.list")));
        ProcessResult onCli = await InProcessVerb.RunAsync(sample.SettingsPath, new StringReader(sample.Token + "\n"), "run",
            "instances.list", "--json",
            "--token-stdin");
        using JsonDocument cliList = JsonDocument.Parse(onCli.Output);
        _ = sample.Composition.Targets.TryGetFace(_First, out InstanceFace? last);

        await Assert.That(wrong).IsEmpty();
        await Assert.That(await _ListedNameAsync(sample)).IsEqualTo(_Accepted[^1]);
        await Assert.That(_NameIn(overMcp.RootElement)).IsEqualTo(_Accepted[^1]);
        await Assert.That(_NameIn(cliList.RootElement)).IsEqualTo(_Accepted[^1]);
        await Assert.That(last?.Name).IsEqualTo(_Accepted[^1]);
    }

    [Test]
    [Property("Card", "TEST-INSTANCE-NAME-RULE")]
    public async Task TwoAgentsRenamingToOneNameAtOnceExactlyOneSucceeds()
    {
        await using InProcessSample sample = await _StartAsync();
        await using McpClient mcp = await McpHttp.ConnectAsync(sample);
        string one = JsonSerializer.Serialize(new Dictionary<string, string> { ["target"] = "counter:1", ["name"] = "Shared name" });
        string two = JsonSerializer.Serialize(new Dictionary<string, string> { ["target"] = "counter:2", ["name"] = "Shared name" });

        Task<RawAnswer> overRest = sample.SendAsync(HttpMethod.Post, "/api/commands/instances.rename", one);
        Task<CallToolResult> overMcp = McpHttp.RunAsync(mcp, "instances.rename", two);
        await Task.WhenAll(overRest, overMcp);
        using JsonDocument restBody = (await overRest).Json();
        using JsonDocument mcpBody = JsonDocument.Parse(McpHttp.Json(await overMcp));
        RenameAnswer[] answers = [_Read(restBody.RootElement), _Read(mcpBody.RootElement)];
        _ = sample.Composition.Targets.TryGetFace(new TargetInstanceId("counter", "1"), out InstanceFace? first);
        _ = sample.Composition.Targets.TryGetFace(new TargetInstanceId("counter", "2"), out InstanceFace? second);
        string[] names = [first!.Name, second!.Name]; // Both counters exist for the whole test.

        await Assert.That(answers.Count(static answer => answer.Ok)).IsEqualTo(1);
        await Assert.That(answers.Single(static answer => !answer.Ok).Code).IsEqualTo("InvalidParameters");
        await Assert.That(answers.Single(static answer => !answer.Ok).Sentence).StartsWith("An instance name must be unique within its kind; counter:");
        await Assert.That(names.Count(static name => name == "Shared name")).IsEqualTo(1);
    }
}
