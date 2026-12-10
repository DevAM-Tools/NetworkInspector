// Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for
// license information.

namespace NetworkInspector.BaseApp.Core;

/// <summary>
/// The trust-boundary limits of a base application: the closing work, commands, messages, the log file, agents, agent
/// access, the user interface,
/// the license inventory, and the job texts windows and agents read, plus the borrowed plugin and job limits in
/// <see cref="All"/>.
/// Immutable static data; thread-safe.
/// </summary>
/// <remarks>
/// Every limit is one <see cref="LimitDefinition"/> with a finite default for the reference machine (8 logical
/// processors, 16 GB),
/// a hard range, <c>off</c> allowed, and seven texts. Every limit is an application setting: the end user changes it on
/// the
/// Settings page, with the command <c>settings.set</c>, or for one run with <c>--set</c>. Enforcing code reads the live
/// holder
/// that the application settings manager returns for the key. Durations are milliseconds, sizes are bytes.
/// <para>Architecture: docs/architecture.md § BaseApp.Core.</para>
/// </remarks>
/// <seealso cref="PluginLimits"/>
/// <seealso cref="JobsLimits"/>
public static class BaseAppLimits
{
    #region Units

    /// <summary>One kibibyte in bytes.</summary>
    private const long _KiB = 1L << 10;

    /// <summary>One mebibyte in bytes.</summary>
    private const long _MiB = 1L << 20;

    /// <summary>One gibibyte in bytes.</summary>
    private const long _GiB = 1L << 30;

    /// <summary>One tebibyte in bytes.</summary>
    private const long _TiB = 1L << 40;

    /// <summary>One second in milliseconds, the base unit of <see cref="LimitUnits.Duration"/>.</summary>
    private const long _Second = 1_000;

    /// <summary>One hour in milliseconds.</summary>
    private const long _Hour = 3_600_000;

    #endregion

    #region Application

    /// <summary>The longest time one piece of closing work may run when the application ends.</summary>
    /// <remarks>Threat: a plugin's closing work that never returns keeps the application from ending (the process hangs
    /// at exit).
    /// Value: 5 s, 1 s to 10 min, off allowed. Configurable by the end user (Settings page, settings.set, --set).
    /// Secure by default:
    /// plugin code is not under the user's control. A hit leaves that piece running, names it with the hit sentence as
    /// one Warning,
    /// and the shutdown goes on. Residual risk: a piece that was left keeps its task until the process ends.</remarks>
    /// <seealso cref="ClosingWorkRegistry"/>
    public static LimitDefinition AppClosingWait { get; } = new("app.closingWait", LimitUnits.Duration, 5 * _Second, _Second, 10 * 60
        * _Second,
        new LimitTexts(
            Title: "Closing wait",
            Description: "How long one piece of closing work may run when the application ends.",
            Reason: "A plugin's closing work that never returns would keep the application from ending.",
            Benefit: "The application ends in a known time.",
            SmallerValues: "At 1 s a closing work that saves a large file may be cut short.",
            LargerValues: "At 10 min a hanging plugin holds the end for ten minutes.",
            OffEffect: "Closing work may hold the end of the application forever."));

    #endregion

    #region Commands

    /// <summary>The most commands that wait in the queue of one target.</summary>
    /// <remarks>Threat: a client floods one target with commands and the queue fills the memory. Value: 1,000, 1 to
    /// 1,000,000,
    /// off allowed. Configurable by the end user (Settings page, settings.set, --set). Secure by default: commands come
    /// from
    /// agents and other clients. A hit refuses the command with <c>LimitExceeded</c> and the hit sentence.</remarks>
    public static LimitDefinition CommandsQueuePerTarget { get; } = new("commands.queuePerTarget", LimitUnits.Count, 1_000, 1, 1_000_000,
        new LimitTexts(
            Title: "Waiting commands per target",
            Description: "The most commands that wait in the queue of one target before a new one is refused.",
            Reason: "A client could send commands to one target faster than they run, and the waiting queue would fill the memory.",
            Benefit: "A flood of commands is refused with a clear answer while the commands already waiting still run.",
            SmallerValues: "At 10 an eleventh command for a busy target is refused until one of the ten has run.",
            LargerValues: "At 100,000 a stuck target can hold 100,000 waiting commands and their parameters in memory.",
            OffEffect: "Every command waits, and a flood of commands for a stuck target grows the memory without end."));

    /// <summary>The largest parameters of one command, in UTF-8 bytes of their JSON form.</summary>
    /// <remarks>Threat: a hostile agent sends one command whose parameters fill the memory before they are read. Value:
    /// 1 MiB,
    /// 1 KiB to 1 GiB, off allowed. Configurable by the end user. Secure by default: parameters come from agents. A hit
    /// refuses the
    /// command before its parameters are parsed.</remarks>
    public static LimitDefinition CommandsParametersSize { get; } = new("commands.parametersSize", LimitUnits.Bytes, _MiB, _KiB, _GiB,
        new LimitTexts(
            Title: "Largest command parameters",
            Description: "The largest parameters one command may carry, measured as UTF-8 bytes of their JSON form.",
            Reason: "A hostile agent could send one command whose parameters fill the memory before they are read.",
            Benefit: "Oversized commands are refused before they are parsed, so one request cannot exhaust the memory.",
            SmallerValues: "At 4 KiB a command with a 10 KiB text parameter is refused.",
            LargerValues: "At 256 MiB one command can make the application hold 256 MiB of parameters while it parses them.",
            OffEffect: "Commands of any size are parsed, and one huge command can use all memory."));

