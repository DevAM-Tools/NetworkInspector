<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Reference — Jobs

Exact types, state machine, validation rules, error model, progress snapshot rules, limits catalog, and reader-side
display text bounding of `NetworkInspector.Jobs`.

## Error model

Expected refusals return `bool` (`false`) with an immutable `JobFailure(JobFailureCode Code, string Message)` carrying a
culture-independent invariant English single-line message (no line breaks or secrets). Programming contract errors (null
arguments, out-of-range cancel reason or wait, mismatched `LimitDefinition`) throw standard `ArgumentException` /
`ArgumentNullException` / `ArgumentOutOfRangeException`.

### `JobFailureCode`

| Code | When returned | Canonical single-line `Message` |
|------|---------------|---------------------------------|
| `NotFound` | `TryCancel` or `TryRemove` for an ID not in the active or ended list | `Job <id> does not exist.` |
| `AlreadyEnded` | `TryCancel` on a `Completed`, `Cancelled`, or `Failed` job | `Job <id> (<UiName>) has already ended: <state>` |
| `StillRunning` | `TryRemove` on a `Pending` or `Running` job | `Job <id> (<UiName>) is still <state>; cancel it and wait for its end first.` |
| `NotAccepting` | `TryStart` / `TryStartBlocking` after `StopAllAsync` or `DisposeAsync` stopped accepting | `The job manager is stopping and starts no new jobs.` |
| `LimitExceeded` | Starting a job would exceed `jobs.maxQueued` while `jobs.maxActive` is full | Standard invariant English `LimitMessages.HitMessage` sentence for `jobs.maxQueued` (using the configured change hint or `JobsLimits.ChangeHint`) |
| `InvalidRequest` | `JobRequest` breaks a validation rule | Single-line rule description naming the invalid field |

Lowercase state words: `pending`, `running`, `completed`, `cancelled`, `failed`.

## Request validation

Validated at start entry before issuing a `JobId`, allocating a `CancellationTokenSource`, or mutating manager state:

| Field | Required | Rules |
|-------|----------|-------|
| `UiName` | Yes | `1..=200` Unicode scalar values (`Rune`s); not whitespace-only; forbids `Cc` controls, `U+2028`, `U+2029`, bidi controls (`U+202A`–`U+202E`, `U+2066`–`U+2069`), and unpaired UTF-16 surrogates |
| `Description` | Yes (non-null; `""` allowed) | Allows `\r` and `\n`; forbids all other `Cc` controls, `U+2028`, `U+2029`, bidi controls, and unpaired UTF-16 surrogates |
| `Kind` | Yes | Same single-line `1..=200` scalar rule as `UiName` |
| `Owner` | Yes | Same single-line `1..=200` scalar rule as `UiName` |
| `CountUnit` | Optional (`string?`) | When non-null: same single-line `1..=200` scalar rule as `UiName` |
| `Instance` | Optional (`string?`) | When non-null: ASCII `kind:instance` — `kind` is `[a-z][a-z0-9]{0,63}`, one `:`, `instance` is `[A-Za-z0-9._-]{1,128}` |

## Lifecycle state machine and FIFO queue

`JobId`: strictly increasing 64-bit integer starting at `1`, allocated atomically inside the `JobListState`
compare-exchange only when a start is accepted (never consumed on `InvalidRequest`, `NotAccepting`, or `LimitExceeded`).

`JobState` transitions are strictly forward-only:

1. `Pending` → `Running`: atomically reserves an active slot when `RunningSlots < jobs.maxActive` and `Queued` is empty,
   or appends to the FIFO `Queued` list (staying `Pending` and cancellable without invoking work); raising
   `jobs.maxActive` live promotes waiting FIFO jobs ahead of newly submitted starts, while lowering `jobs.maxActive` or
   `jobs.maxQueued` live never cancels existing running or queued jobs; as active jobs end (or fail thread creation),
   queued jobs dispatch automatically in FIFO order outside any lock.
2. `Pending` → `Cancelled`: cancelled before dispatch, inside an inline `Changed` handler, while waiting in the FIFO
   queue, or during `StopAllAsync`/`DisposeAsync`; `Started` stays `null`, `Elapsed` stays `TimeSpan.Zero`, and work is
   never invoked.
3. `Running` → `Completed`: work returned cleanly; `EndReason` is `Completed` unless an earlier cancel reason was
   recorded (first requested reason wins).
