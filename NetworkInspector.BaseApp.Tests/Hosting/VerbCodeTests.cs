// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The verb grammar: every usage rule, the forms, and the verb after option values.</summary>
public sealed class VerbLineParserTests
{
    [Test]
    [Arguments(new[] { "run" }, "run needs a command name.")]
    [Arguments(new[] { "run", "x", "--param", "amount" }, "--param amount needs the form name=value.")]
    [Arguments(new[] { "run", "x", "--param", "a=1", "--param", "a=2" }, "--param a is given twice.")]
    [Arguments(new[] { "run", "x", "--param", "a=1", "--params-file", "f" }, "--param and --params-file cannot be combined.")]
    [Arguments(new[] { "run", "x", "--attach", "--standalone" }, "--attach and --standalone cannot be combined.")]
    [Arguments(new[] { "run", "x", "--set", "a=1", "--attach" }, "--set applies to a standalone run only; drop --attach or --set.")]
    [Arguments(new[] { "run", "x", "--token-stdin", "--standalone" }, "--token-stdin applies to an attach only; drop --standalone or --token-stdin.")]
    [Arguments(new[] { "run", "x", "--colour" }, "Unknown option --colour for run.")]
    [Arguments(new[] { "run", "x", "--token", "t" }, "Unknown option --token for run.")]
    [Arguments(new[] { "help", "--json" }, "Unknown option --json for help.")]
    [Arguments(new[] { "license" }, "license needs show or accept <hash>.")]
    [Arguments(new[] { "license", "accept" }, "license accept needs the 64-character hash that 'license show' prints.")]
    [Arguments(new[] { "license", "accept", "abc" }, "license accept needs the 64-character hash that 'license show' prints.")]
    [Arguments(new[] { "bogus" }, "Unknown command word bogus; see --help.")]
    public async Task EachVerbRuleHasItsSentence(string[] args, string problem) =>
        await Assert.That(CommandLineParser.Parse(args).Problem).IsEqualTo(problem);

    [Test]
    public async Task TargetIsCheckedAtParseTime()
    {
        CommandLine line = CommandLineParser.Parse(["run", "x", "--target", "nocolon"]);

        await Assert.That(line.Problem).StartsWith("--target nocolon: ");
    }

    [Test]
    public async Task FormsAndValues()
    {
        CommandLine run = CommandLineParser.Parse(["run", "sample.counter.add", "--param", "amount=2", "--json", "--yes", "--dry-run", "--target", "a:b"]);
        CommandLine help = CommandLineParser.Parse(["help"]);
        CommandLine helpOne = CommandLineParser.Parse(["help", "app.status"]);
        CommandLine show = CommandLineParser.Parse(["license", "show", "--json"]);
        CommandLine accept = CommandLineParser.Parse(["license", "accept", new string('a', 64)]);

        await Assert.That(run.Verb).IsEqualTo(CommandLineVerb.Run);
        await Assert.That(run.Call!.Command).IsEqualTo("sample.counter.add");
        await Assert.That(run.Call.Parameters.Single().Value).IsEqualTo("2");
        await Assert.That(run.Call.Json && run.Call.Yes && run.Call.DryRun).IsTrue();
        await Assert.That(run.Call.Target).IsEqualTo("a:b");
        await Assert.That(help.Verb).IsEqualTo(CommandLineVerb.CommandHelp);
        await Assert.That(help.Call!.Command).IsNull();
        await Assert.That(helpOne.Call!.Command).IsEqualTo("app.status");
        await Assert.That(show.Verb).IsEqualTo(CommandLineVerb.LicenseShow);
        await Assert.That(show.Call!.Json).IsTrue();
        await Assert.That(accept.Verb).IsEqualTo(CommandLineVerb.LicenseAccept);
        await Assert.That(accept.Call!.Hash).IsEqualTo(new string('a', 64));
        await Assert.That(run.ToCoreOptions(SampleApplication.CreateIdentity()).Mode).IsEqualTo(StartMode.Tool);
    }

    [Test]
    [Arguments(new[] { "--settings-path", "X", "run", "settings.read" }, null)]
    [Arguments(new[] { "--port", "5100", "run", "app.status" }, "Unknown option --port for run.")]
    [Arguments(new[] { "--set", "k=v", "run", "app.status" }, null)]
    public async Task VerbAfterOptionValuesIsFound(string[] args, string? problem)
    {
        CommandLine line = CommandLineParser.Parse(args);

        await Assert.That(line.Verb).IsEqualTo(CommandLineVerb.Run);
        await Assert.That(line.Problem).IsEqualTo(problem);
    }

    [Test]
    [Arguments("run <command>")]
    [Arguments("help <command>")]
    [Arguments("license show")]
    [Arguments("license accept <hash>")]
    public async Task UsageListsEveryVerbForm(string form) =>
        await Assert.That(CommandLineParser.Usage(SampleApplication.CreateIdentity())).Contains(form);
}