    /// <summary>The most entries the in-memory command log keeps.</summary>
    /// <remarks>Threat: many commands grow the command log without end. Value: 1,000, 10 to 1,000,000, off allowed.
    /// Configurable
    /// by the end user. Secure by default: memory. A hit removes the oldest entry and is reported once per
    /// run.</remarks>
    public static LimitDefinition CommandsLogEntries { get; } = new("commands.logEntries", LimitUnits.Count, 1_000, 10, 1_000_000,
        new LimitTexts(
            Title: "Command log entries",
            Description: "The most entries the command log keeps; the oldest entry leaves first.",
            Reason: "Every command adds an entry, so a long run with many commands would grow the log in memory without end.",
            Benefit: "The newest commands stay visible while the memory of the log stays bounded.",
            SmallerValues: "At 10 only the last ten commands stay in the command log.",
            LargerValues: "At 100,000 the log keeps 100,000 entries of up to the entry size each in memory.",
            OffEffect: "The command log keeps every entry and grows for as long as the application runs."));

    /// <summary>The largest command log entry, in UTF-8 bytes of its parameter and result texts.</summary>
    /// <remarks>Threat: commands with large parameters make each log entry large. Value: 4 KiB, 256 B to 1 MiB, off
    /// allowed.
    /// Configurable by the end user. Secure by default: memory. A hit shortens the entry's texts with a visible
    /// mark.</remarks>
    public static LimitDefinition CommandsLogEntrySize { get; } = new("commands.logEntrySize", LimitUnits.Bytes, 4 * _KiB, 256, _MiB,
        new LimitTexts(
            Title: "Largest command log entry",
            Description: "The largest texts one command log entry keeps; longer texts are shortened with a visible mark.",
            Reason: "Commands with large parameters or results would make every log entry large and multiply the memory of the log.",
            Benefit: "The log shows what a command did without holding its whole payload.",
            SmallerValues: "At 256 B a command with a 1 KiB parameter text shows only its first 256 bytes in the log.",
            LargerValues: "At 1 MiB a full log of 1,000 entries can hold about 1 GB.",
            OffEffect: "Every log entry keeps its full texts, and large commands multiply the memory of the log."));

    /// <summary>The largest command journal file before the journal continues in the next file.</summary>
    /// <remarks>Threat: a long run journals commands until the disk is full. Value: 10 MiB, 64 KiB to 1 TiB, off
    /// allowed.
    /// Configurable by the end user. Secure by default: disk. A hit continues the journal in a new file.</remarks>
    public static LimitDefinition CommandsJournalFileSize { get; } = new("commands.journalFileSize", LimitUnits.Bytes, 10 * _MiB, 64 * _KiB,
        _TiB,
        new LimitTexts(
            Title: "Largest journal file",
            Description: "The largest command journal file; the journal continues in a new file before a line would pass it.",
            Reason: "A long run that journals many commands would write one file that grows until the disk is full.",
            Benefit: "Journal files stay small enough to read and replay, and old files can be removed.",
            SmallerValues: "At 64 KiB the journal starts a new file after about 300 ordinary commands.",
            LargerValues: "At 10 GiB a single journal file can take 10 GiB of disk.",
            OffEffect: "The journal stays in one file that grows for as long as commands are journaled."));

    /// <summary>The most command journal files kept in the journal folder.</summary>
    /// <remarks>Threat: rotation without deletion fills the disk with journal files. Value: 5, 1 to 1,000, off allowed.
    /// Configurable by the end user. Secure by default: disk. A hit deletes the oldest file and is reported once per
    /// run.</remarks>
    public static LimitDefinition CommandsJournalFiles { get; } = new("commands.journalFiles", LimitUnits.Count, 5, 1, 1_000,
        new LimitTexts(
            Title: "Journal files kept",
            Description: "The most command journal files the journal folder keeps; the oldest file is deleted first.",
            Reason: "Without a bound, every rotation would add a file and the journal folder would fill the disk.",
            Benefit: "The disk use of the journal stays bounded while the newest commands stay replayable.",
            SmallerValues: "At 1 only the current journal file is kept and older commands cannot be replayed.",
            LargerValues: "At 500 with 10 MiB files the journal can take about 5 GB of disk.",
            OffEffect: "Every journal file is kept, and the folder grows until the disk is full."));

    /// <summary>The longest journal line that a replay reads.</summary>
    /// <remarks>Threat: a hostile or damaged journal holds one huge line that fills the memory at replay. Value: 1 MiB,
    /// 1 KiB to
    /// 1 GiB, off allowed. Configurable by the end user. Secure by default: the journal file can be edited by others. A
    /// hit stops
    /// the replay at that line and names the line number.</remarks>
    public static LimitDefinition CommandsJournalLineSize { get; } = new("commands.journalLineSize", LimitUnits.Bytes, _MiB, _KiB, _GiB,
        new LimitTexts(
            Title: "Longest journal line",
            Description: "The longest line of a command journal that a replay reads.",
            Reason: "A hostile or damaged journal could hold one huge line that fills the memory when it is replayed.",
            Benefit: "A replay reads each line with bounded memory and stops with the line number at an oversized line.",
            SmallerValues: "At 4 KiB a journaled command with 10 KiB of parameters stops the replay.",
            LargerValues: "At 256 MiB one damaged line can make the replay hold 256 MiB.",
            OffEffect: "A replay reads lines of any length, and one huge line can use all memory."));

