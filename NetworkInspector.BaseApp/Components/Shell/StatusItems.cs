// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Components.Shell;

/// <summary>The state a status bar item shows as a colored dot before its text; <see cref="None"/> shows no
/// dot.</summary>
/// <remarks>Sync: the <c>data-state</c> values of <c>StatusBar.razor</c> and their colors in <c>Styles/shell.css</c>
/// (<c>.ni-status-dot</c>).</remarks>
public enum StatusState : byte
{
    /// <summary>No state: no dot.</summary>
    None,

    /// <summary>Waiting for work (muted).</summary>
    Idle,

    /// <summary>Working (the busy color).</summary>
    Busy,

    /// <summary>Following a live source (the accent color).</summary>
    Live,

    /// <summary>Healthy (the success color).</summary>
    Ok,

    /// <summary>Needs attention (the busy color).</summary>
    Warning,

    /// <summary>Failed (the failure color).</summary>
    Error,
}

/// <summary>What one status bar item shows now: a text, an optional icon, a state, and an optional tooltip. Information
/// only: the
/// item never reacts to a click or a key.</summary>
/// <param name="Text">The shown text, one line; a text wider than the item's room ends with an ellipsis. Rendered as
/// text, never as
/// markup.</param>
/// <param name="Icon">An icon name of <see cref="Icons"/> or an application icon, or null for none; an unknown name
/// shows the neutral
/// icon and one Warning.</param>
/// <param name="State">The state dot; <see cref="StatusState.None"/> shows none.</param>
/// <param name="Tooltip">The tooltip on hover, keyboard focus, and long press, or null for none; rendered as
/// text.</param>
/// <example><code>
/// new StatusValue(Invariant($"Counter {value}"), Icons.Hash, Tooltip: "The sample counter's value")
/// </code></example>
/// <seealso cref="StatusItem"/>
public sealed record StatusValue(string Text, string? Icon = null, StatusState State = StatusState.None,
    string? Tooltip = null)
{
    /// <summary>The shown text.</summary>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    public string Text { get; init; } = Text ?? throw new ArgumentNullException(nameof(Text));
}

/// <summary>A declared status bar item: an id, a priority, and the function that reads what it shows. The handle the
/// declaration
/// returns; <see cref="Refresh"/> asks every window to read the item again.</summary>
/// <remarks>
/// <para>Created by <see cref="ShellBuilder.AddStatusItem"/> or <see cref="WebPluginBuilder.AddStatusItem"/>. Each
/// window reads the
/// item on its dispatcher (at most ten times per second, after a <see cref="Refresh"/>, a language change, or a change
/// of the base
/// sources), so the read function runs on several threads at once when several windows are open: it must be thread-safe
/// and cheap
/// (no I/O, no waiting). It returns null to hide the item; an exception leaves the item out in every window for the
/// rest of the run,
/// with one Error per item that names it.</para>
/// <para>Thread-safe and immutable: <see cref="Refresh"/> may be called from any thread at any rate. Primitive: the
/// refresh is one
/// delegate call into the shell contributions, whose subscribers are the windows' lock-free refresh coalescers. Cost:
/// no allocation
/// per <see cref="Refresh"/>.</para>
/// <para>
/// Sync: the id rule and the priority range in <c>NetworkInspector.BaseApp/README.md</c> § Shell (Status bar).
/// </para>
/// </remarks>
/// <example><code>
/// StatusItem counter = builder.Shell.AddStatusItem("sample.counter", 400,
///     () =&gt; new StatusValue(Invariant($"Counter {service.Value}"), Tooltip: "The sample counter's value"));
/// service.Changed += (_, _) =&gt; counter.Refresh();
/// </code></example>
/// <seealso cref="StatusValue"/>
/// <seealso cref="BaseStatusItems"/>
public sealed class StatusItem
{
    #region Rules

    /// <summary>The longest id.</summary>
    internal const int MaxIdLength = 64;

