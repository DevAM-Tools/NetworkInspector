// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The two-press clear: the tools of each state with their exact tooltips (nothing to clear, idle, armed), the
/// presses
/// (arm, clear once, cancel), the disarm, a failing clear, and the refused declarations.</summary>
public sealed class ArmedClearTests
{
    /// <summary>A clear with the English texts of the Messages page that counts its clears and its render
    /// requests.</summary>
    private sealed class Counted
    {
        /// <summary>Creates the clear.</summary>
        /// <param name="clear">The clear to run, or null for one that only counts.</param>
        public Counted(Func<Task>? clear = null)
        {
            BaseTexts t = new();
            Clear = new ArmedClear("messages-clear", t.ClearAll, t.ClearMessagesIdle, t.ClearMessagesArmed, t.Cancel, t
                .ClearCancelTip,
                t.NoMessages, clear ?? (() =>
                {
                    Clears++;
                    return Task.CompletedTask;
                }), () => Renders++);
        }

        /// <summary>The clear under test.</summary>
        public ArmedClear Clear { get; }

        /// <summary>How often the clear ran.</summary>
        public int Clears { get; private set; }

        /// <summary>How often a press asked for a render.</summary>
        public int Renders { get; private set; }
    }

    /// <summary>The ids of tools.</summary>
    /// <param name="tools">The tools.</param>
    /// <returns>The ids in order.</returns>
    private static string[] _Ids(IReadOnlyList<Tool> tools) => [.. tools.Select(static tool => tool.Id)];

    [Test]
    public async Task IdleIsOneEnabledDestructiveToolWithTheIdleTooltip()
    {
        Counted counted = new();

        IReadOnlyList<Tool> tools = counted.Clear.Tools(2);

        await Assert.That(_Ids(tools)).IsEquivalentTo(["messages-clear"]);
        await Assert.That(tools[0].Label).IsEqualTo("Clear all");
        await Assert.That(tools[0].Icon).IsEqualTo(Icons.Remove);
        await Assert.That(tools[0].Tooltip).IsEqualTo("Clear all 2 messages (asks once more); the log file keeps them");
        await Assert.That(tools[0].Destructive).IsTrue();
        await Assert.That(tools[0].State!()).IsEqualTo(new ToolState(true, null,
            false)); // Non-null: every clear tool has a state.
        await Assert.That(counted.Clear.Armed).IsFalse();
    }

    [Test]
    public async Task TheFirstPressArmsAndAsksForARenderWithoutClearing()
    {
        Counted counted = new();

        await counted.Clear.Tools(2)[0].Run();

        await Assert.That(counted.Clear.Armed).IsTrue();
        await Assert.That(counted.Renders).IsEqualTo(1);
        await Assert.That(counted.Clears).IsEqualTo(0);
    }

    [Test]
    public async Task ArmedIsThePressedClearToolWithTheArmedTooltipAndACancelTool()
    {
        Counted counted = new();
        await counted.Clear.Tools(1_000)[0].Run();

        IReadOnlyList<Tool> tools = counted.Clear.Tools(1_000);

        await Assert.That(_Ids(tools)).IsEquivalentTo(["messages-clear", "messages-clear-cancel"], CollectionOrdering.Matching);
        await Assert.That(tools[0].Tooltip).IsEqualTo("Click again to clear all 1 000 messages; the log file keeps them");
        await Assert.That(tools[0].State!()).IsEqualTo(new ToolState(true, null,
            true)); // Non-null: every clear tool has a state.
        await Assert.That(tools[0].Destructive).IsTrue();
        await Assert.That(tools[1].Label).IsEqualTo("Cancel");
        await Assert.That(tools[1].Tooltip).IsEqualTo("Cancel clearing; keep everything");
        await Assert.That(tools[1].Icon).IsEqualTo(Icons.Close);
        await Assert.That(tools[1].Destructive).IsFalse();
        await Assert.That(tools[1].State is null).IsTrue();
    }

    [Test]
    public async Task OneThingToClearNamesItInTheSingular()
    {
        Counted counted = new();
        string idle = counted.Clear.Tools(1)[0].Tooltip;
        await counted.Clear.Tools(1)[0].Run();

        string armed = counted.Clear.Tools(1)[0].Tooltip;

        await Assert.That(idle).IsEqualTo("Clear the 1 message (asks once more); the log file keeps it");
        await Assert.That(armed).IsEqualTo("Click again to clear the 1 message; the log file keeps it");
    }