    #endregion

    #region Messages

    /// <summary>The size of the message ring: the most entries the message list keeps; a new entry replaces the
    /// oldest.</summary>
    /// <remarks>Threat: a plugin or an agent emits different messages in a loop (memory flood through the hub). Value:
    /// 10,000,
    /// 10 to 10,000,000, off allowed. Configurable by the end user (Settings page, settings.set, --set). Secure by
    /// default: the
    /// list cannot outgrow it. There is no rate limit on purpose: every message is accepted, and the ring keeps the
    /// newest.
    /// A hit refuses nothing: the oldest entry leaves, counted in <see cref="MessageCounts.Removed"/>, with one Warning
    /// per run
    /// naming this key.</remarks>
    public static LimitDefinition MessagesEntries { get; } = new("messages.entries", LimitUnits.Count, 10_000, 10, 10_000_000,
        new LimitTexts(
            Title: "Messages kept",
            Description: "The size of the message list: when it is full, each new message replaces the oldest one. The list also "
                + "remembers at most this many deleted messages, so one that arrives again is marked new.",
            Reason: "A plugin or an agent in a loop could emit or delete different messages without end and fill the memory.",
            Benefit: "Every message is accepted at any rate, and the list never holds more than this many entries or remembered "
                + "deletions.",
            SmallerValues: "At 1,000 a burst of 5,000 different messages keeps the newest 1,000 and counts the rest as removed.",
            LargerValues: "At 1,000,000 the list keeps more history and can take several hundred megabytes during a flood.",
            OffEffect: "The list keeps every message and every deletion and grows until the memory runs out."));

    /// <summary>The longest message text the list keeps, in UTF-8 bytes; the log file keeps the full text.</summary>
    /// <remarks>Threat: a plugin or an agent emits huge texts that fill the message list. Value: 64 KiB, 256 B to 16
    /// MiB, off
    /// allowed. Configurable by the end user. Secure by default: memory. A hit shortens the shown text with
    /// <c>… (shortened)</c>; the log file keeps the full text.</remarks>
    public static LimitDefinition MessagesTextSize { get; } = new("messages.textSize", LimitUnits.Bytes, 64 * _KiB, 256, 16 * _MiB,
        new LimitTexts(
            Title: "Longest message text",
            Description: "The longest message text the message list keeps; a longer text is shortened there and kept whole in the log file.",
            Reason: "A plugin or an agent could emit messages with huge texts, and the message list would hold all of them in memory.",
            Benefit: "The list stays light and readable while the log file keeps every text in full.",
            SmallerValues: "At 256 B a stack trace of 2 KiB shows only its first 256 bytes in the list.",
            LargerValues: "At 16 MiB a full list of 10,000 entries can hold about 160 GB in the worst case.",
            OffEffect: "The list keeps every text whole, and huge texts multiply the memory of the list."));

    #endregion

    #region Log

    /// <summary>The largest log file before the log continues in the next file.</summary>
    /// <remarks>Threat: a long run writes one log file until the disk is full. Value: 10 MiB, 64 KiB to 1 TiB, off
    /// allowed.
    /// Configurable by the end user. Secure by default: disk. A hit continues the log in <c>{stem}.{n}.log</c>; a line
    /// is never
    /// split.</remarks>
    public static LimitDefinition LogFileSize { get; } = new("log.fileSize", LimitUnits.Bytes, 10 * _MiB, 64 * _KiB, _TiB,
        new LimitTexts(
            Title: "Largest log file",
            Description: "The largest log file; the log continues in a new file before a line would pass it.",
            Reason: "A long run that logs a lot would write one file that grows until the disk is full.",
            Benefit: "Log files stay small enough to open and send, and old files can be removed.",
            SmallerValues: "At 64 KiB the log starts a new file after about 600 ordinary lines.",
            LargerValues: "At 10 GiB a single log file can take 10 GiB of disk.",
            OffEffect: "The log stays in one file that grows for as long as the application runs."));

    /// <summary>The most log files of this application kept in the log folder, across starts.</summary>
    /// <remarks>Threat: an application started daily fills the disk with logs of earlier runs. Value: 5, 1 to 1,000,
    /// off allowed.
    /// Configurable by the end user. Secure by default: disk. A hit deletes the oldest file of an ended process first,
    /// then this
    /// process's own oldest file, never a file of another running process; reported once per run.</remarks>
    public static LimitDefinition LogFiles { get; } = new("log.files", LimitUnits.Count, 5, 1, 1_000,
        new LimitTexts(
            Title: "Log files kept",
            Description: "The most log files of this application the log folder keeps across starts; the oldest files of ended runs go first.",
            Reason: "Every start and every rotation adds a log file, so an application started daily would fill the disk with old logs.",
            Benefit: "The disk use of the logs stays bounded while the newest runs stay readable.",
            SmallerValues: "At 1 only the current log file is kept and the log of the previous run is deleted at the next start.",
            LargerValues: "At 500 with 10 MiB files the logs can take about 5 GB of disk.",
            OffEffect: "Every log file is kept, and the log folder grows with every start until the disk is full."));

    #endregion

    #region Agent