    /// <summary>The lowest priority.</summary>
    internal const int MinPriority = 0;

    /// <summary>The highest priority.</summary>
    internal const int MaxPriority = 1000;

    /// <summary>The characters of an id: lower-case letters, digits, dot, underscore, hyphen.</summary>
    private static readonly SearchValues<char> _IdCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789._-");

    /// <summary>The problem of an id, or null when it follows the rule (1 to 64 characters of
    /// <c>[a-z0-9._-]</c>).</summary>
    /// <param name="id">The id; null is a problem.</param>
    /// <returns>The sentence, or null.</returns>
    internal static string? CheckId(string? id) => id is { Length: > 0 and <= MaxIdLength } && !id.AsSpan()
        .ContainsAnyExcept(_IdCharacters)
        ? null
        : Invariant($"A status item id has 1 to {MaxIdLength} characters of a-z, 0-9, dot, underscore, and hyphen: '{WebMessages.Clip(id ?? string.Empty)}'.");

    #endregion

    #region Declaration

    /// <summary>The refresh of every window (the shell contributions' signal).</summary>
    private readonly Action _Signal;

    /// <summary>Creates a declared item after checking it.</summary>
    /// <param name="id">1 to 64 characters of <c>[a-z0-9._-]</c>.</param>
    /// <param name="priority">0 to 1000; a higher priority stays visible longer and shows further left.</param>
    /// <param name="read">Reads what the item shows now, or null to hide it.</param>
    /// <param name="owner">The application owner or the unique plugin name.</param>
    /// <param name="ownerName">The name shown in messages: the application's display name, the plugin's UI name, or the
    /// base.</param>
    /// <param name="signal">Asks every window to read the items again.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The id breaks its rule.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The priority is outside 0 to 1000.</exception>
    internal StatusItem(string id, int priority, Func<StatusValue?> read, string owner, string ownerName, Action signal)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(ownerName);
        ArgumentNullException.ThrowIfNull(signal);
        if (CheckId(id) is { } problem)
        {
            throw new ArgumentException(problem, nameof(id));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(priority, MinPriority);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(priority, MaxPriority);
        Id = id;
        Priority = priority;
        Read = read;
        Owner = owner;
        OwnerName = ownerName;
        _Signal = signal;
    }

    /// <summary>The item id, unique in the status bar; the <c>data-status</c> hook of its element.</summary>
    public string Id { get; }

    /// <summary>0 to 1000: the bar drops the lowest priorities first where the items do not fit, and orders the items
    /// by priority,
    /// highest first (ties by declaration order).</summary>
    internal int Priority { get; }

    /// <summary>Reads what the item shows now, or null to hide it; runs on a window's dispatcher.</summary>
    internal Func<StatusValue?> Read { get; }

    /// <summary>The application owner or the unique plugin name.</summary>
    internal string Owner { get; }

    /// <summary>The name shown in messages: the source of the item's one Error.</summary>
    internal string OwnerName { get; }

    #endregion

    #region Refresh

    /// <summary>Asks every window to read the item again: the bar of each window reads all its items at most ten times
    /// per second,
    /// so any number of calls in a burst costs at most one read per window and tenth of a second. Any thread; never
    /// blocks.</summary>
    /// <remarks>Before the item is published (a plugin's staged item) or after the last window closed, the call does
    /// nothing
    /// visible.</remarks>
    public void Refresh() => _Signal();

    #endregion
}

/// <summary>The ids of the base's status items, each of which an application may hide with
/// <see cref="ShellBuilder.HideStatusItem"/>: activity (<c>idle</c> or <c>busy</c>), running jobs (<c>1 job</c>,
/// <c>2 jobs</c>;
/// none while no job runs), connected agents (<c>1 agent</c>, the clients in its tooltip; none while no agent is
/// connected), the
/// active profile, and the language of the windows (<c>EN</c>).</summary>
/// <remarks>Priorities: activity 900, jobs 800, agents 700, profile 600, language 500; an application's own items
/// normally take 400.
/// The base items follow their sources through the bar's own subscriptions (jobs, agent clients, profiles) and re-read
/// on a
/// language change. Sync: <c>NetworkInspector.BaseApp/README.md</c> § Shell (Status bar).</remarks>
/// <seealso cref="StatusItem"/>
public static class BaseStatusItems
{
    #region Ids

