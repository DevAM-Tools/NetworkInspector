// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Hosting;

/// <summary>The command-line parser: every rule of the usage table, errors over <c>--help</c>, and the usage
/// text.</summary>
public sealed class CommandLineParserTests
{
    /// <summary>A valid hash of the accept option.</summary>
    private static readonly string _Hash = new('a', 64);

    [Test]
    [Arguments(new[] { "--port" }, "--port needs a value between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "--no-ui" }, "--port needs a value between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "x" }, "--port x is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "80" }, "--port 80 is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "65536" }, "--port 65536 is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "+5000" }, "--port +5000 is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "0" }, "--port 0 is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "1023" }, "--port 1023 is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "AUTO" }, "--port AUTO is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "automatic" }, "--port automatic is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--port", "" }, "--port  is not a port between 1024 and 65535 or auto.")]
    [Arguments(new[] { "--settings-path" }, "--settings-path needs a value.")]
    [Arguments(new[] { "--profile" }, "--profile needs a value.")]
    [Arguments(new[] { "--accept-licenses" }, "--accept-licenses needs a value.")]
    [Arguments(new[] { "--set" }, "--set needs a value.")]
    [Arguments(new[] { "--set", "ui.theme" }, "--set ui.theme needs the form key=value.")]
    [Arguments(new[] { "--set", "=dark" }, "--set =dark needs the form key=value.")]
    [Arguments(new[] { "--set", "ui.theme=dark", "--set", "ui.theme=light" }, "--set ui.theme is given twice.")]
    [Arguments(new[] { "--accept-licenses", "ABC" }, "--accept-licenses needs the 64-character hash that 'license show' prints.")]
    [Arguments(new[] { "--desktop", "--no-ui" }, "--desktop and --no-ui cannot be combined.")]
    [Arguments(new[] { "--mcp-stdio", "--desktop" }, "--mcp-stdio cannot be combined with --desktop.")]
    [Arguments(new[] { "--mcp-stdio", "--no-ui" }, "--mcp-stdio cannot be combined with --no-ui.")]
    [Arguments(new[] { "--mcp-stdio", "--no-browser" }, "--mcp-stdio cannot be combined with --no-browser.")]
    [Arguments(new[] { "--port", "5000", "--mcp-stdio" }, "--mcp-stdio cannot be combined with --port.")]
    [Arguments(new[] { "--no-browser", "--no-browser" }, "--no-browser is given more than once.")]
    [Arguments(new[] { "--port", "5000", "--port", "5001" }, "--port is given more than once.")]
    [Arguments(new[] { "--port", "auto", "--port", "auto" }, "--port is given more than once.")]
    [Arguments(new[] { "--port", "auto", "--port", "5001" }, "--port is given more than once.")]
    [Arguments(new[] { "--port", "auto", "--mcp-stdio" }, "--mcp-stdio cannot be combined with --port.")]
    [Arguments(new[] { "--bogus" }, "Unknown option --bogus; see --help.")]
    [Arguments(new[] { "show" }, "Unknown command word show; see --help.")]
    public async Task EachUsageRuleHasItsSentence(string[] args, string problem)
    {
        CommandLine line = CommandLineParser.Parse(args);

        await Assert.That(line.Problem).IsEqualTo(problem);
    }

    [Test]
    public async Task ErrorsWinOverHelp()
    {
        CommandLine line = CommandLineParser.Parse(["--help", "--bogus"]);

        await Assert.That(line.Problem).IsEqualTo("Unknown option --bogus; see --help.");
    }

    [Test]
    public async Task McpStdioTakesSetAndAcceptLicenses()
    {
        CommandLine line = CommandLineParser.Parse(["--mcp-stdio", "--set", "a.b=1", "--accept-licenses", _Hash, "--settings-path", "x"]);

        await Assert.That(line.Problem).IsNull();
        await Assert.That(line.Verb).IsEqualTo(CommandLineVerb.McpStdio);
        await Assert.That(line.Start.Mode).IsEqualTo(StartMode.NoUi);
        await Assert.That(line.Start.AcceptLicensesHash).IsEqualTo(_Hash);
        await Assert.That(line.Start.RunOverrides.Single().Key).IsEqualTo("a.b");
    }

    [Test]
    public async Task HelpAloneIsTheHelpVerb()
    {
        CommandLine line = CommandLineParser.Parse(["--help"]);

        await Assert.That(line.Problem).IsNull();
        await Assert.That(line.Verb).IsEqualTo(CommandLineVerb.Help);
    }

    [Test]
    public async Task EmptyArgumentsStartInTheBrowser()
    {
        CommandLine line = CommandLineParser.Parse([]);

        await Assert.That(line.Problem).IsNull();
        await Assert.That(line.Verb).IsEqualTo(CommandLineVerb.Start);
        await Assert.That(line.Start.Mode).IsEqualTo(StartMode.Web);
        await Assert.That(line.Start.NoBrowser).IsFalse();
        await Assert.That(line.Start.Port).IsNull();
        await Assert.That(line.Start.PortAuto).IsFalse();
        await Assert.That(line.Start.RunOverrides.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PortAutoAsksForASystemPortWithoutANumber()
    {
        CommandLine line = CommandLineParser.Parse(["--no-ui", "--port", "auto"]);

        await Assert.That(line.Problem).IsNull();
        await Assert.That(line.Start.PortAuto).IsTrue();
        await Assert.That(line.Start.Port).IsNull();
    }

    [Test]
    [Arguments("1024", 1024)]
    [Arguments("65535", 65535)]
    public async Task PortNumberAtEachEndIsTakenWithoutAuto(string text, int port)
    {
        CommandLine line = CommandLineParser.Parse(["--port", text]);

        await Assert.That(line.Problem).IsNull();
        await Assert.That(line.Start.Port).IsEqualTo(port);
        await Assert.That(line.Start.PortAuto).IsFalse();
    }

    [Test]
    public async Task EveryValueReachesItsOption()
    {
        CommandLine line = CommandLineParser.Parse(["--no-ui", "--port", "1024", "--settings-path", "s", "--profile", "work",
            "--set", " ui.theme = light ", "--set", "log.level=Debug", "--accept-licenses", _Hash]);

        await Assert.That(line.Problem).IsNull();
        await Assert.That(line.Start.Mode).IsEqualTo(StartMode.NoUi);
        await Assert.That(line.Start.Port).IsEqualTo(1024);
        await Assert.That(line.Start.SettingsPath).IsEqualTo("s");
        await Assert.That(line.Start.Profile).IsEqualTo("work");
        await Assert.That(line.Start.RunOverrides.Select(static item => item.Key)).IsEquivalentTo(["ui.theme", "log.level"]);
        await Assert.That(line.Start.AcceptLicensesHash).IsEqualTo(_Hash);
    }
}

/// <summary>The usage text lists every start option.</summary>
public sealed class UsageTests
{
    [Test]
    [Arguments("--desktop")]
    [Arguments("--no-ui")]
    [Arguments("--no-browser")]
    [Arguments("--port <n>")]
    [Arguments("--settings-path <dir>")]
    [Arguments("--profile <name>")]
    [Arguments("--set <key>=<value>")]
    [Arguments("--accept-licenses <h>")]
    [Arguments("--mcp-stdio")]
    [Arguments("--help")]
    public async Task EveryStartOptionIsListed(string option)
    {
        string usage = CommandLineParser.Usage(SampleApplication.CreateIdentity());

        await Assert.That(usage).Contains("\n  " + option + " ");
        await Assert.That(usage).Contains("Starts Sample Application.");
    }

    [Test]
    public async Task PortLineNamesAuto()
    {
        string usage = CommandLineParser.Usage(SampleApplication.CreateIdentity());

        await Assert.That(usage).Contains("\n                          --port auto: the system picks a free port at this start; app.port is ignored.\n");
    }
}
