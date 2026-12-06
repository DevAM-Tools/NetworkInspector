// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

using NotNullWhenAttribute = System.Diagnostics.CodeAnalysis.NotNullWhenAttribute;

namespace NetworkInspector.BaseApp.Core.Tests.Ui;

/// <summary>The status line in the core: <c>widget.setStatus</c> checks its parameters and goes through the web
/// package's route,
/// <c>dashboard.read</c> answers <c>status</c> per widget, and a widget type may declare no status line.</summary>
public sealed class WidgetStatusCommandTests
{
    [Test]
    public async Task TypeHasAStatusLineByDefaultAndMayDeclareNone()
    {
        WidgetType<NoParameters> with = new("test.with", LocalText.Fixed("With"), 8, new(), "Test");
        WidgetType<NoParameters> without = new("test.without", LocalText.Fixed("Without"), 8, new(), "Test", hasStatusLine: false);

        await Assert.That(with.HasStatusLine).IsTrue();
        await Assert.That(without.HasStatusLine).IsFalse();
    }

    [Test]
    public async Task SetWithoutARouteIsRefusedAndTheReadAnswersNoStatus()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        _ = await WidgetCommandTests.CreateCounter(core);

        CommandError refused = Expect.Error(await core.Commands.Run("widget.setStatus", "{\"widget\":1,\"state\":\"busy\"}"));
        DashboardReadResult read = _Read(await core.Commands.Run("dashboard.read"));

        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidState);
        await Assert.That(refused.Message).IsEqualTo("This application shows no widget status lines.");
        await Assert.That(read.Widgets[0].Status).IsNull();
    }

    [Test]
    [Arguments("{\"widget\":1,\"state\":\"running\"}", "state", "The state 'running' is none of none, idle, busy, live, ok, warning, error.")]
    [Arguments("{\"widget\":1,\"state\":\"busy\",\"parts\":[{\"text\":\"a\"},{\"tooltip\":\"t\"}]}", "parts", "Parameter 'parts' expects a list.")]
    [Arguments("{\"widget\":0,\"state\":\"busy\"}", "widget", "The widget 0 is not valid; widget ids start at 1.")]
    public async Task ParametersAreCheckedBeforeTheRoute(string json, string parameter, string message)
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        RecordingRoute route = new();
        core.Widgets.StatusRoute = route;

        CommandError refused = Expect.Error(await core.Commands.Run("widget.setStatus", json));

        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.InvalidParameters);
        await Assert.That(refused.Parameter).IsEqualTo(parameter);
        await Assert.That(refused.Message).IsEqualTo(message);
        await Assert.That(route.Sets).IsEqualTo(0);
    }

    [Test]
    public async Task SetGoesThroughTheRouteAndTheReadAnswersItsStatusUnlessTheTypeHasNone()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        RecordingRoute route = new();
        core.Widgets.StatusRoute = route;
        _ = await WidgetCommandTests.CreateCounter(core);
        _ = core.Widgets.TryAdd(new WidgetType<NoParameters>("test.without", LocalText.Fixed("Without"), 8, new(), "Test",
            hasStatusLine: false),
            out _);
        bool created = (await core.Commands.Run("widget.create", "{\"type\":\"test.without\"}")).Ok;

        bool set = (await core.Commands.Run("widget.setStatus", "{\"widget\":1,\"state\":\"busy\",\"parts\":[{\"text\":\"counting\"},{\"text\":\"3 of 10\",\"tooltip\":\"Steps\"}]}")).Ok;
        bool noParts = (await core.Commands.Run("widget.setStatus", "{\"widget\":1,\"state\":\"idle\"}")).Ok;
        route.Refusal = new CommandError(CommandErrorCode.NotFound, "The widget 9 does not exist: it was closed or never created.", "widget");
        CommandError refused = Expect.Error(await core.Commands.Run("widget.setStatus", "{\"widget\":9,\"state\":\"idle\"}"));
        DashboardReadResult read = _Read(await core.Commands.Run("dashboard.read"));

        await Assert.That(created).IsTrue();
        await Assert.That(set).IsTrue();
        await Assert.That(noParts).IsTrue();
        await Assert.That(route.First?.State).IsEqualTo("busy");
        await Assert.That(route.First?.Parts.Select(static part => part.Text + "|" + part.Tooltip)).IsEquivalentTo(["counting|",
            "3 of 10|Steps"],
            CollectionOrdering.Matching);
        await Assert.That(route.Last?.Parts).IsEmpty();
        await Assert.That(refused.Code).IsEqualTo(CommandErrorCode.NotFound);
        await Assert.That(read.Widgets[0].Status?.State).IsEqualTo("idle");
        await Assert.That(read.Widgets[1].Status).IsNull();
    }

    [Test]
    public async Task CloseAndResetForgetTheStatusOfEveryWidgetThatLeftButADryRunForgetsNothing()
    {
        using TempFolder folder = new();
        await using CoreComposition core = await new SampleUi().OpenAsync(folder.Path);
        RecordingRoute route = new();
        core.Widgets.StatusRoute = route;
        long[] ids = new long[3];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = WidgetCommandTests.IdOf(await WidgetCommandTests.CreateCounter(core));
        }

        bool dry = (await core.Commands.Run("widget.close", Invariant($"{{\"widget\":{ids[0]}}}"), CommandOrigin.Mcp,
            new CommandCallOptions(DryRun: true))).Ok;
        int afterDry = route.Forgotten.Count;
        bool closed = (await core.Commands.Run("widget.close", Invariant($"{{\"widget\":{ids[0]}}}"), CommandOrigin.Mcp,
            new CommandCallOptions(Confirm: true))).Ok;
        long[] afterClose = [.. route.Forgotten];
        bool reset = (await core.Commands.Run("dashboard.reset", "{}", CommandOrigin.Mcp, new CommandCallOptions(Confirm: true))).Ok;

        await Assert.That(dry).IsTrue();
        await Assert.That(afterDry).IsEqualTo(0);
        await Assert.That(closed).IsTrue();
        await Assert.That(afterClose).IsEquivalentTo([ids[0]], CollectionOrdering.Matching);
        await Assert.That(reset).IsTrue();
        await Assert.That(route.Forgotten).Contains(ids[1]);
        await Assert.That(route.Forgotten).Contains(ids[2]);
        await Assert.That(route.Forgotten.Count(id => id == ids[0])).IsEqualTo(1);
    }

    /// <summary>The dashboard of a read answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The dashboard.</returns>
    private static DashboardReadResult _Read(JsonCommandAnswer answer) =>
        Expect.NotNull(JsonSerializer.Deserialize<DashboardReadResult>(Expect.NotNull(answer.ResultJson), BaseJson
            .Options));

    /// <summary>A route that keeps every set and answers the last one for every widget, or refuses with
    /// <see cref="Refusal"/>. Not
    /// thread-safe: one test at a time.</summary>
    private sealed class RecordingRoute : IWidgetStatusRoute
    {
        /// <summary>The sets so far.</summary>
        internal int Sets { get; private set; }

        /// <summary>The first set status.</summary>
        internal WidgetStatusItem? First { get; private set; }

        /// <summary>The last set status.</summary>
        internal WidgetStatusItem? Last { get; private set; }

        /// <summary>The refusal of the next sets, or null to accept.</summary>
        internal CommandError? Refusal { get; set; }

        /// <summary>The widgets forgotten so far, in order.</summary>
        internal List<long> Forgotten { get; } = [];

        /// <inheritdoc/>
        public WidgetStatusItem? Read(WidgetId widget) => Last;

        /// <inheritdoc/>
        public void Forget(WidgetId widget) => Forgotten.Add(widget.Value);

        /// <inheritdoc/>
        public bool TrySet(WidgetId widget, WidgetStatusItem status, [NotNullWhen(false)] out CommandError? error)
        {
            error = Refusal;
            if (error is not null)
            {
                return false;
            }

            Sets++;
            First ??= status;
            Last = status;
            return true;
        }
    }
}