/// <summary>The --param texts by the parameter schema.</summary>
public sealed class ParameterTextTests
{
    /// <summary>A schema with one property of each kind.</summary>
    private const string _Schema = "{\"type\":\"object\",\"properties\":{\"i\":{\"type\":\"integer\"},\"n\":{\"type\":[\"number\",\"null\"]},"
        + "\"b\":{\"type\":\"boolean\"},\"a\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"}},\"o\":{\"type\":\"object\"},\"s\":{\"type\":\"string\"}}}";

    /// <summary>The JSON of one --param.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The text.</param>
    /// <returns>The written object.</returns>
    private static string _Write(string name, string value) =>
        Encoding.UTF8.GetString(ParameterText.Write(_Schema, [new KeyValuePair<string, string>(name, value)]));

    [Test]
    [Arguments("i", "2", "{\"i\":2}")]
    [Arguments("i", "x", "{\"i\":\"x\"}")]
    [Arguments("n", "1.5", "{\"n\":1.5}")]
    [Arguments("b", "true", "{\"b\":true}")]
    [Arguments("b", "yes", "{\"b\":\"yes\"}")]
    [Arguments("a", "1,2", "{\"a\":[1,2]}")]
    [Arguments("o", "{\"k\":1}", "{\"o\":{\"k\":1}}")]
    [Arguments("o", "nope", "{\"o\":\"nope\"}")]
    [Arguments("s", "12", "{\"s\":\"12\"}")]
    [Arguments("unknown", "3", "{\"unknown\":\"3\"}")]
    public async Task EachTypeMapsItsText(string name, string value, string expected) =>
        await Assert.That(_Write(name, value)).IsEqualTo(expected);
}

/// <summary>The attach records: folder, write and find, other folders, ended processes, damaged records, permissions,
/// shape.</summary>
[NotInParallel]
public sealed class AttachRecordsTests
{
    /// <summary>An identity of its own, so the records of the tests never meet the sample's.</summary>
    private static readonly ApplicationIdentity _Identity = new("Attach.Test", "Attach Test", "AttachTestRecords", "1.0.0");

    /// <summary>Removes the record folder of the test identity.</summary>
    private static void _Clean()
    {
        string folder = AttachRecords.Folder(_Identity);
        if (Directory.Exists(folder))
        {
            Directory.Delete(Path.GetDirectoryName(folder)!, recursive: true);
        }
    }

    [Test]
    public async Task RecordFolderIsTheReservedName() =>
        await Assert.That(Path.GetFileName(AttachRecords.Folder(_Identity))).IsEqualTo(ApplicationIdentity
            .AttachFolderName);

    [Test]
    public async Task WriteFindOtherFolderAndShape()
    {
        _Clean();
        try
        {
            using TempFolder settings = new();
            bool written = AttachRecords.TryWrite(_Identity, new Uri("http://127.0.0.1:5999/"), settings.Path, out string? path, out _);
            IReadOnlyList<AttachRecord> found = AttachRecords.FindLive(_Identity, settings.Path);
            IReadOnlyList<AttachRecord> other = AttachRecords.FindLive(_Identity, Path.Combine(settings.Path, "other"));
            using JsonDocument json = JsonDocument.Parse(await File.ReadAllTextAsync(path!));

            await Assert.That(written).IsTrue();
            await Assert.That(found.Single().ProcessId).IsEqualTo(Environment.ProcessId);
            await Assert.That(found.Single().Address.Port).IsEqualTo(5999);
            await Assert.That(other).IsEmpty();
            await Assert.That(json.RootElement.EnumerateObject().Select(static member => member.Name).Order(
                StringComparer.Ordinal).ToArray())
                .IsEquivalentTo(["address", "application", "formatVersion", "pid", "processStart", "settingsFolder"], CollectionOrdering.Matching);
            await Assert.That(FilePermissions.IsUserOnly(path!)).IsTrue();
        }
        finally
        {
            _Clean();
        }
    }

