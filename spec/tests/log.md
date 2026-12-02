# Tests — Log

Cards that prove the log file and the diagnostic logging bridge.

### TEST-LOG-FILE

- **Proves:** REQ-LOG-FILE
- **Class:** concurrency
- **Layer:** integration
- **Content:** Run with [NotInParallel]. Two processes on the same settings folder, each with `log.fileSize` at 64 KiB, emit 10,000 distinct messages each through `MessageHub.Emit` per round, after one warm-up round, in three measured rounds, and record the longest single call per round. Every line of every file below `logs/` is a whole line that starts with a UTC time, the files of each process rotate to `.1.log` at 64 KiB, and in the best measured round no emit call took longer than 1 ms (a disk-blocked emitter is slow in every round; one preemption by other test modules is not). Catches mixed or torn lines between processes, a missing rotation, or an emitter blocked by disk writes.
- **Out:** dropped lines (TEST-LOG-FILE-DROPPED); at, over, and off per limit (TEST-LOG-LIMIT-FILE-BYTES, TEST-LOG-LIMIT-FILES)
- **State:** active · **Status:** ✅

### TEST-LOG-FILE-DROPPED

- **Proves:** REQ-LOG-FILE
- **Class:** error
- **Layer:** unit
- **Content:** A `LogFile` whose writer thread is held by a test stream that blocks until released receives lines until its bounded channel is full and 50 more. `Dropped` is 50, no `Write` call blocked, and after the release the next written line reports `50 lines lost` exactly once. Catches a blocking emitter, silently lost lines, or a loss reported on every line.
- **State:** active · **Status:** ✅

### TEST-LOG-LIMIT-FILE-BYTES

- **Proves:** REQ-LOG-FILE
- **Class:** boundary
- **Layer:** unit
- **Content:** With `log.fileSize` at 64 KiB, lines are written until the current file holds exactly 65,536 bytes; the next line goes to `.1.log` and the first file stays at 65,536 bytes with no line split across files, and the new file's first line names `log.fileSize`. With the limit `off`, 200 KiB stay in one file. Catches unbounded file growth, an off-by-one rotation, or a line split by rotation.
- **State:** active · **Status:** ✅

### TEST-LOG-LIMIT-FILES

- **Proves:** REQ-LOG-FILE
- **Class:** boundary
- **Layer:** unit
- **Content:** With `log.files` at 2 and `log.fileSize` at 64 KiB, enough lines for two files of one running process leave two files of the stem; one more rotation deletes that process's oldest, leaves two, and the next line names `log.files` and 2. Files of an ended process (its process id is not running) are deleted oldest first until the folder holds at most 2 files at the next start, and the one Warning of the run names `log.files`. Files of a process that still runs, and files of another name stem, stay untouched even when the folder then holds more than 2; with the limit `off` five rotations leave six files. Catches unbounded disk use across starts, or deletion of a running instance's log.
- **State:** active · **Status:** ✅

### TEST-LOG-SWITCH

- **Proves:** REQ-LOG-SWITCH
- **Class:** happy
- **Layer:** integration
- **Content:** The sample runs with default settings; `settings.read` shows `log.level` Warning. After `settings.set` and `settings.apply` of `log.level` Debug over REST, one `GET /api/status` writes a Debug line with a `Microsoft.AspNetCore` category to the log file. After `log.fileEnabled` is set to false and applied, five more requests and one emitted message add no line, all without a restart. Catches a switch that needs a restart, a wrong default, or a log file that keeps writing when off.
- **Out:** level `off` and Error to Information thresholds are code tests of `BaseLoggerProvider`
- **State:** active · **Status:** ✅

### TEST-LOG-DIAGNOSTIC

- **Proves:** REQ-LOG-DIAGNOSTIC
- **Class:** happy
- **Layer:** integration
- **Content:** With `log.level` Information, the sample's counter reaches 3 and logs `Counter changed to 3` through `ILogger<SampleCounter>` at Information. The log file holds one line with level Information, category `SampleCounter`, and text `Counter changed to 3`; a Debug line logged by the same logger is absent. Catches application or plugin logging that bypasses the log file, a lost category, or an ignored level.
- **Out:** secrets (TEST-LOG-DIAGNOSTIC-SECRETS)
- **State:** active · **Status:** ✅

### TEST-LOG-DIAGNOSTIC-SECRETS

- **Proves:** REQ-LOG-DIAGNOSTIC
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** With `log.level` Debug and the access token on, REST requests are sent with `Authorization: Bearer <token>`, with the token as a query value, and with a start link `/start?key=…`. No log file line contains the token or the start key. Catches framework request logging that writes credentials to disk.
- **State:** active · **Status:** ✅
