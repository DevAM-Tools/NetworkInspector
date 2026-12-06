// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The application's app menu entries while it runs: add and the handle's removal, the change event,
/// concurrent adds, the
/// path rule, the owner check, and the node key check against the build-time and the other runtime entries.</summary>
public sealed class AppMenuEntriesTests
{
    [Test]
    public async Task AddShowsTheEntryAndRaisesChangedAndDisposeRemovesItOnce()
    {
        AppMenuEntries menu = new(new ShellContributions(), static () => null);
        int changed = 0;
        menu.Changed += (_, _) => changed++;

        IDisposable first = menu.Add(_Entry("Sample/Counters/Counter 1"));
        IDisposable second = menu.Add(_Entry("Sample/Counters/Counter 2"));
        string[] added = [.. menu.Current.Select(static entry => entry.Entry.Path)];
        first.Dispose();
        first.Dispose();
        string[] left = [.. menu.Current.Select(static entry => entry.Entry.Path)];

        await Assert.That(added).IsEquivalentTo(["Sample/Counters/Counter 1", "Sample/Counters/Counter 2"], CollectionOrdering.Matching);
        await Assert.That(left).IsEquivalentTo(["Sample/Counters/Counter 2"]);
        await Assert.That(changed).IsEqualTo(3);
        await Assert.That(menu.Current[0].FromPlugin).IsFalse();
        await Assert.That(menu.Current[0].OwnerName).IsEqualTo("Application");
        second.Dispose();
        await Assert.That(menu.Current).IsEmpty();
    }

    [Test]
    public async Task APathRemovedCanBeAddedAgain()
    {
        AppMenuEntries menu = new(new ShellContributions(), static () => null);
        menu.Add(_Entry("Sample/Again")).Dispose();

        using IDisposable again = menu.Add(_Entry("Sample/Again"));

        await Assert.That(menu.Current.Single().Entry.Path).IsEqualTo("Sample/Again");
    }

    [Test]
    public async Task EightThreadsAddingAtOnceKeepEveryEntry()
    {
        AppMenuEntries menu = new(new ShellContributions(), static () => null);
        using Barrier start = new(8);

        Task[] adders = [.. Enumerable.Range(0, 8).Select(thread => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait();
            for (int index = 0; index < 25; index++)
            {
                _ = menu.Add(_Entry(Invariant($"Sample/T{thread}/E{index}")));
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))];
        await Task.WhenAll(adders);

        await Assert.That(menu.Current.Length).IsEqualTo(200);
        await Assert.That(menu.Current.Select(static entry => entry.Entry.Path).Distinct(StringComparer.Ordinal)
            .Count()).IsEqualTo(200);
    }

    [Test]
    public async Task AThrowingChangedHandlerDoesNotStopTheOthers()
    {
        AppMenuEntries menu = new(new ShellContributions(), static () => null);
        int heard = 0;
        menu.Changed += static (_, _) => throw new InvalidOperationException("handler failed");
        menu.Changed += (_, _) => heard++;

        using IDisposable entry = menu.Add(_Entry("Sample/Entry"));

        await Assert.That(heard).IsEqualTo(1);
    }

    [Test]
    [Arguments("Help/Extra")]
    [Arguments("Sample")]
    [Arguments("Sample/1/2/3/4/5/6/7/8/9/Entry")]
    [Arguments("")]
    public async Task APathBreakingTheRuleIsRefused(string path)
    {
        AppMenuEntries menu = new(new ShellContributions(), static () => null);

        await Assert.That(() => menu.Add(_Entry(path))).Throws<ArgumentException>();
        await Assert.That(menu.Current).IsEmpty();
    }

    [Test]
    public async Task ANullEntryIsRefused() =>
        await Assert.That(() => new AppMenuEntries(new(), static () => null).Add(null!))
            .Throws<ArgumentNullException>();