    [Test]
    public async Task EndedProcessAndDamagedRecordsAreDeleted()
    {
        _Clean();
        try
        {
            using TempFolder settings = new();
            string folder = AttachRecords.Folder(_Identity);
            _ = Directory.CreateDirectory(folder);
            string ended = Path.Combine(folder, "1-1.json");
            string damaged = Path.Combine(folder, "2-2.json");
            string withKey = Path.Combine(folder, "3-3.json");
            string full = Path.GetFullPath(settings.Path).Replace("\\", "\\\\", StringComparison.Ordinal);
            await File.WriteAllTextAsync(ended, Invariant(
                $"{{\"formatVersion\":1,\"application\":\"Attach.Test\",\"pid\":{int.MaxValue - 7},\"processStart\":\"2020-01-01T00:00:00Z\",\"address\":\"http://127.0.0.1:1/\",\"settingsFolder\":\"{full}\"}}"));
            await File.WriteAllTextAsync(damaged, "{not json");
            await File.WriteAllTextAsync(withKey, Invariant(
                $"{{\"formatVersion\":1,\"application\":\"Attach.Test\",\"pid\":1,\"processStart\":\"2020-01-01T00:00:00Z\",\"address\":\"http://127.0.0.1:1/\",\"settingsFolder\":\"{full}\",\"attachKey\":\"k\"}}"));

            IReadOnlyList<AttachRecord> found = AttachRecords.FindLive(_Identity, settings.Path);

            await Assert.That(found).IsEmpty();
            await Assert.That(File.Exists(ended) || File.Exists(damaged) || File.Exists(withKey)).IsFalse();
        }
        finally
        {
            _Clean();
        }
    }

    [Test]
    public async Task TwoLiveRecordsAreBothFound()
    {
        _Clean();
        try
        {
            using TempFolder settings = new();
            _ = AttachRecords.TryWrite(_Identity, new Uri("http://127.0.0.1:5001/"), settings.Path, out _, out _);
            _ = AttachRecords.TryWrite(_Identity, new Uri("http://127.0.0.1:5002/"), settings.Path, out _, out _);

            await Assert.That(AttachRecords.FindLive(_Identity, settings.Path).Count).IsEqualTo(2);
        }
        finally
        {
            _Clean();
        }
    }
}

/// <summary>User-only files: permissions, content, replacement, and a folder that cannot be created.</summary>
public sealed class UserOnlyFileTests
{
    [Test]
    public async Task CreatedFileIsUserOnlyAndAnExistingOneIsReplacedWhole()
    {
        using TempFolder temp = new();
        string path = temp.Combine("a", "r.json");

        bool first = UserOnlyFile.TryWrite(path, "{\"long\":\"content\"}"u8, out _);
        bool second = UserOnlyFile.TryWrite(path, "{}"u8, out _);

        await Assert.That(first && second).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("{}");
        await Assert.That(FilePermissions.IsUserOnly(path)).IsTrue();
        await Assert.That(Directory.EnumerateFiles(temp.Combine("a"), "*.tmp")).IsEmpty();
    }

    [Test]
    public async Task FolderThatCannotBeCreatedReturnsTheProblem()
    {
        using TempFolder temp = new();
        string blocker = temp.Combine("file");
        await File.WriteAllTextAsync(blocker, "x");

        bool written = UserOnlyFile.TryWrite(Path.Combine(blocker, "r.json"), "{}"u8, out string? problem);

        await Assert.That(written).IsFalse();
        await Assert.That(problem).IsNotNull();
    }
}

/// <summary>The token read from standard input and the verb output forms.</summary>
public sealed class VerbTokenInputTests
{
    [Test]
    [Arguments("tok\n", "tok", null)]
    [Arguments("tok\r\n", "tok", null)]
    [Arguments("", null, "Standard input held no access token.")]
    [Arguments("\n", null, "Standard input held no access token.")]
    public async Task OneLineIsReadOnce(string input, string? token, string? problem)
    {
        (string? read, string? refused) = await VerbRunner.ReadTokenAsync(new StringReader(input));

        await Assert.That(read).IsEqualTo(token);
        await Assert.That(refused).IsEqualTo(problem);
    }

    [Test]
    public async Task OneHundredTwentyEightPassAndOneMoreIsRefused()
    {
        (string? at, _) = await VerbRunner.ReadTokenAsync(new StringReader(new string('a', 128) + "\n"));
        (string? over, string? problem) = await VerbRunner.ReadTokenAsync(new StringReader(new string('a', 129) + "\n"));

        await Assert.That(at!.Length).IsEqualTo(128);
        await Assert.That(over).IsNull();
        await Assert.That(problem).IsEqualTo("The token on standard input is longer than 128 characters.");
    }

    [Test]
    public async Task CompactIndentedAndErrorLines()
    {
        string compact = VerbOutput.Format("{ \"a\" : [1, 2] }", compact: true);
        string indented = VerbOutput.Format("{\"a\":1}", compact: false);

        await Assert.That(compact).IsEqualTo("{\"a\":[1,2]}");
        await Assert.That(indented).Contains("\n");
        await Assert.That(VerbOutput.ErrorLine(new CommandError(CommandErrorCode.InvalidParameters, "Bad.", "amount")))
            .IsEqualTo("InvalidParameters: Bad. (parameter amount)");
        await Assert.That(VerbOutput.ErrorLine(new CommandError(CommandErrorCode.NotFound, "Gone."))).IsEqualTo("NotFound: Gone.");
    }
}
