<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — One log file per process start, bounded across starts

**Status:** accepted

**Context:** A base application can run several times at once with one settings folder (a desktop window and a tool verb, two
windows). Lines of two processes written into one file interleave or tear without a cross-process lock, and a lock makes every
log line of every instance wait for the others. An application started daily also leaves the logs of earlier runs behind, so a
bound per run alone lets the folder grow without end.

**Decision:** Each process start writes its own file `{settings folder name}-{UTC yyyyMMdd-HHmmss}-{process id}.log` in
`<settings folder>/logs`, continued in `….1.log`, `….2.log` before a line would pass `log.fileSize`; a line is never split.
`log.files` bounds the files of the application in the folder across starts: at open and after every rotation the oldest files
of processes that no longer run are deleted first, then this process's own oldest files, never the file being written and never
a file of another running process. The process id in the file name decides what is deletable; doubt (access denied) keeps a
file. The first deletion of a run is one Warning; every deletion is one Info line in the log.

**Rejected:** One shared file with a cross-process lock — every line of every instance waits for the lock, and a crashed holder
blocks the others · Deleting by age alone — a long-running instance would lose its own file · A lock file per instance — one more
file to leak after a crash.

**Consequences:** No line of two processes mixes, and no writer ever waits for another process. A reused process id keeps an old
file longer; while several instances run, their files together may exceed `log.files` until one of them ends. Reading the log of
one run means opening its files only.

**Enforced in:** `LogFile` in [LogFile.cs](../../NetworkInspector.BaseApp.Core/Messages/LogFile.cs), `ProcessLiveness` in the same
file.
