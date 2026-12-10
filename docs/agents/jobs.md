<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# NetworkInspector.Jobs — Agent Guide

Concise reference for calling `NetworkInspector.Jobs` directly from .NET code.

## Capabilities & Error Conventions

- **Start & queueing:** `JobManager.TryStart` (thread-pool async) and `JobManager.TryStartBlocking` (dedicated background thread) return `bool` + `JobFailure` (`InvalidRequest`, `NotAccepting`, `LimitExceeded`) without throwing on expected refusals. Active concurrency is governed by `jobs.maxActive` and FIFO waiting by `jobs.maxQueued`.
- **Progress, cancellation, and bounding:** `JobContext.Progress` supports zero-allocation numeric reporting (`AddCount`, `SetCount`, `SetFraction`, `SetStatus`); `TryCancel` cancels cooperatively without blocking and sets `JobSnapshot.IsCancelRequested`; `JobText.BoundText` / `JobText.BoundDescription` safely bound and sanitize texts for UI/agent readers under `jobs.textLength`.
- **Limits & shutdown:** Pass live `Limit` holders from `JobsLimits` (`EndedKept`, optional `MaxActive`, `MaxQueued`) and an optional custom change-hint delegate to `JobManager`. End cleanly via `StopAllAsync(wait)` (bounded by `jobs.stopWait`).

## Worked API Calls

1. **Start a blocking job with zero-allocation progress reporting:** Construct `new JobManager(TimeProvider.System, endedKeptLimit)`, call `jobs.TryStartBlocking(new JobRequest("Scan", "Scans inputs.", "demo.scan", "App", CountUnit: "items"), ctx => { ctx.Progress.SetCount(0, 10); ctx.Progress.AddCount(10); }, out JobHandle? handle, out _)`, and await `handle.Completion`.
2. **Cancel a running job and bound its status text:** Call `jobs.TryCancel(handle.Id, JobEndReason.Cancelled, out _)`, read `JobSnapshot snapshot = handle.Read()` (checking `snapshot.IsCancelRequested` and `snapshot.Elapsed`), and bound status output with `BoundedJobText shown = JobText.BoundText(snapshot.Progress.Status ?? string.Empty, LimitValue.Of(2_000))`.
3. **Run bounded shutdown:** Call `IReadOnlyList<JobSnapshot> abandoned = await jobs.StopAllAsync(TimeSpan.FromSeconds(5))` to stop accepting new starts, cancel every active and queued job with `JobEndReason.Shutdown`, and collect any jobs that did not end within the wait.
