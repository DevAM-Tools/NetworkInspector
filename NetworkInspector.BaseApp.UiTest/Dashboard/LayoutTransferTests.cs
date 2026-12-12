// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using CallToolResult = ModelContextProtocol.Protocol.CallToolResult;
using HostSeams = NetworkInspector.BaseApp.Hosting.HostSeams;
using HttpClientTransport = ModelContextProtocol.Client.HttpClientTransport;
using HttpClientTransportOptions = ModelContextProtocol.Client.HttpClientTransportOptions;
using HttpTransportMode = ModelContextProtocol.Client.HttpTransportMode;
using IBrowserLauncher = NetworkInspector.BaseApp.Hosting.IBrowserLauncher;
using Implementation = ModelContextProtocol.Protocol.Implementation;
using JsonArray = System.Text.Json.Nodes.JsonArray;
using JsonNode = System.Text.Json.Nodes.JsonNode;
using LicenseInventory = NetworkInspector.Licensing.LicenseInventory;
using McpClient = ModelContextProtocol.Client.McpClient;
using McpClientOptions = ModelContextProtocol.Client.McpClientOptions;
using SampleApplication = Sample.Application.SampleApplication;

namespace NetworkInspector.BaseApp.UiTest.Dashboard;

/// <summary>The layout transfer in the dashboard's menu: Export to file, Copy layout, Import from file, Paste layout,
/// and Undo import,
/// and the same document on REST, MCP, and the command line.</summary>
/// <remarks>Effect on the host: contained (in-process samples on loopback ports, a headless browser, temporary folders,
/// and the
/// browser's in-page clipboard stand-in <see cref="PageClipboard"/>, so the person's clipboard stays untouched). The
/// file browser
/// starts in the person's documents folder and only lists it; the tests type their temporary folder.</remarks>
[Category("Slow")] // Slow by design: a browser and in-process samples.
public sealed class LayoutTransferTests : JourneyTest
{
    #region Helpers

    /// <summary>Replaces the browser clipboard before the first page loads.</summary>
    /// <returns>A task.</returns>
    [Before(Test)]
    public Task UseThePageClipboardAsync() => PageClipboard.InstallAsync(Context);

    /// <summary>Arranges three widgets with colours and width shares: closes D, sets counter A to 7 with colour 3 and
    /// clock B to colour 5,
    /// gives A 60 % of the pair A and B, and detaches counter C (100) without a window.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>A task.</returns>
    private static async Task _ArrangeAsync(UiSample sample)
    {
        using (JsonDocument closed = await sample.PostCommandAsync("widget.close", "{\"widget\":4}", "confirm=true"))
        {
            RunningSample.ThrowUnlessOk(closed);
        }

        _ = await Shells.RunAsync(sample, "widget.setState", "{\"widget\":1,\"state\":{\"value\":7}}");
        _ = await Shells.RunAsync(sample, "widget.setColor", "{\"widget\":1,\"color\":3}");
        _ = await Shells.RunAsync(sample, "widget.setColor", "{\"widget\":2,\"color\":5}");
        _ = await Shells.RunAsync(sample, "dashboard.resize", "{\"left\":1,\"right\":2,\"leftShare\":0.6}");
        _ = await Shells.RunAsync(sample, "widget.detach", "{\"widget\":3}");
    }

    /// <summary>The document of <c>dashboard.export</c> over REST.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The document text.</returns>
    private static async Task<string> _ExportAsync(UiSample sample)
    {
        using JsonDocument result = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.export"));
        return result.RootElement.GetProperty("document").GetString()!; // An export without a path always answers the document.
    }

    /// <summary>A document of the sample with the given widget entries, built from its own export (so the application
    /// matches).</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="widgets">The entries as a JSON array text.</param>
    /// <returns>The document text.</returns>
    private static async Task<string> _DocumentAsync(UiSample sample, string widgets)
    {
        JsonNode document = JsonNode.Parse(await _ExportAsync(sample))!; // The export is a JSON object.
        document["widgets"] = JsonNode.Parse(widgets)!.AsArray(); // The argument is a JSON array.
        return document.ToJsonString();
    }

    /// <summary>The widgets of <c>dashboard.read</c>: id, type, share, colour, placement, and state, in column
    /// order.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>One line per widget, comparable as text.</returns>
    private static async Task<string[]> _ReadAsync(UiSample sample)
    {
        using JsonDocument read = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.read"));
        return [.. read.RootElement.GetProperty("widgets").EnumerateArray().Select(static item => _Line(item))];
    }

    /// <summary>One widget of <c>dashboard.read</c> as one line: id, type, share, colour, placement, and
    /// state.</summary>
    /// <param name="item">The widget.</param>
    /// <returns>The line.</returns>
    private static string _Line(JsonElement item)
    {
        long id = item.GetProperty("widget").GetInt64();
        string? type = item.GetProperty("type").GetString();
        double share = item.GetProperty("widthShare").GetDouble();
        string color = item.GetProperty("color").GetRawText();
        string? placement = item.GetProperty("placement").GetString();
        string state = item.GetProperty("state").GetRawText();
        return Invariant($"{id} {type} {share:R} {color} {placement} {state}");
    }