    /// <summary>The largest agent request body.</summary>
    /// <remarks>Threat: a local client sends a request body that fills the memory. Value: 4 MiB, 1 KiB to 1 GiB, off
    /// allowed.
    /// Configurable by the end user. Secure by default: requests come from other programs. A hit refuses the
    /// request.</remarks>
    public static LimitDefinition AgentRequestSize { get; } = new("agent.requestSize", LimitUnits.Bytes, 4 * _MiB, _KiB, _GiB,
        new LimitTexts(
            Title: "Largest agent request",
            Description: "The largest request body an agent may send.",
            Reason: "A local program could send one request body so large that reading it fills the memory.",
            Benefit: "Oversized requests are refused before they are read in full.",
            SmallerValues: "At 4 KiB a command call with 10 KiB of parameters is refused.",
            LargerValues: "At 512 MiB one request can make the application read 512 MiB.",
            OffEffect: "Requests of any size are read, and one huge request can use all memory."));

    /// <summary>The longest time one agent request may take to arrive and be answered.</summary>
    /// <remarks>Threat: a slow client keeps connections open and holds resources. Value: 30 s, 1 s to 1 h, off allowed.
    /// Configurable by the end user. Secure by default: connection hold. A hit ends the request.</remarks>
    public static LimitDefinition AgentRequestTime { get; } = new("agent.requestTime", LimitUnits.Duration, 30 * _Second, _Second, _Hour,
        new LimitTexts(
            Title: "Longest agent request",
            Description: "The longest time one agent request may take from its first byte to its answer.",
            Reason: "A slow or stalled client could keep requests open and hold connections and threads without end.",
            Benefit: "Stalled requests end, so their connections are free for other agents.",
            SmallerValues: "At 1 s a request that waits 2 s for a long command result ends without its answer.",
            LargerValues: "At 30 min a stalled client can hold a connection for half an hour.",
            OffEffect: "Requests may take any time, and stalled clients hold connections without end."));

    /// <summary>The most agent connections open at one time.</summary>
    /// <remarks>Threat: a local program opens connections in a loop and exhausts the host. Value: 32, 1 to 10,000, off
    /// allowed.
    /// Configurable by the end user. Secure by default: resources. A hit makes a new connection wait
    /// (agent.connectionWait).</remarks>
    public static LimitDefinition AgentConnections { get; } = new("agent.connections", LimitUnits.Count, 32, 1, 10_000,
        new LimitTexts(
            Title: "Agent connections",
            Description: "The most agent connections the application serves at one time; further connections wait for a free one.",
            Reason: "A local program could open connections in a loop and exhaust the threads and sockets of the application.",
            Benefit: "The application keeps serving its window and its agents however many connections a program opens.",
            SmallerValues: "At 2 a third agent waits until one of the two finishes.",
            LargerValues: "At 5,000 a program can hold 5,000 connections and their buffers open.",
            OffEffect: "Every connection is served at once, and a flood of connections can exhaust the host."));

    /// <summary>The longest time a new connection waits for a free connection slot.</summary>
    /// <remarks>Threat: waiting clients pile up while every slot is busy. Value: 10 s, 1 ms to 1 h (the duration unit
    /// refuses a
    /// minimum of 0), off allowed. Configurable by the end user. Secure by default: resources. A hit refuses the
    /// connection.</remarks>
    public static LimitDefinition AgentConnectionWait { get; } = new("agent.connectionWait", LimitUnits.Duration, 10 * _Second, 1, _Hour,
        new LimitTexts(
            Title: "Agent connection wait",
            Description: "The longest time a new agent connection waits for a free slot before it is refused.",
            Reason: "While every connection slot is busy, waiting clients would pile up and hold resources without end.",
            Benefit: "A busy application answers waiting clients with a clear refusal instead of keeping them forever.",
            SmallerValues: "At 1 ms a connection that finds every slot busy is refused at once.",
            LargerValues: "At 30 min a waiting client stays connected for half an hour.",
            OffEffect: "New connections wait without end for a free slot."));

    /// <summary>The most rows one agent read returns.</summary>
    /// <remarks>Threat: an agent reads a huge list in one request. Value: 1,000, 1 to 1,000,000, off allowed.
    /// Configurable by the
    /// end user. Secure by default: memory. A hit returns a page and a cursor for the rest.</remarks>
    public static LimitDefinition AgentPageRows { get; } = new("agent.pageRows", LimitUnits.Count, 1_000, 1, 1_000_000,
        new LimitTexts(
            Title: "Rows per agent read",
            Description: "The most rows one agent read returns; the answer carries a cursor for the next page.",
            Reason: "An agent could read a list of millions of rows in one request and make the application build a huge answer.",
            Benefit: "Large lists are read page by page with bounded memory per request.",
            SmallerValues: "At 10 an agent needs 100 reads for a list of 1,000 rows.",
            LargerValues: "At 500,000 one read can build an answer of 500,000 rows.",
            OffEffect: "One read returns every row, and a huge list builds a huge answer."));

    /// <summary>The largest data of one agent read, in bytes of the answer.</summary>
    /// <remarks>Threat: rows with large values make one page huge. Value: 1 MiB, 4 KiB to 1 GiB, off allowed.
    /// Configurable by the
    /// end user. Secure by default: memory. A hit ends the page early and returns a cursor.</remarks>
    public static LimitDefinition AgentPageDataSize { get; } = new("agent.pageDataSize", LimitUnits.Bytes, _MiB, 4 * _KiB, _GiB,
        new LimitTexts(
            Title: "Largest agent read",
            Description: "The largest answer one agent read builds; the page ends early and carries a cursor for the rest.",
            Reason: "Rows with large values could make one page of rows huge even within the row limit.",
            Benefit: "Each answer stays within a bounded size whatever the rows hold.",
            SmallerValues: "At 4 KiB a page of rows with 1 KiB texts ends after four rows.",
            LargerValues: "At 512 MiB one read can build an answer of 512 MiB.",
            OffEffect: "A page is bounded by its row count only, and large rows can build a huge answer."));

