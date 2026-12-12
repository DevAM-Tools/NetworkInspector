// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Hosting;

/// <summary>What closing the application affects, read once: the sections with counts and consequences, the unapplied
/// Settings edits
/// per tab, and the list of what is kept for the next start. The one builder behind <c>app.exit</c> and the close
/// question, so an
/// agent and the person who closes the window read the same counts.</summary>
/// <param name="Windows">The open windows at the read, all of them (the windows line of
/// <see cref="AppExitResult.Affected"/>).</param>
/// <param name="Lines">The close lines of the base, the application, and its plugins as the registry answered them; a
/// throwing or
/// late plugin line is left out there, with one Error.</param>
/// <param name="Sections">One section per affected kind: jobs, agents, windows, then the close-line groups in the order
/// of their
/// first line; a kind with nothing affected is left out.</param>
/// <param name="Lost">One entry per Settings tab with unapplied edits, in the tab order of the Settings page.</param>
/// <param name="Saved">What is saved and restored at the next start.</param>
/// <remarks>Immutable once built. Each part is a snapshot of its own (jobs, agents, windows, settings, close lines),
/// taken once per
/// build; two parts may see a change between their reads, never a torn part. Texts of plugins and agent clients pass
/// through as
/// text; the result records mark them untrusted.</remarks>
/// <seealso cref="AppExitResult"/>
/// <seealso cref="CloseImpactRegistry"/>
internal sealed record CloseReport(int Windows, IReadOnlyList<CloseImpactLine> Lines,
    IReadOnlyList<CloseSection> Sections,
    IReadOnlyList<CloseLost> Lost, IReadOnlyList<string> Saved)
{
    #region Kinds

    /// <summary>The kind of the running jobs section.</summary>
    internal const string JobsKind = "jobs";

    /// <summary>The kind of the connected agents section.</summary>
    internal const string AgentsKind = "agents";

    /// <summary>The kind of the other windows section.</summary>
    internal const string WindowsKind = "windows";

    /// <summary>The kind of a section of one close-line group.</summary>
    internal const string CloseLineKind = "closeLine";

    /// <summary>The separator of several lines of one group, and of a job's kind and name (as the Jobs page writes
    /// it).</summary>
    private const string _Separator = " · ";

    #endregion

    #region Build

    /// <summary>Reads every part once and builds the report.</summary>
    /// <param name="composition">The composition: jobs, settings, targets, and the close lines.</param>
    /// <param name="web">The registrations: the window count and the agent client list (none before the session
    /// started).</param>
    /// <param name="texts">The texts of the answer, in the language of the reader.</param>
    /// <param name="askingWindow"><see langword="true"/> when a window asks (the person closing it): the windows
    /// section counts the
    /// windows besides it; <see langword="false"/> for a call that is no window's own (an agent): every window
    /// counts.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Cost: one pass over the jobs, the agent rows, and every setting row, plus one read of the close lines,
    /// which waits at
    /// most one <c>plugins.callTimeout</c> for the plugins' providers; a cold path, once per question.</remarks>
    internal static async ValueTask<CloseReport> BuildAsync(CoreComposition composition, WebRegistrations web,
        BaseTexts texts, bool askingWindow)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(web);
        ArgumentNullException.ThrowIfNull(texts);

        // 1. One snapshot per part, the cheap in-memory reads first; the close lines last, since a plugin may take
        // until its timeout.
        IReadOnlyList<JobSnapshot> jobs = composition.Jobs.Read();
        IReadOnlyList<AgentClientItem> agents = web.Agents is { } parts
            ? parts.Clients.Read()
            : [];
        int windows = web.Windows.Count;
        IReadOnlyList<SettingRow> rows = composition.Settings.Read(new());
        IReadOnlyList<CloseImpactLine> lines = await composition.CloseImpact.ReadAsync().ConfigureAwait(false);

        // 2. The sections, the lost edits, and the saved list from those snapshots only.
        int otherWindows = askingWindow
            ? Math.Max(0, windows - 1)
            : windows;
        IReadOnlyList<CloseSection> sections = SectionsOf(texts, JobItems(jobs, composition.Targets), AgentNames(
            agents), otherWindows, lines,
            askingWindow);
        return new CloseReport(windows, lines, sections, LostEdits(rows, texts, composition.Targets),
            SavedList(texts, composition.IsLayoutPersistenceEnabled));
    }

    #endregion

    #region Sections

    /// <summary>The sections in the order jobs, agents, windows, then one per close-line group in the order of its
    /// first line; a kind
    /// with nothing affected is left out.</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="jobItems">The running jobs, one entry each (<see cref="JobItems"/>).</param>
    /// <param name="agentNames">The connected agent clients by their stated names.</param>
    /// <param name="windows">The windows the section counts (the asking window already left out); negative counts as
    /// 0.</param>
    /// <param name="lines">The close lines; the base's own jobs line is left out
    /// (<see cref="IsBaseJobsLine"/>).</param>
    /// <param name="askingWindow"><see langword="true"/> when a window asks: the windows title says "other"
    /// (<see cref="BaseTexts.OtherWindows"/>); <see langword="false"/> for an agent, which has no window of its own
    /// (<see cref="BaseTexts.Windows"/>).</param>
    /// <returns>The sections; empty when nothing else is affected.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<CloseSection> SectionsOf(BaseTexts texts, IReadOnlyList<string> jobItems,
        IReadOnlyList<string> agentNames,
        int windows, IReadOnlyList<CloseImpactLine> lines, bool askingWindow)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(jobItems);
        ArgumentNullException.ThrowIfNull(agentNames);
        ArgumentNullException.ThrowIfNull(lines);
        List<CloseSection> sections = [];

        // The kinds the base knows, each only when something of it is affected.
        if (jobItems.Count > 0)
        {
            sections.Add(new CloseSection(JobsKind, jobItems.Count, texts.CloseRunningJobs(jobItems.Count), texts
                .JobsCancelled, jobItems));
        }

        if (agentNames.Count > 0)
        {
            sections.Add(new CloseSection(AgentsKind, agentNames.Count, texts.Agents(agentNames.Count), texts
                .AgentConnectionsClose, agentNames));
        }

        if (windows > 0)
        {
            string title = askingWindow
                ? texts.OtherWindows(windows)
                : texts.Windows(windows);
            sections.Add(new CloseSection(WindowsKind, windows, title, texts.WindowsClose, []));
        }

        // The close lines grouped by their group in the order of the first line of each; the jobs section already names
        // the jobs.
        List<(string Group, List<string> Texts)> groups = [];
        foreach (CloseImpactLine line in lines)
        {
            if (IsBaseJobsLine(line))
            {
                continue;
            }

            // A handful of groups: a linear search, no dictionary.
            int index = groups.Count - 1;
            while (index >= 0 && !string.Equals(groups[index].Group, line.Group, StringComparison.Ordinal))
            {
                index--;
            }

            if (index < 0)
            {
                groups.Add((line.Group, [line.Text]));
            }
            else
            {
                groups[index].Texts.Add(line.Text);
            }
        }

        foreach ((string group, List<string> groupTexts) in groups)
        {
            sections.Add(new CloseSection(CloseLineKind, groupTexts.Count, group, string.Join(_Separator, groupTexts),
                []));
        }

        return sections;
    }

    /// <summary>Whether a close line is the base's own line of the running jobs, which the jobs section replaces with
    /// names and a
    /// consequence. It stays in <see cref="AppExitResult.Affected"/>.</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="true"/> for the group <c>Jobs</c> with the sentence
    /// <c>1 running job will be stopped.</c> or
    /// <c>{n} running jobs will be stopped.</c>.</returns>
    /// <remarks>
    /// Sync: <c>CoreBuilder._RunningJobs</c> of NetworkInspector.BaseApp.Core writes that line. A line of another owner
    /// in the
    /// group <c>Jobs</c> with another sentence stays a section of its own.</remarks>
    internal static bool IsBaseJobsLine(CloseImpactLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return string.Equals(line.Group, "Jobs", StringComparison.Ordinal)
            && (string.Equals(line.Text, "1 running job will be stopped.", StringComparison.Ordinal)
                || line.Text.EndsWith(" running jobs will be stopped.", StringComparison.Ordinal));
    }

    /// <summary>The entries of the running jobs (pending ones included, as the base's jobs line counts them), in the
    /// manager's order:
    /// the job's kind and name as the Jobs page titles it, then its instance, for example
    /// <c>sample.job.count · Count to 0 1 Front
    /// door</c>.</summary>
    /// <param name="jobs">The jobs snapshot.</param>
    /// <param name="targets">The target instances, for the instance names.</param>
    /// <returns>One entry per running or pending job; empty when none runs.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<string> JobItems(IReadOnlyList<JobSnapshot> jobs, TargetRegistry targets)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(targets);
        List<string> items = [];
        foreach (JobSnapshot job in jobs)
        {
            if (job.State is not (JobState.Running or JobState.Pending))
            {
                continue;
            }

            string title = JobsPage.TitleOf(job);
            items.Add(MessagesPage.InstanceOf(job.Request.Instance) is { } instance
                ? title + " " + InstanceName(targets, instance)
                : title);
        }

        return items;
    }

    /// <summary>The stated names of the connected agent clients, oldest connection first.</summary>
    /// <param name="agents">The agent client rows.</param>
    /// <returns>The names; empty when no agent is connected.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="agents"/> is null.</exception>
    internal static IReadOnlyList<string> AgentNames(IReadOnlyList<AgentClientItem> agents)
    {
        ArgumentNullException.ThrowIfNull(agents);
        string[] names = new string[agents.Count];
        for (int index = 0; index < names.Length; index++)
        {
            names[index] = agents[index].Name;
        }

        return names;
    }

    /// <summary>The name of an instance as its badge shows it: the id and the display name, for example
    /// <c>1 Front door</c>; the
    /// instance text <c>counter:1</c> when the instance no longer exists (every existing instance has a display name),
    /// so the entry
    /// still says which instance it was.</summary>
    /// <param name="targets">The target instances.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="targets"/> is null.</exception>
    internal static string InstanceName(TargetRegistry targets, TargetInstanceId instance)
    {
        ArgumentNullException.ThrowIfNull(targets);
        return targets.TryGetFace(instance, out InstanceFace? face)
            ? instance.Instance + " " + face.Name
            : instance.ToString();
    }

    #endregion

    #region Lost edits

    /// <summary>The unapplied edits per Settings tab: the tabs whose rows hold a pending value, each with its count and
    /// first key.</summary>
    /// <param name="rows">The setting rows of every scope (<see cref="SettingsService.Read"/> without
    /// narrowing).</param>
    /// <param name="texts">The texts of the tab names.</param>
    /// <param name="targets">The target instances, for the names of instance tabs.</param>
    /// <returns>One entry per tab with edits, in the order of the rows; empty when nothing waits for Apply.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>Invariant: <see cref="SettingsService.Read"/> answers the rows scope by scope in the tab order of the
    /// Settings page, so
    /// the rows of one scope are adjacent and a change of scope starts the next tab. A row counts when it carries a
    /// pending value, the
    /// same test as the tab mark of the Settings page (<see cref="SettingsService.EditedCount"/>); the count and the
    /// first key come
    /// from the one read, so they cannot disagree.</remarks>
    internal static IReadOnlyList<CloseLost> LostEdits(IReadOnlyList<SettingRow> rows, BaseTexts texts,
        TargetRegistry targets)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(targets);
        List<CloseLost> lost = [];
        SettingScopeId? scope = null;
        int count = 0;
        string firstKey = string.Empty;
        foreach (SettingRow row in rows)
        {
            if (row.PendingText is null)
            {
                continue;
            }

            // A new scope closes the tab before it.
            if (scope != row.Scope)
            {
                _AddTab(lost, scope, count, firstKey, texts, targets);
                scope = row.Scope;
                count = 0;
                firstKey = row.Key;
            }

            count++;
        }

        _AddTab(lost, scope, count, firstKey, texts, targets);
        return lost;
    }

    /// <summary>Adds the entry of one tab once its rows are counted; nothing before the first edited row.</summary>
    /// <param name="lost">The entries.</param>
    /// <param name="scope">The tab, or null before the first edited row.</param>
    /// <param name="count">Its edited rows.</param>
    /// <param name="firstKey">Its first edited key.</param>
    /// <param name="texts">The texts of the tab names.</param>
    /// <param name="targets">The target instances.</param>
    private static void _AddTab(List<CloseLost> lost, SettingScopeId? scope, int count, string firstKey,
        BaseTexts texts, TargetRegistry targets)
    {
        if (scope is { } tab)
        {
            lost.Add(new CloseLost(tab.ToString(), TabName(tab, texts, targets), count, firstKey));
        }
    }

    /// <summary>The name a Settings tab shows: <c>Application</c>, <c>Profile</c>, or the instance's badge
    /// text.</summary>
    /// <param name="scope">The tab's scope.</param>
    /// <param name="texts">The texts.</param>
    /// <param name="targets">The target instances.</param>
    /// <returns>The name, for example <c>1 Front door</c>; the scope text for a scope kind without an
    /// instance.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <remarks>
    /// Sync: <c>SettingsPage._TabTitle</c> and the instance badge of the tab (<c>InstanceBadge.razor</c>).
    /// </remarks>
    internal static string TabName(SettingScopeId scope, BaseTexts texts, TargetRegistry targets)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(targets);
        if (scope == SettingScopeId.Application)
        {
            return texts.ApplicationTab;
        }

        if (scope == SettingScopeId.Profile)
        {
            return texts.ProfileTab;
        }

        return scope.Instance is { } instance
            ? InstanceName(targets, new TargetInstanceId(scope.Kind, instance))
            : scope.ToString();
    }

    #endregion

    #region Saved list

    /// <summary>What the base saves and restores at the next start: the open page, the dashboard layout (when layout
    /// persistence is enabled), the heights of the details panels (the UI state file), the applied settings, and the
    /// appearance (the profile).</summary>
    /// <param name="texts">The texts.</param>
    /// <param name="layoutPersistence">Whether dashboard layout persistence is enabled.</param>
    /// <returns>The entries in that order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="texts"/> is null.</exception>
    /// <remarks>
    /// Sync: <c>UiStateFile</c> of NetworkInspector.BaseApp.Core (what it writes) and the profile settings; no window
    /// position
    /// is restored, so none is listed.</remarks>
    internal static IReadOnlyList<string> SavedList(BaseTexts texts, bool layoutPersistence = true)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return layoutPersistence
            ? [texts.SavedOpenPage, texts.SavedDashboardLayout, texts.SavedDetailsHeights, texts.SavedAppliedSettings,
                texts.SavedAppearance]
            : [texts.SavedOpenPage, texts.SavedDetailsHeights, texts.SavedAppliedSettings, texts.SavedAppearance];
    }

    #endregion
}