    /// <summary>The widgets of a layout without their ids: type, share, colour, and state, as an import keeps
    /// them.</summary>
    /// <param name="lines">The lines of <see cref="_ReadAsync"/>.</param>
    /// <returns>The lines without the id and the placement.</returns>
    private static string[] _WithoutIds(string[] lines) =>
        [.. lines.Select(static line => line.Split(' ', 6)).Select(static parts => string.Join(' ', parts[1], parts[2],
            parts[3], parts[5]))];

    /// <summary>Opens the dashboard menu and clicks one of its entries.</summary>
    /// <param name="page">The page.</param>
    /// <param name="entry">The <c>data-test</c> of the entry.</param>
    /// <returns>A task.</returns>
    private static async Task _MenuAsync(IPage page, string entry)
    {
        await page.Locator("[data-tool=dash-menu]").ClickAsync();
        await page.Locator(Invariant($"[data-test={entry}]")).ClickAsync();
    }

    /// <summary>Pastes the clipboard stand-in's text through the menu's Paste layout.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private static async Task _PasteAsync(IPage page)
    {
        await page.Locator("[data-tool=dash-menu]").ClickAsync();
        await page.Locator("[data-test=dash-paste-layout] [data-test=paste][data-paste-ready=true]").ClickAsync();
    }

