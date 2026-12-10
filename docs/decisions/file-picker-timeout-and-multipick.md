# Decision: File browser timeout bound and path-list multi-pick duplicate handling

## Context

Drive enumeration (`DriveInfo.GetDrives`), folder listing (`DirectoryInfo.EnumerateFileSystemInfos`), and existence
checks on Windows can block indefinitely when a drive is unready, sleeping, or backed by an unreachable network share.
Running those calls synchronously on a UI or command thread freezes the file browser and stalls callers.

Separately, enabling `MultiSelect` on `PathArray` setting editors (`Open` and `Folder` modes) means a person can select
a batch of files or subfolders where some entries are already present in the setting list (including trailing-separator,
alternate-separator, or OS-case variants) while others are new.

## Decision

1. **Configurable trust-boundary timeout (`ui.fileListTimeout`):**
   - Declare `BaseAppLimits.UiFileListTimeout` (`ui.fileListTimeout`, `LimitUnits.Duration`, default `30 s`, allowed
     range `1 s` to `5 min`, `off` allowed, `SettingActivation.Immediate`).
   - Run every `files.drives`, `files.list` (including `FolderExists`, `List`, `FolderWrittenUtc`, and link/access
     resolution), caller `NetworkPermission.Deny` path check (`AgentFileAccess.CheckNetworkAsync`), and
     `base.fileBrowser` `ui.popup.answer` check (`FileBrowserRules.CheckAsync`) off the UI thread through
     `BoundedFileAccess`, backed by a non-disposable bounded worker pool (`Channel<byte>`) and deterministic
     `TimeProvider` cancellation.
   - Exceeding the limit abandons the blocked OS worker off-thread (observing any late faults), returns `LimitExceeded`
     with the standard hit sentence naming `ui.fileListTimeout`, measured duration, and active limit, and never blocks
     concurrent reads or UI Cancel/navigation. Caller cancellation returns `Cancelled` silently in the UI and discards
     late responses via a monotonic request generation counter.
   - Never probe `DriveType.Network`, `DriveType.Unknown`, or `DriveType.NoRootDirectory` readiness or `VolumeLabel`
     during drive enumeration even when `access.networkPaths` is on.
2. **Duplicate-skip merge in `PathArray` editors:**
   - Validate every picked path atomically against `Path.IsPathFullyQualified` and `access.networkPaths` before
     modifying the list; a single violation refuses the whole pick without changing the list.
   - Normalize paths lexically (normalizing alternate separators on Windows, trimming trailing separators outside roots,
     comparing with OS case-sensitivity) and add every new entry while skipping already-present entries, displaying a
     localized skipped-count note cleared on the next edit, external reset (Discard / Restore default), or picker open.
   - Refuse with the duplicate sentence when every picked path is already present.

## Rejected options

- **Native OS I/O cancellation:** Synchronous `DriveInfo` and `DirectoryInfo` APIs do not accept a `CancellationToken`
  and cannot abort mid-Win32 SMB wait, so abandoning stalled workers behind a bounded worker pool is required to keep
  the UI responsive.
- **Unbounded `Task.Run` without a worker pool:** Repeated retries against a stalled share would accumulate unlimited
  blocked thread-pool threads and starve the process.
- **Refusing the entire multi-pick on a single duplicate or silently dropping duplicates:** Refusing the whole batch
  forces the user to deselect already-present entries manually, while silently dropping duplicates hides why fewer
  entries appeared than were selected.

## Consequences

- Unreachable drives or slow network shares cannot freeze the application; the `30 s` default accommodates slow
  removable or remote media while remaining tunable down to `1 s`, up to `5 min`, or `off`.
- Multi-picking a mix of new and existing paths into a path list adds the new entries while preserving atomic
  network-path refusal and explicit feedback for skipped duplicates.
- Residual risk: an abandoned Win32/SMB call holds one bounded worker slot until the operating system returns.
