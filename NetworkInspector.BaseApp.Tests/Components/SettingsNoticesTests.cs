// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Tests.Components;

/// <summary>The window notices of Apply (<see cref="SettingsNotices"/>): one notice per kind of wait, the action only
/// for a kind with a
/// reset, merged and fresh values, the hand-over of a settings change to the window's dispatcher, a notice that goes
/// when its wait
/// ends, the reset action and its refusal, and the guards.</summary>
/// <remarks>Host effect: Contained. The sample runs in the test process (its own settings folder from
/// <see cref="TestRunTemp"/>);
/// the window's dispatcher is a queue the test runs by hand, and the script runtime counts calls and answers as a gone
/// circuit.
/// <see cref="NotInParallelAttribute"/>: the tests share the sample's settings of counter 1 (its waiting values and the
/// reset that
/// releases them), so two tests at once would read each other's waits.</remarks>
[Category("Slow")] // Slow by design: composes the sample in process once for the class.
[NotInParallel(nameof(SettingsNoticesTests))]
public sealed class SettingsNoticesTests
{
    #region Sample and window

    /// <summary>The kind without a reset that the class adds to the sample.</summary>
    private const string _BoxKind = "testbox";

    /// <summary>The counter setting that waits for a reset of its counter.</summary>
    private const string _ResetValueKey = "sample.counter.resetValue";

    /// <summary>The counter setting that takes effect at once.</summary>
    private const string _StepKey = "sample.counter.step";

    /// <summary>The scope of counter 1 (its settings live in the base).</summary>
    private static readonly SettingScopeId _Counter1 = new("counter", "1");

    /// <summary>The sample of the class.</summary>
    private static InProcessSample? _Sample;

    /// <summary>The composition of the sample.</summary>
    private static CoreComposition _Composition => _Sample!
        .Composition; // Non-null: the class start ran before every test.

    /// <summary>Starts the sample with the kind <c>testbox</c> (no reset) and accepts its licenses.</summary>
    /// <returns>A task.</returns>
    [Before(Class)]
    public static async Task StartAsync()
    {
        _Sample = await InProcessSample.StartAsync(static builder => builder.Core.Commands.AddTargetKind(_BoxKind,
            LocalText.Fixed("Box"), "Box test"));
        await _Sample.AcceptLicensesAsync();
    }

    /// <summary>Stops the sample of the class.</summary>
    /// <returns>A task.</returns>
    [After(Class)]
    public static async Task StopAsync()
    {
        if (_Sample is { } sample)
        {
            await sample.DisposeAsync();
        }
    }

    /// <summary>Raises the settings change event without touching any waiting value (a discard of the profile's pending
    /// values).</summary>
    private static void _Touch() => _Composition.Settings.Discard(SettingScopeId.Profile);