    /// <summary><c>busy</c> while a job is pending or running, else <c>idle</c>.</summary>
    public const string Activity = "base.activity";

    /// <summary>The number of pending and running jobs; hidden at 0.</summary>
    public const string Jobs = "base.jobs";

    /// <summary>The number of connected agents (listed and unlisted), the clients in its tooltip; hidden at
    /// 0.</summary>
    public const string Agents = "base.agents";

    /// <summary>The active profile's name.</summary>
    public const string Profile = "base.profile";

    /// <summary>The language code of the windows, upper-cased (<c>EN</c>, <c>DE</c>).</summary>
    public const string Language = "base.language";

    /// <summary>The five ids, highest priority first.</summary>
    internal static ImmutableArray<string> All { get; } = [Activity, Jobs, Agents, Profile, Language];

    /// <summary>Whether an id names a base item.</summary>
    /// <param name="id">The id.</param>
    /// <returns><see langword="true"/> for one of the five ids.</returns>
    internal static bool IsBase(string id) => All.Contains(id, StringComparer.Ordinal);

    #endregion

    #region Declaration

    /// <summary>Declares the base items the application did not hide; called once by
    /// <see cref="BaseApplicationBuilder.Build"/>.</summary>
    /// <param name="shell">The application's shell builder (it skips hidden ids).</param>
    /// <param name="web">The registrations whose composition and agent parts the reads use once the run
    /// started.</param>
    internal static void Declare(ShellBuilder shell, WebRegistrations web)
    {
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(web);
        BaseStatusReads reads = new(web);
        shell.AddBaseStatusItem(Activity, 900, reads.Activity);
        shell.AddBaseStatusItem(Jobs, 800, reads.Jobs);
        shell.AddBaseStatusItem(Agents, 700, reads.Agents);
        shell.AddBaseStatusItem(Profile, 600, reads.Profile);
        shell.AddBaseStatusItem(Language, 500, reads.Language);
    }

    #endregion
}

/// <summary>The read functions of the base status items over the run's composition and agent parts; each returns null
/// before the
/// run composed (no window exists then).</summary>
/// <param name="web">The registrations of the run.</param>
/// <remarks>Thread-safe: every read goes to thread-safe parts (the job list, the agent client list, the live profile
/// settings) and
/// keeps no state of its own besides the lazily created <see cref="Appearance"/>, whose race creates an equal instance
/// at worst.
/// Cost: one job-list snapshot or one client-list copy per read, at most ten reads per second and window.</remarks>
internal sealed class BaseStatusReads(WebRegistrations web)
{
    /// <summary>The profile appearance of the composition, once read.</summary>
    private Appearance? _Appearance;

    /// <summary>The base texts and the appearance of the run, or false before the composition exists.</summary>
    /// <param name="composition">The composition.</param>
    /// <param name="texts">The base texts in the profile language.</param>
    /// <param name="appearance">The appearance.</param>
    /// <returns><see langword="true"/> once the run composed.</returns>
    private bool _TryContext([NotNullWhen(true)] out CoreComposition? composition, [NotNullWhen(
        true)] out BaseTexts? texts,
        [NotNullWhen(true)] out Appearance? appearance)
    {
        composition = web.Composition;
        if (composition is null)
        {
            texts = null;
            appearance = null;
            return false;
        }

        appearance = Volatile.Read(ref _Appearance);
        if (appearance is null)
        {
            appearance = new Appearance(composition);
            Volatile.Write(ref _Appearance, appearance);
        }

        texts = composition.Texts.Get<BaseTexts>(appearance.Language);
        return true;
    }