    /// <summary>The most connected agent clients the list of connected agents shows at one time.</summary>
    /// <remarks>Threat: a local program opens many connections and grows the list in memory. Value: 1,000, 1 to
    /// 1,000,000, off
    /// allowed. Configurable by the end user. Secure by default: memory. A hit serves the client unlisted and counts
    /// it, with one
    /// Warning per run of refusals; no row is evicted.</remarks>
    public static LimitDefinition AgentClientsListed { get; } = new("agent.clientsListed", LimitUnits.Count, 1_000, 1, 1_000_000,
        new LimitTexts(
            Title: "Listed agent clients",
            Description: "The most connected agent clients the list of connected agents shows at one time.",
            Reason: "A local program could open many connections and grow the list of connected agents in memory.",
            Benefit: "The list stays small however many connections a program keeps open, and clients over the limit are still served and counted.",
            SmallerValues: "At 10 an eleventh connected agent is served but not listed until a listed one disconnects.",
            LargerValues: "At 100,000 the list can take about 20 MB while a program keeps that many connections open.",
            OffEffect: "Every connected agent is listed, and the list grows with every connection a program keeps open."));

    #endregion

    #region Access

    /// <summary>The time a start link stays valid after it was created.</summary>
    /// <remarks>Threat: a stolen start link is replayed later. Value: 60 s, 5 s to 1 h, off allowed. Configurable by
    /// the end user.
    /// Secure by default: replay window. A hit refuses the link.</remarks>
    public static LimitDefinition AccessStartLinkLifetime { get; } = new("access.startLinkLifetime", LimitUnits.Duration, 60 * _Second, 5
        * _Second, _Hour,
        new LimitTexts(
            Title: "Start link lifetime",
            Description: "How long a start link that opens the application in a browser stays valid after it was created.",
            Reason: "A start link that leaks (browser history, a screen share) could be used later by someone else.",
            Benefit: "A leaked start link is useless after a short time.",
            SmallerValues: "At 5 s a browser that takes 10 s to start finds the link expired.",
            LargerValues: "At 30 min a leaked link opens the application for half an hour.",
            OffEffect: "A start link stays valid for as long as the application runs."));

    #endregion

    #region User interface

    /// <summary>The most popups open at one time.</summary>
    /// <remarks>Threat: an agent opens popups in a loop and floods the window. Value: 32, 1 to 1,000, off allowed.
    /// Configurable by
    /// the end user. Secure by default: UI and memory. A hit refuses the new popup.</remarks>
    public static LimitDefinition UiPopupsOpen { get; } = new("ui.popupsOpen", LimitUnits.Count, 32, 1, 1_000,
        new LimitTexts(
            Title: "Open popups",
            Description: "The most popups the application keeps open at one time; a further popup is refused.",
            Reason: "An agent could open popups in a loop and flood the window and the memory.",
            Benefit: "The window stays usable however many popups an agent asks for.",
            SmallerValues: "At 1 a second popup is refused while the first one is open.",
            LargerValues: "At 500 an agent can stack 500 popups over the window.",
            OffEffect: "Every popup opens, and an agent in a loop can flood the window."));

    /// <summary>The most widgets on the dashboard.</summary>
    /// <remarks>Threat: an agent adds widgets in a loop. Value: 64, 1 to 10,000, off allowed. Configurable by the end
    /// user. Secure
    /// by default: UI and memory. A hit refuses the new widget.</remarks>
    public static LimitDefinition UiWidgets { get; } = new("ui.widgets", LimitUnits.Count, 64, 1, 10_000,
        new LimitTexts(
            Title: "Dashboard widgets",
            Description: "The most widgets the dashboard holds; a further widget is refused.",
            Reason: "An agent could add widgets in a loop, and each widget renders and refreshes.",
            Benefit: "The dashboard stays responsive however many widgets an agent asks for.",
            SmallerValues: "At 4 a fifth widget is refused until one is removed.",
            LargerValues: "At 5,000 the dashboard can render and refresh 5,000 widgets.",
            OffEffect: "Every widget is added, and a loop can make the dashboard unusable."));

    /// <summary>The most rows one copy places on the clipboard.</summary>
    /// <remarks>Threat: a copy of a huge list builds a huge text. Value: 10,000, 1 to 10,000,000, off allowed.
    /// Configurable by the
    /// end user. Secure by default: memory. A hit copies nothing and shows the hit sentence (never a cut
    /// copy).</remarks>
    public static LimitDefinition UiCopyRows { get; } = new("ui.copyRows", LimitUnits.Count, 10_000, 1, 10_000_000,
        new LimitTexts(
            Title: "Rows per copy",
            Description: "The most rows one copy places on the clipboard; a larger selection is not copied.",
            Reason: "A copy of a list with millions of rows would build one huge text in memory and on the clipboard.",
            Benefit: "A copy stays fast and bounded, and the person learns why a huge selection was not copied.",
            SmallerValues: "At 100 a copy of 1,000 selected rows is refused.",
            LargerValues: "At 5,000,000 one copy can build a text of several gigabytes.",
            OffEffect: "A copy takes every selected row, and a huge selection can use all memory."));