    /// <summary>Opens the dashboard menu and waits until its entries render, so a check of an entry that may be missing
    /// reads the
    /// open menu, not one that is still opening.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private static async Task _OpenMenuAsync(IPage page)
    {
        await page.Locator("[data-tool=dash-menu]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-test=dash-export-file]")).ToBeVisibleAsync();
    }

    /// <summary>Closes the dashboard menu when it is open (its tool toggles it) and waits until the tool shows it
    /// closed.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task.</returns>
    private static async Task _CloseMenuAsync(IPage page)
    {
        ILocator menu = page.Locator("[data-tool=dash-menu]");
        if (await menu.GetAttributeAsync("aria-pressed") == "true")
        {
            await menu.ClickAsync();
        }

        await Assertions.Expect(menu).ToHaveAttributeAsync("aria-pressed", "false");
    }

    /// <summary>Chooses a file to save in the open file browser: types the folder, then the name, then Save.</summary>
    /// <param name="page">The page.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="name">The file name.</param>
    /// <returns>A task.</returns>
    private static async Task _SaveAsAsync(IPage page, string folder, string name)
    {
        ILocator browser = page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-loading]")).ToHaveCountAsync(0);
        await browser.Locator("[data-test=file-path]").FillAsync(folder);
        await browser.Locator("[data-test=file-path]").PressAsync("Enter");
        await browser.Locator("[data-test=file-name]").FillAsync(name);
        await browser.Locator("[data-test=file-choose]").ClickAsync();
    }

    /// <summary>Chooses a file to open in the open file browser: types its path, then Open.</summary>
    /// <param name="page">The page.</param>
    /// <param name="path">The file.</param>
    /// <returns>A task.</returns>
    private static async Task _OpenFileAsync(IPage page, string path)
    {
        ILocator browser = page.Locator("[data-test=file-browser]");
        await Assertions.Expect(browser).ToBeVisibleAsync();
        await Assertions.Expect(browser.Locator("[data-test=file-loading]")).ToHaveCountAsync(0);
        await browser.Locator("[data-test=file-path]").FillAsync(path);
        await browser.Locator("[data-test=file-path]").PressAsync("Enter");
        await Assertions.Expect(browser.Locator(Invariant($"[data-file='{Path.GetFileName(path)}']"))).ToHaveAttributeAsync("aria-selected", "true");
        await browser.Locator("[data-test=file-choose]").ClickAsync();
    }

    /// <summary>Waits for the import confirmation, reads its statement, and confirms.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The statement.</returns>
    private static async Task<string> _ConfirmImportAsync(IPage page)
    {
        ILocator popup = page.Locator("[data-test=confirm-popup]");
        string statement = await popup.Locator(".ni-reading").InnerTextAsync();
        await popup.Locator("[data-test=confirm-ok]").ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        return statement;
    }

    /// <summary>Connects an MCP client to <c>/mcp</c> of the sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The client; the caller disposes it.</returns>
    private static async Task<McpClient> _ConnectAsync(UiSample sample)
    {
        Dictionary<string, string> headers = new(StringComparer.Ordinal);
        if (sample.Token is { } token)
        {
            headers["Authorization"] = "Bearer " + token;
        }

        HttpClientTransport transport = new(new HttpClientTransportOptions
        {
            Endpoint = new Uri(sample.Root, "mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            Name = "layout-test",
            AdditionalHeaders = headers,
        });
        return await McpClient.CreateAsync(transport, new McpClientOptions { ClientInfo = new Implementation { Name =
            "layout-test", Version = "1.0" } });
    }

    /// <summary>The document of <c>dashboard.export</c> over MCP (<c>run_command</c>).</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The document text.</returns>
    private static async Task<string> _ExportOverMcpAsync(UiSample sample)
    {
        await using McpClient client = await _ConnectAsync(sample);
        CallToolResult result = await client.CallToolAsync("run_command", new Dictionary<string, object?>
        {
            ["name"] = "dashboard.export",
            ["parameters"] = JsonDocument.Parse("{}").RootElement.Clone(),
        });
        string json = result.StructuredContent?.GetRawText() ?? throw new InvalidOperationException("The tool result has no structured content.");
        using JsonDocument answer = JsonDocument.Parse(json);
        JsonElement root = answer.RootElement;
        JsonElement document = root.TryGetProperty("result", out JsonElement inner)
            ? inner.GetProperty("document")
            : root.GetProperty("document");
        return document.GetString()!; // An export without a path always answers the document.
    }

    /// <summary>The document of <c>dashboard.export</c> from the command line
    /// (<c>sample run dashboard.export --json</c>), run in this
    /// process on the sample's settings folder, so it attaches to the in-process sample like a verb process.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The document text.</returns>
    /// <remarks>Sync: NetworkInspector.BaseApp.Tests/Helpers/InProcessVerb.cs (the same composition).</remarks>
    private static async Task<string> _ExportOverCommandLineAsync(UiSample sample)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(["run", "dashboard.export", "--json", "--settings-path", sample.SettingsPath],
            SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        builder.Core.ApplicationInventory = static () => typeof(SampleApplication).Assembly.GetManifestResourceStream(
            LicenseInventory.ResourceName);
        BaseApp app = builder.Build();
        StringWriter output = new();
        StringWriter error = new();
        HostSeams seams = new(output, error, TextReader.Null, new NoBrowser(), TimeProvider.System, OwnsProcess: false,
            PortOverride: 0,
            IPAddress.Loopback, Started: null);
        int exit = await app.RunAsync(seams, CancellationToken.None);
        if (exit != 0)
        {
            throw new InvalidOperationException(Invariant($"run dashboard.export exited {exit}: {error}"));
        }

        using JsonDocument answer = JsonDocument.Parse(output.ToString());
        return answer.RootElement.GetProperty("document").GetString()!; // An export without a path always answers the document.
    }

    /// <summary>A browser launcher that opens nothing: a verb never opens a browser, and a test must not.</summary>
    private sealed class NoBrowser : IBrowserLauncher
    {
        /// <inheritdoc/>
        public bool TryOpen(Uri address, [NotNullWhen(false)] out string? problem)
        {
            problem = "The tests open no browser.";
            return false;
        }
    }

    #endregion

    #region Cards

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-EXPORT")]
    public async Task FileClipboardAndCommandsGiveOneDocumentAndAFailedWriteLeavesNoFile()
    {
        string folder = TestRunTemp.CreateFolder("ni-layout-").FullName;
        string outside = TestRunTemp.CreateFolder("ni-layout-outside-").FullName;
        try
        {
            await using UiSample sample = await Shells.StartAcceptedAsync("--set", "access.restrictAgentFiles=true",
                "--set", "access.agentWriteFolders=" + JsonSerializer.Serialize(new[] { folder }), "--set", "ui.layoutImportSize=16KiB");
            await _ArrangeAsync(sample);
            await Page.SetViewportSizeAsync(1280, 900);
            await DashboardJourneys.OpenAsync(Page, sample);

            // Export to file: the file browser saves team.layout.json, and the toast names the file.
            await _MenuAsync(Page, "dash-export-file");
            await _SaveAsAsync(Page, folder, "team.layout.json");
            await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("team.layout.json");
            string file = await File.ReadAllTextAsync(Path.Combine(folder, "team.layout.json"));

            // Copy layout: the same text on the clipboard stand-in.
            await PageClipboard.WriteAsync(Page, string.Empty);
            await _MenuAsync(Page, "dash-copy-layout");
            string copied = await PageClipboard.WaitForTextAsync(Page);

            // The same text by command on REST, MCP, and the command line.
            string rest = await _ExportAsync(sample);
            string mcp = await _ExportOverMcpAsync(sample);
            string cli = await _ExportOverCommandLineAsync(sample);

            // A write the folder refuses (a folder of that name is in the way) shows the reason and leaves no file.
            string taken = Directory.CreateDirectory(Path.Combine(folder, "taken.layout.json")).FullName;
            await _MenuAsync(Page, "dash-export-file");
            await _SaveAsAsync(Page, folder, "taken.layout.json");
            await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("cannot be written");
            bool takenIsFile = File.Exists(taken);
            string[] leftovers = Directory.GetFiles(folder, "*.tmp");

            // An agent's path outside its write folders is refused.
            using JsonDocument refused = await sample.PostCommandAsync("dashboard.export", JsonSerializer.Serialize(new { path = Path
                .Combine(outside, "x.json") }));

            // An export above the import limit says so in the toast and in the answer.
            _ = await Shells.RunAsync(sample, "widget.setState", "{\"widget\":1,\"state\":{\"value\":7,\"name\":\"" + new string('n', 17_000) + "\"}}");
            await _MenuAsync(Page, "dash-export-file");
            await _SaveAsAsync(Page, folder, "large.layout.json");
            await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("ui.layoutImportSize");
            using JsonDocument large = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.export"));

            using JsonDocument document = JsonDocument.Parse(file);
            JsonElement root = document.RootElement;
            JsonElement[] widgets = [.. root.GetProperty("widgets").EnumerateArray()];
            await Assert.That(copied).IsEqualTo(file);
            await Assert.That(rest).IsEqualTo(file);
            await Assert.That(mcp).IsEqualTo(file);
            await Assert.That(cli).IsEqualTo(file);
            await Assert.That(root.GetProperty("formatVersion").GetInt32()).IsEqualTo(1);
            await Assert.That(root.GetProperty("application").GetProperty("name").GetString()).IsEqualTo(SampleApplication
                .CreateIdentity().Name);
            await Assert.That(root.GetProperty("application").GetProperty("version").GetString()).IsEqualTo(SampleApplication
                .CreateIdentity().Version);
            await Assert.That(widgets.Select(static widget => widget.GetProperty("type").GetString() ?? string.Empty))
                .IsEquivalentTo(["sample.counter", "sample.clock", "sample.counter"], CollectionOrdering.Matching);
            await Assert.That(widgets.All(static widget => widget.GetProperty("plugin").ValueKind == JsonValueKind.Null))
                .IsTrue();
            await Assert.That(Math.Abs(widgets[0].GetProperty("share").GetDouble() - 1.32)).IsLessThan(1e-9);
            await Assert.That(widgets[0].GetProperty("color").GetInt32()).IsEqualTo(3);
            await Assert.That(widgets[1].GetProperty("color").GetInt32()).IsEqualTo(5);
            await Assert.That(widgets[0].GetProperty("state").GetProperty("value").GetInt64()).IsEqualTo(7);
            await Assert.That(widgets[2].GetProperty("state").GetProperty("value").GetInt64()).IsEqualTo(100).Because("a detached widget exports like the others");
            await Assert.That(file).DoesNotContain(sample.SettingsPath.Replace("\\", "\\\\", StringComparison.Ordinal));
            await Assert.That(takenIsFile).IsFalse();
            await Assert.That(leftovers).IsEmpty();
            await Assert.That(File.Exists(Path.Combine(outside, "x.json"))).IsFalse();
            await Assert.That(refused.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("NotAllowed");
            await Assert.That(large.RootElement.GetProperty("aboveImportLimit").GetBoolean()).IsTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-IMPORT")]
    public async Task ASecondSampleImportsFromFileAndClipboardInEveryWindowAndKeepsItAfterARestart()
    {
        string folder = TestRunTemp.CreateFolder("ni-layout-import-").FullName;
        try
        {
            string document;
            string[] exported;
            await using (UiSample first = await Shells.StartAcceptedAsync())
            {
                await _ArrangeAsync(first);
                document = await _ExportAsync(first);
                exported = _WithoutIds(await _ReadAsync(first));
            }

            string file = Path.Combine(folder, "team.layout.json");
            await File.WriteAllTextAsync(file, document);
            await using UiSample second = await Shells.StartAcceptedAsync();
            string[] before = await _ReadAsync(second);

            // Without confirm an agent previews: the dry run answers what would change and changes nothing.
            using JsonDocument preview = await second.PostCommandAsync("dashboard.import", JsonSerializer.Serialize(new { path =
                file }), "dryRun=true");
            string[] afterPreview = await _ReadAsync(second);

            // From the file in one window; a second window follows.
            await Page.SetViewportSizeAsync(1280, 900);
            await DashboardJourneys.OpenAsync(Page, second);
            IPage other = await Context.NewPageAsync();
            await other.SetViewportSizeAsync(1280, 900);
            await DashboardJourneys.OpenAsync(other, second);
            await _MenuAsync(Page, "dash-import-file");
            await _OpenFileAsync(Page, file);
            string fromFile = await _ConfirmImportAsync(Page);
            await Assertions.Expect(Page.Locator("#ni-toast")).ToContainTextAsync("Layout imported");
            string[] afterFile = await _ReadAsync(second);
            long[] ids = [.. afterFile.Select(static line => long.Parse(line.Split(' ')[0], CultureInfo
                .InvariantCulture))];
            await DashboardJourneys.ExpectColumnsAsync(Page, ids);
            await DashboardJourneys.ExpectColumnsAsync(other, ids);

            // A second run from the clipboard.
            using (JsonDocument reset = await second.PostCommandAsync("dashboard.reset", "{}", "confirm=true"))
            {
                RunningSample.ThrowUnlessOk(reset);
            }

            await PageClipboard.WriteAsync(Page, document);
            await _PasteAsync(Page);
            string fromClipboard = await _ConfirmImportAsync(Page);
            string[] afterClipboard = await _ReadAsync(second);

            // An agent with confirm: the same, and the Warnings in the answer.
            using JsonDocument byAgent = await second.PostCommandAsync("dashboard.import", JsonSerializer.Serialize(new { text =
                document }), "confirm=true");
            string[] afterAgent = await _ReadAsync(second);

            // After a restart the imported layout is still there.
            await using UiSample again = await second.RestartAsync();
            string[] afterRestart = await _ReadAsync(again);

            JsonElement previewResult = preview.RootElement.GetProperty("result");
            await Assert.That(previewResult.GetProperty("goes").GetInt32()).IsEqualTo(4);
            await Assert.That(previewResult.GetProperty("comes").GetInt32()).IsEqualTo(3);
            await Assert.That(afterPreview).IsEquivalentTo(before, CollectionOrdering.Matching);
            await Assert.That(fromFile).IsEqualTo("4 widgets go, 3 come.");
            await Assert.That(_WithoutIds(afterFile)).IsEquivalentTo(exported, CollectionOrdering.Matching);
            await Assert.That(fromClipboard).IsEqualTo("4 widgets go, 3 come.");
            await Assert.That(_WithoutIds(afterClipboard)).IsEquivalentTo(exported, CollectionOrdering.Matching);
            await Assert.That(byAgent.RootElement.GetProperty("result").GetProperty("warnings").GetArrayLength()).IsEqualTo(0);
            await Assert.That(_WithoutIds(afterAgent)).IsEquivalentTo(exported, CollectionOrdering.Matching);
            await Assert.That(afterRestart).IsEquivalentTo(afterAgent, CollectionOrdering.Matching);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-IMPORT-UNDO")]
    public async Task UndoBringsBackEveryWindowAndIsGoneAfterTheNextChange()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        _ = await Shells.RunAsync(sample, "widget.setState", "{\"widget\":1,\"state\":{\"value\":9}}");
        _ = await Shells.RunAsync(sample, "widget.setColor", "{\"widget\":1,\"color\":2}");
        await Page.SetViewportSizeAsync(1920, 1080);
        await DashboardJourneys.OpenAsync(Page, sample);
        IPage window = await Context.RunAndWaitForPageAsync(() =>
            DashboardJourneys.Frame(Page, DashboardJourneys.D).Locator("[data-test=widget-detach]").ClickAsync());
        ILocator detached = window.Locator(".ni-detached[data-interactive='true']");
        await Assertions.Expect(detached).ToHaveAttributeAsync("data-mode", "shown");
        string[] before = await _ReadAsync(sample);
        string two = await _DocumentAsync(sample, "[{\"type\":\"sample.clock\",\"plugin\":null,\"share\":1},{\"type\":\"sample.clock\",\"plugin\":null,\"share\":1}]");

        // Import two widgets: the detached window's widget is gone, and Undo is offered.
        await PageClipboard.WriteAsync(Page, two);
        await _PasteAsync(Page);
        _ = await _ConfirmImportAsync(Page);
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(2);
        await Assertions.Expect(detached).ToHaveAttributeAsync("data-mode", "gone");
        await _OpenMenuAsync(Page);
        bool offered = await Page.Locator("[data-test=dash-import-undo]").IsVisibleAsync();

        // Undo brings back the four widgets with their order, shares, colours, and states in every window.
        await Page.Locator("[data-test=dash-import-undo]").ClickAsync();
        await DashboardJourneys.ExpectColumnsAsync(Page, DashboardJourneys.A, DashboardJourneys.B, DashboardJourneys.C,
            DashboardJourneys.D);
        await Assertions.Expect(detached).ToHaveAttributeAsync("data-mode", "shown");
        string[] undone = await _ReadAsync(sample);

        // A second import, then a move: Undo is gone in the menu and by command.
        await _PasteAsync(Page);
        _ = await _ConfirmImportAsync(Page);
        await Assertions.Expect(Page.Locator(".ni-dash-cols > .ni-widget")).ToHaveCountAsync(2);
        long first = long.Parse((await _ReadAsync(sample))[0].Split(' ')[0], CultureInfo.InvariantCulture);
        _ = await Shells.RunAsync(sample, "dashboard.move", Invariant($"{{\"widget\":{first},\"index\":1}}"));
        await _OpenMenuAsync(Page);
        int offeredAfterMove = await Page.Locator("[data-test=dash-import-undo]").CountAsync();
        await _CloseMenuAsync(Page);
        using JsonDocument nothing = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.importUndo"));
        string[] moved = await _ReadAsync(sample);

        // Before a change the command undoes the import like the button.
        await _PasteAsync(Page);
        _ = await _ConfirmImportAsync(Page);
        using JsonDocument byCommand = JsonDocument.Parse(await Shells.RunAsync(sample, "dashboard.importUndo"));
        string[] afterCommand = await _ReadAsync(sample);

        await Assert.That(offered).IsTrue();
        await Assert.That(undone).IsEquivalentTo(before, CollectionOrdering.Matching);
        await Assert.That(offeredAfterMove).IsEqualTo(0);
        await Assert.That(nothing.RootElement.GetProperty("undone").GetBoolean()).IsFalse();
        await Assert.That(nothing.RootElement.GetProperty("note").GetString()).IsEqualTo("There is no import to undo.");
        await Assert.That(byCommand.RootElement.GetProperty("undone").GetBoolean()).IsTrue();
        await Assert.That(afterCommand).IsEquivalentTo(moved, CollectionOrdering.Matching);
    }

    [Test, Property("Card", "TEST-WIDGET-LAYOUT-IMPORT-REFUSED")]
    public async Task AnEmptyRefusedOrOversizedClipboardIsRefusedWithItsReasonAndChangesNothing()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync("--set", "ui.clipboardReadSize=1KiB");
        await Page.SetViewportSizeAsync(1280, 900);
        await DashboardJourneys.OpenAsync(Page, sample);
        string[] before = await _ReadAsync(sample);
        ILocator toast = Page.Locator("#ni-toast");
        ILocator problem = Page.Locator("[data-test=dash-paste-layout] [data-test=paste-problem]");

        // An empty clipboard is no layout.
        await PageClipboard.WriteAsync(Page, string.Empty);
        await _PasteAsync(Page);
        await Assertions.Expect(toast).ToHaveTextAsync("The clipboard holds no text.");
        int confirmations = await Page.Locator("[data-test=confirm-popup]").CountAsync();
        await _CloseMenuAsync(Page);

        // A clipboard text above ui.clipboardReadSize is refused before it is read.
        await PageClipboard.WriteAsync(Page, new string('a', 1025));
        await _PasteAsync(Page);
        await Assertions.Expect(problem).ToContainTextAsync("ui.clipboardReadSize");
        await _CloseMenuAsync(Page);

        // A clipboard the browser refuses to read.
        _ = await Page.EvaluateAsync("""
            () => {
              const refusing = Object.freeze({ writeText: async () => {}, readText: () => Promise.reject(new Error('denied')) });
              Object.defineProperty(Navigator.prototype, 'clipboard', { get: () => refusing, configurable: true });
            }
            """);
        await _PasteAsync(Page);
        await Assertions.Expect(problem).ToHaveTextAsync("The browser refused to read the clipboard.");
        string[] after = await _ReadAsync(sample);

        await Assert.That(confirmations).IsEqualTo(0);
        await Assert.That(after).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    #endregion

    #region Code tests

    [Test]
    public async Task CancelledChoicesARefusedTextAndACancelledConfirmationChangeNothingAndWarningsAreCounted()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await DashboardJourneys.OpenAsync(Page, sample);
        string[] before = await _ReadAsync(sample);
        ILocator browser = Page.Locator("[data-test=file-browser]");
        ILocator toast = Page.Locator("#ni-toast");

        // A cancelled file browser (export and import) runs no command.
        await _MenuAsync(Page, "dash-export-file");
        await browser.Locator("[data-test=file-cancel]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);
        await _MenuAsync(Page, "dash-import-file");
        await browser.Locator("[data-test=file-cancel]").ClickAsync();
        await Assertions.Expect(browser).ToHaveCountAsync(0);

        // A text that is no layout is refused before any question.
        await PageClipboard.WriteAsync(Page, "hello");
        await _PasteAsync(Page);
        await Assertions.Expect(toast).ToContainTextAsync("The layout is not valid JSON");
        int questions = await Page.Locator("[data-test=confirm-popup]").CountAsync();

        // A cancelled confirmation imports nothing.
        string missing = await _DocumentAsync(sample, "[{\"type\":\"sample.clock\",\"plugin\":null,\"share\":1},"
            + "{\"type\":\"other.missing\",\"plugin\":\"Colleague.Plugin\",\"share\":1}]");
        await PageClipboard.WriteAsync(Page, missing);
        await _PasteAsync(Page);
        ILocator popup = Page.Locator("[data-test=confirm-popup]");
        string question = await popup.Locator(".ni-reading").InnerTextAsync();

        // Undo import takes it back: the question must not tell assistive technology that it cannot be undone.
        string? describedBy = await popup.Locator("[data-test=confirm-ok]").GetAttributeAsync("aria-describedby");
        await popup.Locator("[data-test=confirm-cancel]").ClickAsync();
        await Assertions.Expect(popup).ToHaveCountAsync(0);
        string[] afterCancel = await _ReadAsync(sample);

        // Confirmed, the widget of the missing plugin is kept hidden and its Warning is counted in the toast.
        await _PasteAsync(Page);
        _ = await _ConfirmImportAsync(Page);
        await Assertions.Expect(toast).ToHaveTextAsync("Layout imported; 1 Warning on the Messages page.");
        IReadOnlyList<ListedMessage> messages = await Shells.MessagesAsync(sample);

        await Assert.That(questions).IsEqualTo(0);
        await Assert.That(question).IsEqualTo("4 widgets go, 1 comes, 1 cannot be shown.");
        await Assert.That(describedBy).IsNull();
        await Assert.That(afterCancel).IsEquivalentTo(before, CollectionOrdering.Matching);
        await Assert.That(messages.Any(static message => message.Text.Contains("other.missing of plugin Colleague.Plugin", StringComparison.Ordinal)))
            .IsTrue();
    }

    [Test]
    public async Task ACopyTheBrowserRefusesSaysSo()
    {
        await using UiSample sample = await Shells.StartAcceptedAsync();
        await Page.SetViewportSizeAsync(1280, 900);
        await DashboardJourneys.OpenAsync(Page, sample);
        _ = await Page.EvaluateAsync("""
            () => {
              const refusing = Object.freeze({ writeText: () => Promise.reject(new Error('denied')), readText: async () => '' });
              Object.defineProperty(Navigator.prototype, 'clipboard', { get: () => refusing, configurable: true });
            }
            """);

        await _MenuAsync(Page, "dash-copy-layout");

        await Assertions.Expect(Page.Locator("#ni-toast")).ToHaveTextAsync("The browser refused to write the clipboard.");
    }

    [Test, Property("Card", "TEST-WIDGET-NO-MENU")]
    public async Task DisabledLayoutPersistenceOmitsMenuAtDesktopAndPhoneWhileKeepingLiveWidgets()
    {
        string folder = TestRunTemp.CreateFolder("ni-no-menu-").FullName;
        string[] omittedCommands =
        [
            "dashboard.export",
            "dashboard.import",
            "dashboard.importUndo",
            "dashboard.restoreKept",
            "dashboard.reset",
        ];

        try
        {
            // Seed a pre-existing orphan ui.layoutImportSize entry in application/ui.json.
            string appSettings = Directory.CreateDirectory(Path.Combine(folder, "application")).FullName;
            await File.WriteAllTextAsync(Path.Combine(appSettings, "ui.json"),
                "{\"ui.layoutImportSize\":\"2MiB\"}\n");

            await using UiSample sample = await UiSample.StartInAsync(folder,
                static builder => builder.Widgets.DisableLayoutPersistence());
            await sample.AcceptLicensesAsync();

            // Pre-existing orphan ui.layoutImportSize emits zero warnings.
            IReadOnlyList<ListedMessage> startMessages = await Shells.MessagesAsync(sample);
            await Assert.That(startMessages.Any(static msg =>
                msg.Text.Contains("ui.layoutImportSize", StringComparison.Ordinal))).IsFalse();

            // Desktop width (1440 x 900): Add widget and chooser show, dashboard menu is absent.
            await Page.SetViewportSizeAsync(1440, 900);
            await DashboardJourneys.OpenAsync(Page, sample);
            await Assertions.Expect(Page.Locator("[data-tool=dash-add]")).ToBeVisibleAsync();
            await Assertions.Expect(Page.Locator("[data-test=dash-chooser]")).ToBeVisibleAsync();
            await Assertions.Expect(Page.Locator("[data-tool=dash-menu]")).ToHaveCountAsync(0);
            await Assertions.Expect(Page.Locator("[data-popover=dash-menu]")).ToHaveCountAsync(0);

            // Live widget use: add counter, move, resize divider, color, detach and return, close.
            await Page.Locator("[data-tool=dash-add]").ClickAsync();
            await Page.Locator("[data-popover=dash-add] [data-type='sample.counter']").ClickAsync();
            await Page.Locator("[data-test=counter-start-ok]").ClickAsync();
            await Assertions.Expect(Page.Locator("[data-test=counter-start-popup]")).ToHaveCountAsync(0);
            await Assertions.Expect(Page.Locator("[data-test=dash-chooser]")).ToContainTextAsync("/5");
            string[] afterAdd = await _ReadAsync(sample);
            long addedId = long.Parse(afterAdd[^1].Split(' ')[0], CultureInfo.InvariantCulture);

            _ = await Shells.RunAsync(sample, "dashboard.move", Invariant($"{{\"widget\":{addedId},\"index\":0}}"));
            await DashboardJourneys.ExpectColumnsAsync(Page, addedId, DashboardJourneys.A, DashboardJourneys.B,
                DashboardJourneys.C);

            ILocator divider = Page.Locator(Invariant($".ni-divider[data-left='{addedId}']"));
            await divider.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowRight");

            await DashboardJourneys.Frame(Page, addedId).Locator("[data-test=widget-color]").ClickAsync();
            await Page.Locator(Invariant($"[data-popover='widget-color-{addedId}'] [data-color='3']")).ClickAsync();

            IPage detachedWindow = await Context.RunAndWaitForPageAsync(() =>
                DashboardJourneys.Frame(Page, addedId).Locator("[data-test=widget-detach]").ClickAsync());
            await Assertions.Expect(detachedWindow.Locator(".ni-detached[data-interactive='true']"))
                .ToHaveAttributeAsync("data-mode", "shown");
            await detachedWindow.CloseAsync();
            await Assertions.Expect(DashboardJourneys.Frame(Page, addedId)).ToBeVisibleAsync();

            using (JsonDocument closed = await sample.PostCommandAsync("widget.close",
                Invariant($"{{\"widget\":{addedId}}}"), "confirm=true"))
            {
                RunningSample.ThrowUnlessOk(closed);
            }
            await Assertions.Expect(Page.Locator("[data-test=dash-chooser]")).ToContainTextAsync("/4");

            // Phone width (390 x 844): dashboard menu remains absent while Add widget and chooser stay available.
            await Page.SetViewportSizeAsync(390, 844);
            await Assertions.Expect(Page.Locator("[data-test=dashboard-page]")).ToHaveAttributeAsync("data-phone", "true");
            await Assertions.Expect(Page.Locator("[data-tool=dash-menu]")).ToHaveCountAsync(0);
            await Assertions.Expect(Page.Locator("[data-popover=dash-menu]")).ToHaveCountAsync(0);
            await Assertions.Expect(Page.Locator("[data-test=dash-chooser]")).ToBeVisibleAsync();

            // app.exit dry run omits Dashboard layout from saved.
            using JsonDocument exit = await sample.PostCommandAsync("app.exit", "{}", "dryRun=true");
            RunningSample.ThrowUnlessOk(exit);
            string[] saved =
            [
                .. exit.RootElement.GetProperty("result").GetProperty("saved").EnumerateArray()
                    .Select(static item => item.GetString()!),
            ];
            await Assert.That(saved).DoesNotContain("Dashboard layout");

            // REST, OpenAPI, MCP, and CLI omit or refuse all five layout commands with UnknownCommand.
            string searchRest = await Shells.RunAsync(sample, "commands.search", "{\"text\":\"dashboard.\"}");
            string openApi = await sample.Http.GetStringAsync("/api/openapi.json");
            foreach (string omitted in omittedCommands)
            {
                await Assert.That(searchRest).DoesNotContain(omitted);
                await Assert.That(openApi).DoesNotContain(omitted);
                using JsonDocument describe = await sample.PostCommandAsync("commands.describe",
                    JsonSerializer.Serialize(new { name = omitted }));
                await Assert.That(describe.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
                using JsonDocument answer = await sample.PostCommandAsync(omitted, "{}");
                await Assert.That(answer.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
                await Assert.That(answer.RootElement.GetProperty("error").GetProperty("code").GetString())
                    .IsEqualTo("UnknownCommand");
            }

            await using McpClient mcp = await _ConnectAsync(sample);
            CallToolResult mcpCall = await mcp.CallToolAsync("run_command", new Dictionary<string, object?>
            {
                ["name"] = "dashboard.export",
                ["parameters"] = JsonDocument.Parse("{}").RootElement.Clone(),
            });
            string mcpJson = mcpCall.StructuredContent?.GetRawText() ?? string.Empty;
            await Assert.That(mcpJson).Contains("UnknownCommand");

            (int cliExit, string cliOut, string cliErr) = await _RunVerbAsync(
                ["run", "dashboard.export", "--json", "--settings-path", sample.SettingsPath],
                static builder => builder.Widgets.DisableLayoutPersistence());
            await Assert.That(cliExit).IsNotEqualTo(0);
            await Assert.That(cliOut + cliErr).Contains("UnknownCommand");

            // Settings omits ui.layoutImportSize, settings.set refuses it, and --set fails with exit code 2.
            string settingsList = await Shells.RunAsync(sample, "settings.read", "{\"scope\":\"application\"}");
            await Assert.That(settingsList).DoesNotContain("ui.layoutImportSize");
            using JsonDocument setImportSize = await sample.PostCommandAsync("settings.set",
                "{\"scope\":\"application\",\"key\":\"ui.layoutImportSize\",\"value\":\"1MiB\"}");
            await Assert.That(setImportSize.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
            JsonElement setError = setImportSize.RootElement.GetProperty("error");
            await Assert.That(setError.GetProperty("code").GetString()).IsEqualTo("InvalidParameters");
            await Assert.That(setError.GetProperty("parameter").GetString()).IsEqualTo("key");
            await Assert.That(setError.GetProperty("message").GetString()).Contains("ui.layoutImportSize");

            (int setFlagExit, _, _) = await _RunVerbAsync(
                ["run", "app.status", "--settings-path", folder, "--set", "ui.layoutImportSize=1MiB"],
                static builder => builder.Widgets.DisableLayoutPersistence());
            await Assert.That(setFlagExit).IsEqualTo(2);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Runs one in-process CLI verb against a configured sample application.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <param name="configure">Optional extra builder configuration.</param>
    /// <returns>Exit code, standard output, and standard error.</returns>
    private static async Task<(int Exit, string Output, string Error)> _RunVerbAsync(string[] args,
        Action<BaseApplicationBuilder>? configure)
    {
        BaseApplicationBuilder builder = BaseApplication.CreateBuilder(args, SampleApplication.CreateIdentity());
        SampleApplication.Configure(builder);
        configure?.Invoke(builder);
        builder.Core.ApplicationInventory = static () => typeof(SampleApplication).Assembly.GetManifestResourceStream(
            LicenseInventory.ResourceName);
        BaseApp app = builder.Build();
        StringWriter output = new();
        StringWriter error = new();
        HostSeams seams = new(output, error, TextReader.Null, new NoBrowser(), TimeProvider.System, OwnsProcess: false,
            PortOverride: 0, IPAddress.Loopback, Started: null);
        int exit = await app.RunAsync(seams, CancellationToken.None);
        return (exit, output.ToString(), error.ToString());
    }

    #endregion
}