    [Test]
    public async Task TheSecondPressDisarmsAndClearsOnce()
    {
        Counted counted = new();
        await counted.Clear.Tools(2)[0].Run();

        await counted.Clear.Tools(2)[0].Run();

        await Assert.That(counted.Clears).IsEqualTo(1);
        await Assert.That(counted.Clear.Armed).IsFalse();
        await Assert.That(counted.Renders).IsEqualTo(2);
        await Assert.That(_Ids(counted.Clear.Tools(2))).IsEquivalentTo(["messages-clear"]);
    }

    [Test]
    public async Task CancelDisarmsWithoutClearing()
    {
        Counted counted = new();
        await counted.Clear.Tools(2)[0].Run();

        await counted.Clear.Tools(2)[1].Run();

        await Assert.That(counted.Clear.Armed).IsFalse();
        await Assert.That(counted.Clears).IsEqualTo(0);
        await Assert.That(counted.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task DisarmEndsTheArmedStateWithoutClearingOrRendering()
    {
        Counted counted = new();
        await counted.Clear.Tools(2)[0].Run();

        counted.Clear.Disarm();

        await Assert.That(counted.Clear.Armed).IsFalse();
        await Assert.That(counted.Clears).IsEqualTo(0);
        await Assert.That(counted.Renders).IsEqualTo(1);
    }

    [Test]
    public async Task NothingToClearIsADisabledToolWithTheReasonAndDisarms()
    {
        Counted counted = new();
        await counted.Clear.Tools(2)[0].Run();

        IReadOnlyList<Tool> tools = counted.Clear.Tools(0);

        await Assert.That(_Ids(tools)).IsEquivalentTo(["messages-clear"]);
        await Assert.That(tools[0].State!()).IsEqualTo(new ToolState(false, "No messages",
            false)); // Non-null: every clear tool has a state.
        await Assert.That(tools[0].Tooltip).IsEqualTo("No messages");
        await Assert.That(counted.Clear.Armed).IsFalse();
    }

    [Test]
    public async Task AFailingClearLeavesTheIdleToolAndStillAsksForARender()
    {
        int renders = 0;
        BaseTexts t = new();
        ArmedClear clear = new("messages-clear", t.ClearAll, t.ClearMessagesIdle, t.ClearMessagesArmed, t.Cancel, t.ClearCancelTip,
            t.NoMessages, static () => throw new InvalidOperationException("clear failed"), () => renders++);
        await clear.Tools(2)[0].Run();

        await Assert.That(async () => await clear.Tools(2)[0].Run()).Throws<InvalidOperationException>().WithMessage(
            "clear failed");

        await Assert.That(clear.Armed).IsFalse();
        await Assert.That(renders).IsEqualTo(2);
    }

    [Test]
    public async Task ANegativeCountIsRefused()
    {
        Counted counted = new();

        await Assert.That(() => counted.Clear.Tools(-1)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments("id")]
    [Arguments("label")]
    [Arguments("cancelLabel")]
    [Arguments("cancelTip")]
    [Arguments("emptyReason")]
    public async Task AnEmptyTextIsRefusedNamingIt(string empty)
    {
        string Text(string name) => name == empty
            ? " "
            : name;

        ArgumentException? refused = await Assert.That(() => new ArmedClear(Text("id"), Text("label"), static _ => "idle",
            static _ => "armed",
            Text("cancelLabel"), Text("cancelTip"), Text("emptyReason"), static () => Task.CompletedTask, static () => { }))
            .Throws<ArgumentException>();

        await Assert.That(refused!.ParamName).IsEqualTo(empty);
    }

    [Test]
    [Arguments("idleTip")]
    [Arguments("armedTip")]
    [Arguments("clear")]
    [Arguments("changed")]
    public async Task AMissingDelegateIsRefusedNamingIt(string missing)
    {
        Func<long, string>? idle = static _ => "idle";
        Func<long, string>? armed = static _ => "armed";
        Func<Task>? run = static () => Task.CompletedTask;
        Action? changed = static () => { };
        switch (missing)
        {
            case "idleTip":
                idle = null;
                break;
            case "armedTip":
                armed = null;
                break;
            case "clear":
                run = null;
                break;
            default:
                changed = null;
                break;
        }

        ArgumentNullException? refused = await Assert.That(() => new ArmedClear("id", "label", idle!, armed!, "Cancel", "tip", "reason", run!,
            changed!)).Throws<ArgumentNullException>();

        await Assert.That(refused!.ParamName).IsEqualTo(missing);
    }
}