    /// <summary>The largest clipboard text one paste reads.</summary>
    /// <remarks>Threat: a paste of a huge clipboard text fills the memory. Value: 1 MiB, 1 KiB to 1 GiB, off allowed.
    /// Configurable
    /// by the end user. Secure by default: memory. A hit refuses the paste.</remarks>
    public static LimitDefinition UiClipboardReadSize { get; } = new("ui.clipboardReadSize", LimitUnits.Bytes, _MiB, _KiB, _GiB,
        new LimitTexts(
            Title: "Largest clipboard read",
            Description: "The largest clipboard text one paste reads; a larger text is refused.",
            Reason: "Another program could leave a huge text on the clipboard, and a paste would read it whole into memory.",
            Benefit: "A paste stays fast and bounded whatever another program put on the clipboard.",
            SmallerValues: "At 1 KiB a paste of a 2 KiB filter text is refused.",
            LargerValues: "At 512 MiB one paste can read 512 MiB into memory.",
            OffEffect: "A paste reads the clipboard whole, and a huge text can use all memory."));

    /// <summary>The most entries one folder listing of the file browser reads.</summary>
    /// <remarks>Threat: a folder with millions of entries is listed whole. Value: 10,000, 100 to 10,000,000, off
    /// allowed.
    /// Configurable by the end user. Secure by default: memory and time. A hit refuses the listing with
    /// <c>LimitExceeded</c> and the
    /// hit sentence; nothing is cut.</remarks>
    public static LimitDefinition UiFileListEntries { get; } = new("ui.fileListEntries", LimitUnits.Count, 10_000, 100, 10_000_000,
        new LimitTexts(
            Title: "Entries per folder listing",
            Description: "The most entries one folder listing reads; a larger folder is refused.",
            Reason: "A folder with millions of entries would take long to list and fill the memory with names.",
            Benefit: "Folder listings stay fast, and a huge folder is refused before it fills memory.",
            SmallerValues: "At 100 a folder of 500 files is refused.",
            LargerValues: "At 5,000,000 one listing can hold 5,000,000 names in memory.",
            OffEffect: "Every entry is listed, and a huge folder can stall the listing and use much memory."));

    /// <summary>The longest time one drive access, folder listing, or file-browser path check may wait.</summary>
    /// <remarks>Threat: an unreachable drive, sleeping disk, or stalled network share freezes the file browser or
    /// command pipeline indefinitely. Value: 30 s, 1 s to 5 min, off allowed. Configurable by the end user (Settings
    /// page, settings.set, --set); applies immediately. Secure by default: OS file calls can stall beyond user
    /// patience. A hit abandons the blocked OS call off the UI thread and fails with <c>LimitExceeded</c> and the hit
    /// sentence. Residual risk: an abandoned OS call keeps one bounded worker slot until the operating system
    /// returns.</remarks>
    public static LimitDefinition UiFileListTimeout { get; } = new("ui.fileListTimeout", LimitUnits.Duration,
        30 * _Second, _Second, 5 * 60 * _Second,
        new LimitTexts(
            Title: "File browser access timeout",
            Description: "The longest time one drive lookup, folder listing, or file-browser path check may wait before it is refused.",
            Reason: "An unreachable drive, sleeping disk, or stalled network share could otherwise freeze the file browser and command handling.",
            Benefit: "The application stays responsive and reports a clear timeout sentence instead of hanging.",
            SmallerValues: "At 1 s a slow network share or waking external drive may time out before answering.",
            LargerValues: "At 5 min a stalled drive lookup can wait five minutes before reporting a timeout.",
            OffEffect: "Drive lookups and folder listings wait without a timeout and may stay pending until the operating system returns."));

    /// <summary>The largest UI state file that is read at start.</summary>
    /// <remarks>Threat: a damaged or hostile state file fills the memory at start. Value: 4 MiB, 64 KiB to 1 GiB, off
    /// allowed.
    /// Configurable by the end user; read once at start (Restart). Secure by default: memory. A hit ignores the file
    /// with a
    /// Warning and starts with the default state.</remarks>
    public static LimitDefinition UiStateFileSize { get; } = new("ui.stateFileSize", LimitUnits.Bytes, 4 * _MiB, 64 * _KiB, _GiB,
        new LimitTexts(
            Title: "Largest UI state file",
            Description: "The largest file of saved UI state that is read at start; a larger file is ignored with a warning.",
            Reason: "A damaged or edited state file could be huge, and reading it at start would fill the memory.",
            Benefit: "A broken state file costs a warning and the default layout, never the start.",
            SmallerValues: "At 64 KiB a state file with many saved lists is ignored at start.",
            LargerValues: "At 512 MiB the start can read 512 MiB of state.",
            OffEffect: "The state file is read whole at any size."));