    /// <summary>Applies a new reset value on counter 1, so it waits for the counter's reset.</summary>
    /// <param name="value">The value; each test uses its own, so the value differs from the current one.</param>
    /// <returns>The answer of the apply.</returns>
    /// <exception cref="InvalidOperationException">The value is refused.</exception>
    private static async Task<ApplyResult> _ApplyResetValueAsync(string value)
    {
        if (!_Composition.Settings.TrySetPending(_Counter1, _ResetValueKey, value, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        return await _Composition.Settings.ApplyAsync(_Counter1);
    }

    /// <summary>The state of counter 1's reset value now.</summary>
    /// <returns>The state.</returns>
    private static SettingRowState _ResetValueState() => _Composition.Settings.Read(new SettingsQuery(Scope: _Counter1,
        Key: _ResetValueKey))[0].State;

    /// <summary>One window of the test: its view state, its notices, a dispatcher queue, and a counting script
    /// runtime.</summary>
    /// <remarks>Thread safety: the queue is guarded by one lock, because a settings change may arrive on any thread;
    /// the rest is
    /// used by the test's thread only.</remarks>
    private sealed class Window : IDisposable
    {
        /// <summary>The work handed to the dispatcher, not run yet.</summary>
        private readonly List<Action> _Queued = [];

        /// <summary>Guards <see cref="_Queued"/>.</summary>
        private readonly Lock _Gate = new();

        /// <summary>Creates the window.</summary>
        /// <param name="attach">Whether the notice strip attached its dispatcher.</param>
        public Window(bool attach = true)
        {
            ShellCommands commands = new(_Composition, new ToastService(new ShellScript(Script)));
            Notices = new SettingsNotices(_Composition, Session, commands, new EnglishTexts());
            if (attach)
            {
                Notices.Attach(_Dispatch);
            }
        }

        /// <summary>The window's view state.</summary>
        public ShellSession Session { get; } = new();

        /// <summary>The window's settings notices.</summary>
        public SettingsNotices Notices { get; }

        /// <summary>The script runtime (a toast is one call).</summary>
        public CountingScript Script { get; } = new();

        /// <summary>How many work items wait for the dispatcher.</summary>
        public int Queued
        {
            get
            {
                lock (_Gate)
                {
                    return _Queued.Count;
                }
            }
        }

        /// <summary>The notice with an id.</summary>
        /// <param name="id">The id.</param>
        /// <returns>The notice.</returns>
        /// <exception cref="InvalidOperationException">The window shows no notice with that id (the test fails with
        /// it).</exception>
        public ShellNotice Find(string id) => Session.Notices.FirstOrDefault(notice => notice.Id == id)
            ?? throw new InvalidOperationException("No notice " + id + ".");

        /// <summary>Whether the window shows a notice with an id.</summary>
        /// <param name="id">The id.</param>
        /// <returns><see langword="true"/> when shown.</returns>
        public bool Has(string id) => Session.Notices.Any(notice => notice.Id == id);

        /// <summary>Presses the action of a notice, as the notice strip's button does.</summary>
        /// <param name="id">The id.</param>
        /// <returns>A task.</returns>
        /// <exception cref="InvalidOperationException">No such notice, or it has no action.</exception>
        public Task RunActionAsync(string id) => (Find(id).Action ?? throw new InvalidOperationException("Notice " + id
            + " has no action."))();

        /// <summary>Runs the work handed to the dispatcher, as the window's dispatcher would.</summary>
        public void RunQueued()
        {
            Action[] work;
            lock (_Gate)
            {
                work = [.. _Queued];
                _Queued.Clear();
            }

            foreach (Action item in work)
            {
                item();
            }
        }

        /// <inheritdoc/>
        public void Dispose() => Notices.Dispose();

        /// <summary>The dispatcher: queues the work.</summary>
        /// <param name="work">The work.</param>
        /// <returns>A completed task.</returns>
        private Task _Dispatch(Action work)
        {
            lock (_Gate)
            {
                _Queued.Add(work);
            }

            return Task.CompletedTask;
        }
    }

    #endregion

    #region Notices per form of an apply

    [Test]
    public async Task RestartValuesMakeOneRestartNoticeWithoutAction()
    {
        using Window window = new();

        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], [], ["plugins.paths"]));
        ShellNotice notice = window.Find(SettingsNotices.RestartId);

