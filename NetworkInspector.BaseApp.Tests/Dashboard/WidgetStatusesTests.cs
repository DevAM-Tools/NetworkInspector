// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Dashboard;

/// <summary>The values of a status line and the state words of the agent surface and the window.</summary>
public sealed class WidgetStatusValueTests
{
    [Test]
    public async Task NullTextAndNullPartsAreRefused()
    {
        await Assert.That(() => new WidgetStatusPart(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => new WidgetStatus(StatusState.Idle, null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments(null, "", "")]
    [Arguments("idle", "", "idle")]
    [Arguments(null, "a|b", "a · b")]
    [Arguments("busy", "counting|3 of 10", "busy · counting · 3 of 10")]
    public async Task TextJoinsTheWordAndTheParts(string? word, string parts, string expected)
    {
        WidgetStatusPart[] items = parts.Length == 0
            ? []
            : [.. parts.Split('|').Select(static text => new WidgetStatusPart(text))];

        await Assert.That(new WidgetStatus(StatusState.Idle, items).ToText(word)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(StatusState.None, "none")]
    [Arguments(StatusState.Idle, "idle")]
    [Arguments(StatusState.Busy, "busy")]
    [Arguments(StatusState.Live, "live")]
    [Arguments(StatusState.Ok, "ok")]
    [Arguments(StatusState.Warning, "warning")]
    [Arguments(StatusState.Error, "error")]
    public async Task StateWordsRoundTrip(StatusState state, string word)
    {
        bool parsed = WidgetStatuses.TryParseState(word, out StatusState back);

        await Assert.That(WidgetStatuses.StateWord(state)).IsEqualTo(word);
        await Assert.That(parsed).IsTrue();
        await Assert.That(back).IsEqualTo(state);
        await Assert.That(WidgetStatusItem.States).Contains(word);
    }

    [Test]
    [Arguments("running")]
    [Arguments("Busy")]
    [Arguments(null)]
    public async Task UnknownStateWordIsRefused(string? word) => await Assert.That(WidgetStatuses.TryParseState(word,
        out _)).IsFalse();

    [Test]
    public async Task WindowWordsComeFromTheTexts()
    {
        BaseTexts english = new();
        string[] words = [.. Enum.GetValues<StatusState>().Select(state => WidgetStatusLine.StateWord(english, state))];

        await Assert.That(words).IsEquivalentTo(["", "idle", "busy", "live", "ok", "warning", "error"], CollectionOrdering.Matching);
        await Assert.That(() => WidgetStatusLine.StateWord(null!, StatusState.Idle)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task SetBeforeTheRunIsRefusedWithASentence()
    {
        WidgetStatuses statuses = new(new WebRegistrations());

        bool set = statuses.TrySet(new WidgetId(1), new WidgetStatus(StatusState.Idle, []), out string? problem);

        await Assert.That(set).IsFalse();
        await Assert.That(problem).IsEqualTo("The application has not started: no widget shows yet.");
        await Assert.That(() => statuses.TrySet(new WidgetId(1), null!, out _)).Throws<ArgumentNullException>();
    }
}

/// <summary>The application's by-id set of a running sample: it reaches the board and <c>dashboard.read</c>, and
/// refuses a widget that
/// does not exist, a type that is not loaded, and a type without a status line; the route of <c>widget.setStatus</c>
/// answers the same
/// refusals as error codes.</summary>
[Category("Slow")] // Slow by design: a whole application in process.
public sealed class WidgetStatusesTests
{
    [Test]
    public async Task SetReachesTheBoardAndTheReadAndRefusesWhatCannotShowALine()
    {
        TestPluginCopy plugins = RunningSample.CopyTestPlugins("AgentTestPlugin");
        await using InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", plugins.Set);
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        WidgetStatuses statuses = sample.App.Services.GetRequiredService<WidgetStatuses>();
        IWidgetStatusRoute route = statuses;
        long none = await _UntilCreatedAsync(sample, "testplugins.nostatus");
        WidgetStatus busy = new(StatusState.Busy, [new WidgetStatusPart("counting"), new WidgetStatusPart("3 of 10", "Steps")]);

        bool set = statuses.TrySet(new WidgetId(1), busy, out string? setProblem);
        WidgetStatus? stored = web.WidgetStatus.Read(new WidgetId(1));
        (int status, JsonDocument body) = await sample.PostCommandAsync("dashboard.read", "{}");
        JsonElement read = body.RootElement.GetProperty("result").GetProperty("widgets")[0].GetProperty("status");
        JsonElement readParts = read.GetProperty("parts");
        string readText = string.Join('|', read.GetProperty("state").GetString(), readParts[0].GetProperty("text").GetString(),
            readParts[1].GetProperty("text").GetString(), readParts[1].GetProperty("tooltip").GetString());
        body.Dispose();
        bool unknown = statuses.TrySet(new WidgetId(99), busy, out string? unknownProblem);
        bool noLine = statuses.TrySet(new WidgetId(none), busy, out string? noLineProblem);
        bool routeUnknown = route.TrySet(new WidgetId(99), new WidgetStatusItem("idle", []),
            out CommandError? unknownError);
        bool routeNoLine = route.TrySet(new WidgetId(none), new WidgetStatusItem("idle", []),
            out CommandError? noLineError);
        bool routeWord = route.TrySet(new WidgetId(1), new WidgetStatusItem("running", []), out CommandError? wordError);
        bool routeSet = route.TrySet(new WidgetId(1), new WidgetStatusItem("live", [new WidgetStatusPartItem("12:00:00", "Local time")]),
            out _);
        WidgetStatusItem? routeRead = route.Read(new WidgetId(1));

        await Assert.That(status).IsEqualTo(200);
        await Assert.That(set).IsTrue().Because(setProblem ?? string.Empty);
        await Assert.That(stored).IsSameReferenceAs(busy);
        await Assert.That(readText).IsEqualTo("busy|counting|3 of 10|Steps");
        await Assert.That(unknown).IsFalse();
        await Assert.That(unknownProblem).IsEqualTo("The widget 99 does not exist: it was closed or never created.");
        await Assert.That(noLine).IsFalse();
        await Assert.That(noLineProblem).IsEqualTo(Invariant($"The widget {none} of type testplugins.nostatus has no status line."));
        await Assert.That(routeUnknown).IsFalse();
        await Assert.That(unknownError?.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(routeNoLine).IsFalse();
        await Assert.That(noLineError?.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(routeWord).IsFalse();
        await Assert.That(wordError?.Parameter).IsEqualTo("state");
        await Assert.That(routeSet).IsTrue();
        await Assert.That(routeRead?.State).IsEqualTo("live");
        await Assert.That(routeRead?.Parts.Single()).IsEqualTo(new WidgetStatusPartItem("12:00:00", "Local time"));
    }

    [Test]
    public async Task WidgetOfATypeThatIsNotLoadedIsRefused()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        WidgetStatuses statuses = sample.App.Services.GetRequiredService<WidgetStatuses>();

        // A column kept for a missing plugin, as a layout stored with a plugin that is gone this run restores it.
        DashboardLayout layout = sample.Composition.Dashboard.Value;
        bool swapped = sample.Composition.Dashboard.TrySwap(new DashboardLayout([.. layout.Columns,
            new DashboardColumn(new WidgetId(50), "test.missing", 1.0, WidgetPlacement.Docked, "{}")]));

        bool set = statuses.TrySet(new WidgetId(50), new WidgetStatus(StatusState.Ok, []), out string? problem);

        await Assert.That(swapped).IsTrue();
        await Assert.That(set).IsFalse();
        await Assert.That(problem).IsEqualTo("The widget 50 of type test.missing is not loaded.");
    }

    [Test]
    public async Task CloseThroughTheCommandDropsTheSlotAndALaterSetIsRefused()
    {
        await using InProcessSample sample = await InProcessSample.StartAsync();
        await sample.AcceptLicensesAsync();
        WebRegistrations web = sample.App.Services.GetRequiredService<WebRegistrations>();
        WidgetStatuses statuses = sample.App.Services.GetRequiredService<WidgetStatuses>();
        bool set = statuses.TrySet(new WidgetId(3), new WidgetStatus(StatusState.Busy, [new WidgetStatusPart("counting")]),
            out _);
        bool heldBefore = web.WidgetStatus.Read(new WidgetId(3)) is not null;

        (int status, JsonDocument body) = await sample.PostCommandAsync("widget.close", "{\"widget\":3}", "confirm=true");
        body.Dispose();
        bool heldAfter = web.WidgetStatus.Read(new WidgetId(3)) is not null;
        bool later = statuses.TrySet(new WidgetId(3), new WidgetStatus(StatusState.Idle, []), out string? problem);

        await Assert.That(set).IsTrue();
        await Assert.That(heldBefore).IsTrue();
        await Assert.That(status).IsEqualTo(200);
        await Assert.That(heldAfter).IsFalse();
        await Assert.That(later).IsFalse();
        await Assert.That(problem).IsEqualTo("The widget 3 does not exist: it was closed or never created.");
        await Assert.That(web.WidgetStatus.Read(new WidgetId(3))).IsNull();
    }

    /// <summary>Creates a widget of a plugin's type once the plugins settled; bounded, 20 s.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="type">The type id.</param>
    /// <returns>The widget id.</returns>
    /// <remarks>Polls: the plugins load on their own threads without an event this test can await.</remarks>
    private static async Task<long> _UntilCreatedAsync(InProcessSample sample, string type)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            (int status, JsonDocument body) = await sample.PostCommandAsync("widget.create", Invariant($"{{\"type\":\"{type}\"}}"));
            using (body)
            {
                if (status == 200 && body.RootElement.GetProperty("ok").GetBoolean())
                {
                    return body.RootElement.GetProperty("result").GetProperty("widget").GetInt64();
                }
            }

            await Task.Delay(50);
        }

        throw new TimeoutException(Invariant($"The widget type {type} did not load within 20 s."));
    }
}
