// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>A declared tool: what its construction takes and what it refuses, and the defaults of its state.</summary>
public sealed class ToolTests
{
    /// <summary>A run that does nothing.</summary>
    private static readonly Func<Task> _Nothing = static () => Task.CompletedTask;

    [Test, Property("Card", "TEST-UI-ICON-ACTIONS-STATES")]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments(null)]
    public async Task AToolWithoutATooltipIsRefusedWithASentenceNamingIt(string? tooltip) =>
        await Assert.That(() => new Tool("follow", "Follow", Icons.Show, tooltip!, _Nothing))
            .Throws<ArgumentException>().WithMessageContaining("Tool follow needs a tooltip.");

    [Test]
    public async Task ConstructionKeepsEveryPartAndDefaultsToPriorityZeroNoStateCheckAndNotDestructive()
    {
        Func<ToolState> check = static () => new ToolState(false, "Already 0");

        Tool plain = new("add", "Add one", Icons.Add, "Add one to the counter", _Nothing);
        Tool full = new("reset", "Reset", Icons.Rotate, "Reset the counter to 0", _Nothing, priority: -3, state: check, destructive: true);

        await Assert.That(plain.Id).IsEqualTo("add");
        await Assert.That(plain.Label).IsEqualTo("Add one");
        await Assert.That(plain.Icon).IsEqualTo(Icons.Add);
        await Assert.That(plain.Tooltip).IsEqualTo("Add one to the counter");
        await Assert.That((object)plain.Run).IsSameReferenceAs(_Nothing);
        await Assert.That(plain.Priority).IsEqualTo(0);
        await Assert.That(plain.State is null).IsTrue();
        await Assert.That(full.Priority).IsEqualTo(-3);
        await Assert.That((object?)full.State).IsSameReferenceAs(check);
        await Assert.That(plain.Destructive).IsFalse();
        await Assert.That(full.Destructive).IsTrue();
    }

    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments(null)]
    public async Task AToolWithoutALabelIsRefusedWithASentenceNamingIt(string? label) =>
        await Assert.That(() => new Tool("follow", label!, Icons.Show, "Follow new rows", _Nothing))
            .Throws<ArgumentException>().WithMessageContaining("Tool follow needs a label.");

    [Test]
    [Arguments("")]
    [Arguments("No-Such-Icon")]
    [Arguments("sample..flask")]
    [Arguments(".flask")]
    [Arguments("flask.")]
    [Arguments(null)]
    public async Task AToolWithAMalformedIconNameIsRefusedNamingIt(string? icon) =>
        await Assert.That(() => new Tool("follow", "Follow", icon!, "Follow new rows", _Nothing))
            .Throws<ArgumentException>().WithMessageContaining("Tool follow names the icon");

    [Test]
    public async Task ANameOfSixtyFiveCharactersIsRefusedWithTheRule() =>
        await Assert.That(() => new Tool("follow", "Follow", new string('a', 65), "Follow new rows", _Nothing))
            .Throws<ArgumentException>().WithMessageContaining("which is not an icon name: lower-case letters, digits, dashes, and dots, at most 64 characters.");

    [Test]
    [Arguments("no-such-icon")]
    [Arguments("sample.flask")]
    public async Task AWellFormedNameNoOneAddedIsAcceptedAndDrawsTheNeutralIconLater(string icon)
    {
        Tool tool = new("follow", "Follow", icon, "Follow new rows", _Nothing);

        await Assert.That(tool.Icon).IsEqualTo(icon);
        await Assert.That(IconCatalog.Bundled.Get(tool.Icon)).IsSameReferenceAs(IconCatalog.Bundled.Get(Icons.File));
    }

    [Test]
    public async Task AnEmptyOrMissingIdIsRefused()
    {
        await Assert.That(() => new Tool(string.Empty, "Follow", Icons.Show, "Follow new rows", _Nothing)).Throws<ArgumentException>();
        await Assert.That(() => new Tool(null!, "Follow", Icons.Show, "Follow new rows", _Nothing)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task AMissingRunIsRefused() =>
        await Assert.That(() => new Tool("follow", "Follow", Icons.Show, "Follow new rows", null!)).Throws<ArgumentNullException>();

    [Test]
    public async Task AStateIsEnabledWithoutReasonAndNoToggleByDefault()
    {
        ToolState state = new();

        await Assert.That(state.Enabled).IsTrue();
        await Assert.That(state.Reason).IsNull();
        await Assert.That(state.Pressed).IsNull();
    }
}