        await Assert.That(window.Session.Notices.Count).IsEqualTo(1);
        await Assert.That(notice.Text).IsEqualTo("plugins.paths take effect after a restart.");
        await Assert.That(notice.ActionLabel).IsNull();
        await Assert.That(notice.Action is null).IsTrue();
    }

    [Test]
    public async Task ResetValuesOfAnInstanceOfferTheKindsReset()
    {
        using Window window = new();

        window.Notices.Show(_Counter1, new ApplyResult([], [_ResetValueKey], []));
        ShellNotice notice = window.Find("settings.reset.counter:1");

        await Assert.That(window.Session.Notices.Count).IsEqualTo(1);
        await Assert.That(notice.Text).IsEqualTo("sample.counter.resetValue take effect after a reset of counter 1.");
        await Assert.That(notice.ActionLabel).IsEqualTo("Reset counter 1");
        await Assert.That(notice.Action is null).IsFalse();
    }

    [Test]
    public async Task RestartAndResetValuesMakeTwoNotices()
    {
        using Window window = new();

        window.Notices.Show(_Counter1, new ApplyResult([_StepKey], [_ResetValueKey], ["sample.counter.restartOnly"]));
        string[] ids = [.. window.Session.Notices.Select(static notice => notice.Id)];

        await Assert.That(ids).IsEquivalentTo(["settings.restart", "settings.reset.counter:1"]);
    }

    [Test]
    public async Task ValuesInEffectAtOnceMakeNoNoticeAndNoWatch()
    {
        using Window window = new();

        window.Notices.Show(_Counter1, new ApplyResult([_StepKey], [], []));
        _Touch();

        await Assert.That(window.Session.Notices.Count).IsEqualTo(0);
        await Assert.That(window.Queued).IsEqualTo(0);
    }

    [Test]
    public async Task KindWithoutResetGetsNoAction()
    {
        using Window window = new();

        window.Notices.Show(new SettingScopeId(_BoxKind, "1"), new ApplyResult([], ["test.box.size"], []));
        ShellNotice notice = window.Find("settings.reset.testbox:1");

        await Assert.That(notice.Text).IsEqualTo("test.box.size take effect after a reset of testbox 1.");
        await Assert.That(notice.ActionLabel).IsNull();
        await Assert.That(notice.Action is null).IsTrue();
    }

    [Test]
    public async Task ApplicationValuesWaitingForResetNameNoInstance()
    {
        using Window window = new();

        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], ["reassembly.maxSegments"], []));
        ShellNotice notice = window.Find("settings.reset.application");

        await Assert.That(notice.Text).IsEqualTo("reassembly.maxSegments take effect at their next reset.");
        await Assert.That(notice.Action is null).IsTrue();
    }

    [Test]
    public async Task ASecondApplyAddsValuesOnceAndAClosedNoticeStartsAfresh()
    {
        using Window window = new();

        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], [], ["plugins.paths"]));
        window.Notices.Show(SettingScopeId.Profile, new ApplyResult([], [], ["plugins.paths", "ui.theme"]));
        string merged = window.Find(SettingsNotices.RestartId).Text;
        window.Session.RemoveNotice(SettingsNotices.RestartId);
        window.Notices.Show(SettingScopeId.Profile, new ApplyResult([], [], ["ui.language"]));
        string fresh = window.Find(SettingsNotices.RestartId).Text;

        await Assert.That(merged).IsEqualTo("plugins.paths, ui.theme take effect after a restart.");
        await Assert.That(fresh).IsEqualTo("ui.language take effect after a restart.");
        await Assert.That(window.Session.Notices.Count).IsEqualTo(1);
    }

    [Test]
    public async Task InstanceTextIsKindAndInstance()
    {
        string text = SettingsNotices.InstanceText(new TargetInstanceId("counter", "12"));

        await Assert.That(text).IsEqualTo("counter 12");
        await Assert.That(SettingsNotices.ResetIdOf(_Counter1)).IsEqualTo("settings.reset.counter:1");
    }

    #endregion

    #region Waits that end

    [Test]
    public async Task AChangeFromAnyThreadIsHandedToTheDispatcherWhichRemovesANoticeWhoseValuesNoLongerWait()
    {
        using Window window = new();
        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], [], ["plugins.paths"]));

        await Task.Run(_Touch);
        int queued = window.Queued;
        int beforeRun = window.Session.Notices.Count;
        window.RunQueued();

        await Assert.That(queued).IsGreaterThanOrEqualTo(1);
        await Assert.That(beforeRun).IsEqualTo(1).Because("the change's thread never touches the window's notices");
        await Assert.That(window.Session.Notices.Count).IsEqualTo(0).Because("plugins.paths does not wait for a restart in this run");
    }

    [Test]
    public async Task WithoutAttachedDispatcherAChangeRemovesNothing()
    {
        using Window window = new(attach: false);
        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], [], ["plugins.paths"]));

        _Touch();

        await Assert.That(window.Session.Notices.Count).IsEqualTo(1);
        await Assert.That(window.Queued).IsEqualTo(0);
    }

    [Test]
    public async Task AfterDisposeNoChangeIsHandedOverAndAQueuedCheckDoesNothing()
    {
        Window window = new();
        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], [], ["plugins.paths"]));
        _Touch();
        window.Dispose();
        int queuedAtDispose = window.Queued;
        window.RunQueued();
        _Touch();

        await Assert.That(queuedAtDispose).IsGreaterThanOrEqualTo(1);
        await Assert.That(window.Session.Notices.Count).IsEqualTo(1).Because("a check handed over before the dispose does nothing");
        await Assert.That(window.Queued).IsEqualTo(0).Because("the disposed notices follow no change");
    }

    [Test]
    public async Task AClosedNoticeIsForgottenAndEndsTheWatch()
    {
        using Window window = new();
        window.Notices.Show(SettingScopeId.Application, new ApplyResult([], [], ["plugins.paths"]));
        window.Session.RemoveNotice(SettingsNotices.RestartId);

        _Touch();
        window.RunQueued();
        _Touch();

        await Assert.That(window.Session.Notices.Count).IsEqualTo(0);
        await Assert.That(window.Queued).IsEqualTo(0);
    }

    [Test]
    public async Task AValueThatStillWaitsKeepsItsNoticeAlsoUnderAnEdit()
    {
        using Window window = new();
        ApplyResult applied = await _ApplyResetValueAsync("7");
        window.Notices.Show(_Counter1, applied);

        _Touch();
        window.RunQueued();
        bool keptWhileWaiting = window.Has("settings.reset.counter:1");
        _ = _Composition.Settings.TrySetPending(_Counter1, _ResetValueKey, "8", out _);
        window.RunQueued();
        bool keptUnderEdit = window.Has("settings.reset.counter:1");
        _Composition.Settings.Discard(_Counter1);

        await Assert.That(applied.WaitingForReset).Contains(_ResetValueKey);
        await Assert.That(keptWhileWaiting).IsTrue();
        await Assert.That(keptUnderEdit).IsTrue().Because("an edit hides the wait in the row but does not end it");
    }

    [Test]
    public async Task ANoticeThatLostSomeValuesNamesTheRest()
    {
        using Window window = new();
        ApplyResult applied = await _ApplyResetValueAsync("9");
        window.Notices.Show(_Counter1, new ApplyResult([], [.. applied.WaitingForReset, _StepKey], []));
        string before = window.Find("settings.reset.counter:1").Text;

        _Touch();
        window.RunQueued();
        ShellNotice after = window.Find("settings.reset.counter:1");
        await window.RunActionAsync("settings.reset.counter:1");

        await Assert.That(before).IsEqualTo("sample.counter.resetValue, sample.counter.step take effect after a reset of counter 1.");
        await Assert.That(after.Text).IsEqualTo("sample.counter.resetValue take effect after a reset of counter 1.");
        await Assert.That(after.ActionLabel).IsEqualTo("Reset counter 1");
    }

    #endregion

    #region Reset action

    [Test]
    public async Task TheResetActionRunsTheKindsResetAndRemovesTheNotice()
    {
        using Window window = new();
        ApplyResult applied = await _ApplyResetValueAsync("42");
        window.Notices.Show(_Counter1, applied);
        SettingRowState waiting = _ResetValueState();

        await window.RunActionAsync("settings.reset.counter:1");
        SettingRowState afterReset = _ResetValueState();

        // The activation of the reset raised a change while the notice was still tracked; that check finds nothing
        // left.
        window.RunQueued();
        _Touch();

        await Assert.That(waiting).IsEqualTo(SettingRowState.WaitingForReset);
        await Assert.That(window.Session.Notices.Count).IsEqualTo(0);
        await Assert.That(afterReset).IsEqualTo(SettingRowState.Stored);
        await Assert.That(window.Queued).IsEqualTo(0).Because("no notice is left to watch");
    }

    [Test]
    public async Task ARefusedResetKeepsTheNoticeAndShowsTheRefusal()
    {
        using Window window = new();
        window.Notices.Show(new SettingScopeId("counter", "99"), new ApplyResult([], [_ResetValueKey], []));

        await window.RunActionAsync("settings.reset.counter:99");

        await Assert.That(window.Has("settings.reset.counter:99")).IsTrue();
        await Assert.That(window.Script.Calls).IsEqualTo(1).Because("the refusal is shown as a toast");
    }

    #endregion

    #region Guards

    [Test]
    public async Task ConstructorRefusesEachNull()
    {
        ShellSession session = new();
        ShellCommands commands = new(_Composition, new ToastService(new ShellScript(new CountingScript())));
        EnglishTexts texts = new();

        await Assert.That(() => new SettingsNotices(null!, session, commands, texts)).Throws<ArgumentNullException>();
        await Assert.That(() => new SettingsNotices(_Composition, null!, commands, texts))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new SettingsNotices(_Composition, session, null!, texts))
            .Throws<ArgumentNullException>();
        await Assert.That(() => new SettingsNotices(_Composition, session, commands, null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ShowRefusesNullAndAnEndedWindow()
    {
        Window window = new();
        await Assert.That(() => window.Notices.Show(_Counter1, null!)).Throws<ArgumentNullException>();
        window.Dispose();

        await Assert.That(() => window.Notices.Show(_Counter1, new ApplyResult([], [], ["plugins.paths"])))
            .Throws<ObjectDisposedException>();
    }

    #endregion

    #region Test doubles

    /// <summary>The English base texts.</summary>
    private sealed class EnglishTexts : ITexts<BaseTexts>
    {
        /// <inheritdoc/>
        public BaseTexts Current { get; } = new();
    }

    /// <summary>A script runtime that counts calls and answers each as a circuit that is gone.</summary>
    private sealed class CountingScript : IJSRuntime
    {
        /// <summary>The calls so far.</summary>
        private int _Calls;

        /// <summary>The calls so far.</summary>
        public int Calls => Volatile.Read(ref _Calls);

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            _ = Interlocked.Increment(ref _Calls);
            throw new JSDisconnectedException("No window in the test.");
        }

        /// <inheritdoc/>
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken,
            object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    #endregion
}

/// <summary>The texts of the Apply notices in English and German.</summary>
public sealed class SettingsNoticeTextsTests
{
    [Test]
    public async Task EnglishTextsNameTheValuesAndTheInstance()
    {
        BaseTexts t = new();

        await Assert.That(t.TakeEffectAfterRestart("a, b")).IsEqualTo("a, b take effect after a restart.");
        await Assert.That(t.TakeEffectAfterReset("a", "counter 1")).IsEqualTo("a take effect after a reset of counter 1.");
        await Assert.That(t.TakeEffectAtNextReset("a")).IsEqualTo("a take effect at their next reset.");
        await Assert.That(t.ResetInstance("counter 1")).IsEqualTo("Reset counter 1");
    }

    [Test]
    public async Task GermanTextsNameTheValuesAndTheInstance()
    {
        BaseTexts t = new BaseTextsGerman();

        await Assert.That(t.TakeEffectAfterRestart("a, b")).IsEqualTo("a, b wirken nach einem Neustart.");
        await Assert.That(t.TakeEffectAfterReset("a", "counter 1")).IsEqualTo("a wirken nach dem Zurücksetzen von counter 1.");
        await Assert.That(t.TakeEffectAtNextReset("a")).IsEqualTo("a wirken beim nächsten Zurücksetzen.");
        await Assert.That(t.ResetInstance("counter 1")).IsEqualTo("counter 1 zurücksetzen");
    }
}