    /// <summary>The most reads of one list that run at the same time.</summary>
    /// <remarks>Threat: fast scrolling starts a read per visible page and floods the source. Value: 4, 1 to 64, off
    /// allowed.
    /// Configurable by the end user. Secure by default: source load. A hit queues the read.</remarks>
    public static LimitDefinition UiListReadsParallel { get; } = new("ui.listReadsParallel", LimitUnits.Count, 4, 1, 64,
        new LimitTexts(
            Title: "Parallel list reads",
            Description: "The most reads of one list that run at the same time; further reads wait. Cancelled reads that still run "
                + "do not count, up to as many again.",
            Reason: "Fast scrolling could start a read for every page passed and flood the source of the list.",
            Benefit: "A list scrolls smoothly while its source handles a bounded number of reads.",
            SmallerValues: "At 1 every page waits for the one before it while the person scrolls.",
            LargerValues: "At 64 fast scrolling can run 64 reads of one source at once.",
            OffEffect: "Every read runs at once, and fast scrolling can flood the source."));

    /// <summary>The largest dashboard layout document one import reads, from a file, the clipboard, or the command
    /// <c>dashboard.import</c>.</summary>
    /// <remarks>Threat: a layout document comes from another person, and a huge one (by mistake or on purpose) is read
    /// whole into
    /// memory and parsed. Value: 1 MiB, 16 KiB to 256 MiB, off allowed; a dashboard of 64 widgets with ordinary states
    /// is a few
    /// dozen KiB, so the default leaves more than 4 times the largest ordinary document. Configurable by the end user
    /// (Settings
    /// page, settings.set, --set); applies at the next import. Secure by default: documents come from other people. A
    /// hit refuses
    /// the import with the hit sentence (measured size, limit, key) before any byte is parsed, and the dashboard stays
    /// as it is; an
    /// export larger than the limit says so. Residual risk: with the limit off one import can use the memory of the
    /// whole
    /// document.</remarks>
    public static LimitDefinition UiLayoutImportSize { get; } = new("ui.layoutImportSize", LimitUnits.Bytes, _MiB, 16 * _KiB, 256 * _MiB,
        new LimitTexts(
            Title: "Largest layout import",
            Description: "The largest dashboard layout document one import reads, from a file, the clipboard, or a command; a larger "
                + "document is refused.",
            Reason: "A layout document comes from another person, and a huge one would be read whole into memory.",
            Benefit: "An import stays fast and bounded whatever document someone passes on.",
            SmallerValues: "At 16 KiB a layout of 64 widgets with large states is refused.",
            LargerValues: "At 128 MiB one import can read 128 MiB into memory.",
            OffEffect: "A layout document is read whole at any size, and a huge one can use all memory."));

    /// <summary>The longest filter pattern (a regular expression of the filter mode Pattern) of the Messages, Jobs, and
    /// Commands
    /// pages and of the agent reads <c>messages.list</c>, <c>jobs.list</c>, and <c>commands.log</c>, in characters
    /// (UTF-16
    /// units).</summary>
    /// <remarks>Threat: a pattern comes from an agent or from a window's stored filter, and building a regular
    /// expression costs time
    /// and memory that grow with the pattern (denial of service); matching is linear in time whatever the pattern
    /// (<see cref="Commands.TextMatcher"/>). Value: 1,024 characters, 16 to 65,536, off allowed; a hand-written pattern
    /// rarely passes
    /// 256 characters, so the default leaves 4 times that. Configurable by the end user (Settings page, settings.set,
    /// --set); read
    /// at each new filter. Secure by default: agents are untrusted callers. A hit refuses the pattern with the hit
    /// sentence (measured
    /// length, limit, key): an agent read answers <c>InvalidParameters</c> naming <c>text</c>, a page names it under
    /// the field and
    /// hides nothing. The literal modes keep their display bound of 1,000 characters instead. Residual risk: with the
    /// limit off one
    /// huge pattern can take seconds and much memory to build.</remarks>
    public static LimitDefinition UiFilterPatternSize { get; } = new("ui.filterPatternSize", LimitUnits.Count, 1_024, 16, 65_536,
        new LimitTexts(
            Title: "Longest filter pattern",
            Description: "The longest pattern (regular expression) a list filter or an agent read accepts; a longer pattern is refused "
                + "and named, and the list stays unfiltered.",
            Reason: "Building a pattern costs time and memory that grow with its length, and a pattern can come from an agent.",
            Benefit: "A filter stays quick to build whatever pattern a person or an agent types.",
            SmallerValues: "At 16 the pattern ^port \\d+ is taken (18 characters) is refused.",
            LargerValues: "At 65,536 one pattern can take a noticeable time and many megabytes to build.",
            OffEffect: "A pattern of any length is built, and a huge one can stall the filter and use much memory."));

    #endregion

    #region Licenses

    /// <summary>The largest license inventory of the application that is read.</summary>
    /// <remarks>Threat: a damaged inventory resource fills the memory when it is read. Value: 16 MiB, 64 KiB to 1 GiB,
    /// off allowed.
    /// Configurable by the end user; read once at start (Restart). Secure by default: memory. A hit refuses the
    /// inventory and
    /// names the limit.</remarks>
    public static LimitDefinition LicensesInventorySize { get; } = new("licenses.inventorySize", LimitUnits.Bytes, 16 * _MiB, 64 * _KiB, _GiB,
        new LimitTexts(
            Title: "Largest license inventory",
            Description: "The largest license inventory of the application that is read.",
            Reason: "A damaged inventory resource could be huge, and reading it would fill the memory.",
            Benefit: "A broken inventory is refused with a clear sentence instead of stalling the start.",
            SmallerValues: "At 64 KiB an application with 100 packages and their license texts cannot list its licenses.",
            LargerValues: "At 512 MiB the start can read 512 MiB of license texts.",
            OffEffect: "The inventory is read whole at any size."));

    #endregion

    #region Jobs