    [Test]
    public async Task NullArgumentsOfTheConstructorAreRefused()
    {
        await Assert.That(static () => new AppMenuEntries(null!, static () => null)).Throws<ArgumentNullException>();
        await Assert.That(static () => new AppMenuEntries(new(), null!)).Throws<ArgumentNullException>();
    }

    [Test]
    [Arguments("Sample/More", "Sample/More/Deep", "The app menu path 'Sample/More' is an entry, and the path 'Sample/More/Deep' makes it a submenu; "
        + "give one of them another name. (Parameter 'entry')")]
    [Arguments("Sample/More/Deep", "Sample/more", "The app menu path 'Sample/more' is an entry, and the path 'Sample/More/Deep' makes it a submenu; "
        + "give one of them another name. (Parameter 'entry')")]
    [Arguments("Sample/Entry", "sample/ENTRY", "The app menu path 'sample/ENTRY' names the same entry as the path 'Sample/Entry'. (Parameter 'entry')")]
    public async Task ARuntimePathOnTheNodeOfABuildTimeEntryIsRefusedNamingBoth(string built, string added,
        string message)
    {
        ShellContributions shell = new();
        shell.Add([], [new MenuContribution(_Entry(built), "Sample Application", FromPlugin: false)], [], raise: false);
        AppMenuEntries menu = new(shell, static () => null);

        await Assert.That(() => menu.Add(_Entry(added))).Throws<ArgumentException>().WithMessage(message);
        await Assert.That(menu.Current).IsEmpty();
    }

    [Test]
    public async Task ARuntimePathOnTheNodeOfAnotherRuntimeEntryIsRefused()
    {
        AppMenuEntries menu = new(new ShellContributions(), static () => null);
        using IDisposable first = menu.Add(_Entry("Sample/Counters/Counter 1"));

        await Assert.That(() => menu.Add(_Entry("Sample/Counters"))).Throws<ArgumentException>()
            .WithMessageContaining("'Sample/Counters' is an entry, and the path 'Sample/Counters/Counter 1' makes it a submenu");
        await Assert.That(() => menu.Add(_Entry("Sample/Counters/Counter 1"))).Throws<ArgumentException>()
            .WithMessageContaining("names the same entry");
        await Assert.That(menu.Current.Length).IsEqualTo(1);
    }

    [Test]
    public async Task APluginEntryOfTheSameWordsIsNoCollision()
    {
        ShellContributions shell = new();
        shell.Add([], [new MenuContribution(_Entry("Entry") with { Owner = "sample" }, "Sample", FromPlugin: true)], [], raise: false);
        AppMenuEntries menu = new(shell, static () => null);

        using IDisposable entry = menu.Add(_Entry("Sample/Entry"));

        await Assert.That(menu.Current.Length).IsEqualTo(1);
    }

    [Test]
    [Category("Slow")] // Slow by design: a whole application in process, for the scan of its plugins.
    public async Task AnEntryUnderAPluginsOwnNameIsRefusedAndTheApplicationsNameIsUsed()
    {
        TestPluginCopy plugins = RunningSample.CopyTestPlugins("AgentTestPlugin");
        await using InProcessSample sample = await InProcessSample.StartAsync(null, null, null, "--set", plugins.Set);
        AppMenuEntries menu = new(new ShellContributions(), () => sample.Composition);

        await Assert.That(() => menu.Add(_Entry("Sample/Plugin entry") with { Owner = "TestPlugins.MenuLive" })).Throws<ArgumentException>()
            .WithMessage("Only the application adds app menu entries while running; plugins add theirs at commit. (Parameter 'entry')");
        using IDisposable own = menu.Add(_Entry("Sample/Own"));
        await Assert.That(menu.Current.Single().OwnerName).IsEqualTo("Sample Application");
    }

    /// <summary>An entry of the application under <paramref name="path"/>.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The entry.</returns>
    private static AppMenuEntry _Entry(string path) => new(path, LocalText.Fixed("Entry"), "app.status", null, "Sample Application");
}