4. `Running` → `Cancelled`: work threw `OperationCanceledException` while `Cancellation.IsCancellationRequested` is
   `true`; `EndReason` is the first requested cancel reason.
5. `Running` → `Failed`: work threw any other exception (or `OperationCanceledException` when not cancelled), or
   dedicated thread creation failed; `EndReason` is always `JobEndReason.Failed` and `FailureReason` is sanitized to a
   single trimmed line replacing `Cc`, `U+2028`, `U+2029`, bidi controls, and unpaired surrogates with spaces.

`JobSnapshot` exposes `Id`, `Request`, `State`, `EndReason` (`JobEndReason.None` while `Pending`/`Running`, even when
`IsCancelRequested` is `true`), `Created`, `Started`, `Ended`, `FailureReason`, `Progress`, `IsCancelRequested`, and
monotonic `Elapsed` (`TimeSpan.Zero` while `Pending` or cancelled before running, live monotonic duration while
`Running`, frozen at job end).

## Progress reporting

- `JobProgress` uses a 64-bit even/odd seqlock (with 32-bit-safe `Interlocked.Read`/`Interlocked.Exchange` fallback) so
  numeric updates (`AddCount`, `SetCount`, `SetFraction`) are lock-free and allocate zero bytes, and reads capture
  `Count`, `Total`, `Fraction`, `StartTimestamp`, and `EndTimestamp` together consistently.
- `SetFraction` ignores all non-finite values (`NaN`, `+Infinity`, `-Infinity`) without overwriting the prior fraction
  and clamps finite values to `[0.0, 1.0]`.
- Writes after a job has ended are ignored; progress updates never bump `JobManager.Version` and never raise `Changed`.

## Snapshot ordering, version, and notifications

- `Read()` returns snapshots with `Pending` and `Running` jobs first in ascending `JobId` order, followed by ended jobs
  newest first.
- `Version` increments by `1` on job add, `Pending → Running`, first cancel request of a `Running` job (setting
  `IsCancelRequested = true` and raising `Changed` once; repeated cancels of the same running job do not bump `Version`
  or raise `Changed` again), retirement to ended, `TryRemove`, non-empty `RemoveEnded`, and first stop-accepting.
- `Changed` and `LimitHit` (fired once per manager life on the first `jobs.endedKept` trim) invoke each handler in its
  own `try` block outside any lock, routing handler and cancellation-callback exceptions to `HandlerFailed`.

## Jobs limit catalog

| Key | Unit | Default | Hard range | `off` | Posture |
|-----|------|---------|------------|-------|---------|
| `jobs.maxActive` | `Count` | `128` | `1` – `10,000` | Yes | Secure by default |
| `jobs.maxQueued` | `Count` | `1,000` | `0` – `1,000,000` | Yes | Secure by default |
| `jobs.endedKept` | `Count` | `1,000` | `1` – `1,000,000` | Yes | Secure by default |
| `jobs.stopWait` | `Duration` | `30,000` ms (`30 s`) | `1,000` ms (`1 s`) – `3,600,000` ms (`1 h`) | Yes | Secure by default |
| `jobs.textLength` | `Count` (`Rune`s) | `2,000` | `100` – `1,000,000` | Yes | Secure by default |

`JobManager` validates every supplied `Limit` against its exact `JobsLimits.*` definition (`ReferenceEquals`) and
accepts an optional `Func<LimitDefinition, string>? changeHint` delegate; if the custom formatter throws or returns an
invalid hint, `JobManager` notifies `HandlerFailed` and falls back to `JobsLimits.ChangeHint`.

## Reader-side display text bounding (`JobText`)

- `JobText.BoundText(string text, LimitValue limit)` bounds single-line status texts and failure reasons by `Rune` count
  and replaces `Cc`, `U+2028`, `U+2029`, bidi controls, and unpaired surrogates with `' '`.
- `JobText.BoundDescription(string text, LimitValue limit)` normalizes `\r\n` and lone `\r` to `\n` before counting and
  slicing (never splitting `\r\n` across the ceiling) and replaces all other forbidden controls with `' '`.
- Both accept `LimitValue.Off` or finite values `>= 1` (refusing finite `< 1` with `ArgumentOutOfRangeException`),
  return the input string zero-copy when clean and within ceiling, and produce the invariant English mark
  `shortened · <kept> of <original> characters kept · jobs.textLength` when shortened.