    /// <summary><c>busy</c> (state Busy) while a job is pending or running, else <c>idle</c> (state Idle).</summary>
    /// <returns>The value, or null before the run composed.</returns>
    internal StatusValue? Activity()
    {
        if (!_TryContext(out CoreComposition? composition, out BaseTexts? texts, out _))
        {
            return null;
        }

        return BaseBadges.RunningJobs(composition) > 0
            ? new StatusValue(texts.StatusBusy, null, StatusState.Busy, texts.StatusActivityTip)
            : new StatusValue(texts.StatusIdle, null, StatusState.Idle, texts.StatusActivityTip);
    }

    /// <summary><c>1 job</c> or <c>{n} jobs</c> (pending and running); null at 0.</summary>
    /// <returns>The value, or null.</returns>
    internal StatusValue? Jobs()
    {
        if (!_TryContext(out CoreComposition? composition, out BaseTexts? texts, out _))
        {
            return null;
        }

        int running = BaseBadges.RunningJobs(composition);
        return running == 0
            ? null
            : new StatusValue(texts.RunningJobs(running), Icons.Jobs, StatusState.None, texts.RunningJobsTip);
    }

    /// <summary><c>1 agent</c> or <c>{n} agents</c> (listed and unlisted), with a tooltip that lists
    /// <c>surface · name</c> per listed
    /// client and a line for the unlisted ones; null at 0 and before the session started.</summary>
    /// <returns>The value, or null.</returns>
    /// <remarks>Security: the client names are untrusted text (cleaned by <see cref="AgentClients"/>: control and
    /// format characters
    /// replaced, at most 100 characters); the tooltip renders them as text, never as markup. The tooltip lists at most
    /// <c>agent.clientsListed</c> rows, and the tooltip display bounds what shows.</remarks>
    internal StatusValue? Agents()
    {
        if (!_TryContext(out _, out BaseTexts? texts, out _) || web.Agents is not { } agents)
        {
            return null;
        }

        int unlisted = agents.Clients.Unlisted;
        IReadOnlyList<AgentClientItem> clients = agents.Clients.Read();
        int count = clients.Count + unlisted;
        if (count == 0)
        {
            return null;
        }

        // One line per listed client under the title, then the unlisted ones as one line: nothing is cut silently.
        StringBuilder tip = new(texts.ConnectedAgentsTitle, 64 * (clients.Count + 2));
        foreach (AgentClientItem client in clients)
        {
            _ = tip.Append('\n').Append(texts.Word(client.Surface.ToString().ToLowerInvariant())).Append(" · ").Append(client
                .Name);
        }

        if (unlisted > 0)
        {
            _ = tip.Append('\n').Append(texts.UnlistedAgents(unlisted));
        }

        return new StatusValue(texts.ConnectedAgents(count), Icons.Commands, StatusState.None, tip.ToString());
    }

    /// <summary>The active profile's name, with the tooltip <c>Profile</c>.</summary>
    /// <returns>The value, or null before the run composed.</returns>
    internal StatusValue? Profile() => _TryContext(out CoreComposition? composition, out BaseTexts? texts, out _)
        ? new StatusValue(composition.Profiles.Active, Icons.Profile, StatusState.None, texts.StatusProfileTip)
        : null;

    /// <summary>The profile language every window follows, upper-cased (<c>EN</c>), with the tooltip
    /// <c>Language</c>.</summary>
    /// <returns>The value, or null before the run composed.</returns>
    /// <remarks>The read has no window: it reads <c>ui.language</c> of the active profile, which every window
    /// shows.</remarks>
    internal StatusValue? Language() => _TryContext(out _, out BaseTexts? texts, out Appearance? appearance)
        ? new StatusValue(appearance.Language.ToUpperInvariant(), null, StatusState.None, texts.StatusLanguageTip)
        : null;
}