    /// <summary>The longest status, description, or failure text of a job that windows and agents read, counted in
    /// Unicode scalar values; forwarded from <see cref="JobsLimits.TextLength"/>.</summary>
    public static LimitDefinition JobsTextLength => JobsLimits.TextLength;

    #endregion

    #region Catalog

    /// <summary>The 31 limits this class declares, in register order.</summary>
    private static readonly LimitDefinition[] _Own =
    [
        AppClosingWait, CommandsQueuePerTarget, CommandsParametersSize, CommandsLogEntries, CommandsLogEntrySize,
            CommandsJournalFileSize,
        CommandsJournalFiles, CommandsJournalLineSize, MessagesEntries, MessagesTextSize, LogFileSize, LogFiles,
            AgentRequestSize,
        AgentRequestTime, AgentConnections, AgentConnectionWait, AgentPageRows, AgentPageDataSize, AgentClientsListed,
        AccessStartLinkLifetime, UiPopupsOpen, UiWidgets, UiCopyRows, UiClipboardReadSize, UiFileListEntries,
            UiFileListTimeout, UiStateFileSize,
        UiListReadsParallel, UiLayoutImportSize, UiFilterPatternSize, LicensesInventorySize,
    ];

    /// <summary>Every limit of a base application: the plugin limits of the loader, the 31 of this class, and the five
    /// job limits, in the order of the register docs/limits/base-app.md.</summary>
    /// <remarks>
    /// Sync: docs/limits/base-app.md (one row per definition) and the key list of BaseAppLimitsTests.
    /// </remarks>
    public static IReadOnlyList<LimitDefinition> All { get; } = [.. PluginLimits.All, .. _Own, .. JobsLimits.All];

    /// <summary>How each definition of <see cref="All"/> registers in the application settings: Restart for values read
    /// once at
    /// start (<c>plugins.metadataSize</c>, <c>ui.stateFileSize</c>, <c>licenses.inventorySize</c>), Immediate for the
    /// others.</summary>
    internal static IReadOnlyList<(LimitDefinition Definition, SettingActivation Activation)> Registrations { get; } =
        _BuildRegistrations();

    /// <summary>Pairs every definition of <see cref="All"/> with its activation.</summary>
    /// <returns>One pair per definition, in the order of <see cref="All"/>.</returns>
    private static (LimitDefinition, SettingActivation)[] _BuildRegistrations()
    {
        // Cold path: runs once in the type initializer.
        (LimitDefinition, SettingActivation)[] pairs = new (LimitDefinition, SettingActivation)[All.Count];
        for (int index = 0; index < pairs.Length; index++)
        {
            LimitDefinition definition = All[index];
            bool restart = ReferenceEquals(definition, PluginLimits.MetadataSize) || ReferenceEquals(definition,
                UiStateFileSize)
                || ReferenceEquals(definition, LicensesInventorySize);
            pairs[index] = (definition, restart
                ? SettingActivation.Restart
                : SettingActivation.Immediate);
        }

        return pairs;
    }

    #endregion

    #region Hit sentence

    /// <summary>The change hint of every base limit: the three ways a user changes it.</summary>
    /// <param name="definition">The limit that was hit.</param>
    /// <returns>A sentence that ends with a period, as <see cref="LimitMessages.HitMessage"/> requires.</returns>
    internal static string ChangeHint(LimitDefinition definition) =>
        Invariant($"Change it on the Settings page, with the command settings.set, or for one run with --set {definition.Key}=<value>.");

    /// <summary>The one sentence of a hit: what happened, the limit in effect with its unit, the key, and the base
    /// change hint.
    /// Public because the web package (REST, MCP, shell) reports hits of base limits with the same sentence.</summary>
    /// <param name="definition">The limit that was hit (a base limit or any other definition the application
    /// shows).</param>
    /// <param name="eventText">What happened with the measured value, for example
    /// <c>The parameters are 1.0 MiB</c>.</param>
    /// <param name="effective">The value in effect when the hit happened.</param>
    /// <returns>The sentence for a <c>LimitExceeded</c> answer, a message, or a log line.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> or <paramref name="eventText"/> is
    /// null.</exception>
    public static string HitMessage(LimitDefinition definition, string eventText, LimitValue effective)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(eventText);
        return definition.HitMessage(eventText, effective, ChangeHint(definition));
    }

    /// <summary>The hit sentence of a live holder: reads its value once and calls the overload above.</summary>
    /// <param name="limit">The live holder that was hit; its current value is the limit in effect.</param>
    /// <param name="eventText">What happened with the measured value.</param>
    /// <returns>The hit sentence.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limit"/> or <paramref name="eventText"/> is
    /// null.</exception>
    public static string HitMessage(Limit limit, string eventText)
    {
        ArgumentNullException.ThrowIfNull(limit);
        return HitMessage(limit.Definition, eventText, limit.Value);
    }

    #endregion
}

/// <summary>Fires once per run for one degrading limit, so the first trim is reported and later trims stay silent.
/// Thread-safe: one <see cref="Interlocked"/> exchange.</summary>
internal sealed class LimitNotice
{
    /// <summary>0 until the first trim, then 1 for the rest of the run.</summary>
    private int _Fired;

    /// <summary>Claims the one report of this run.</summary>
    /// <returns><see langword="true"/> for the first caller only.</returns>
    internal bool TryFire() => Interlocked.Exchange(ref _Fired, 1) == 0;
}
