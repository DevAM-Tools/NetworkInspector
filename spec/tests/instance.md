# Tests — Instance

Cards that prove the name, colour, and badge of an instance, the jobs and messages of an instance, and instance settings
in a manager of the application.

### TEST-INSTANCE-IDENTITY

- **Proves:** REQ-INSTANCE-IDENTITY
- **Class:** happy
- **Layer:** integration
- **Content:** The sample declares the instance kind `counter` with the UI name `Counter` and adds counter `1` with the
    display name `Front door` and palette colour 4. An agent reads `instances.list` over REST and gets kind, UI name of
    the kind, id, display name, and colour name. The agent renames it to `Back door` and sets colour 2 over MCP; a second
    read and two open windows show the new name and colour without a reload, and the command log holds both changes.
    A counter added without a name shows its id as its name. Catches a name the UI caches, a rename that needs a reload,
    and an instance without any name.
- **State:** active · **Status:** ✅

### TEST-INSTANCE-NAME-RULE

- **Proves:** REQ-INSTANCE-IDENTITY
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** Renaming counter `1` is tried over REST, over MCP, on the command line, and from application code with:
    one character (accepted), 64 characters (accepted), 65 characters, an empty text, ` x`, `x `, `a<b`, a text with a
    line break, a text with a control character, and the name counter `2` already has. Each refused name answers with
    `InvalidParameters` and one sentence that names the rule it broke, and the old name stays on every surface. `Tür 1
    (Süd) #2` is accepted. Two agents rename counters `1` and `2` to the same new name at once: exactly one succeeds.
    Catches a name that breaks the layout or a tooltip, a rule that one surface skips, and two instances with one name.
- **State:** active · **Status:** ✅

### TEST-INSTANCE-BADGE

- **Proves:** REQ-INSTANCE-BADGE
- **Class:** happy
- **Layer:** UI
- **Content:** Counter `1` is named `Front door` in colour 4. On Settings its tab shows the badge `1` in that colour and the
    name beside it; hovering and focusing the tab shows the tooltip `Counter 1 · Front door`. The user picks
    `Sample plugin ▸ Say hello to this counter` in the context menu of counter `1` on the Counter page and opens Commands:
    the entry of `sampleplugin.greet` shows the same badge as its target with the same tooltip. After a rename to `Back door` both places show the new name within one second. At 390 × 844 the tab shows
    the badge without the name and the tooltip still names the counter. A name of 64 characters is cut with an ellipsis
    and complete in the tooltip. Catches the raw id `counter:1` on the screen, two badges that differ, and a badge that
    widens the page.
- **State:** active · **Status:** ✅

### TEST-INSTANCE-ENTRIES

- **Proves:** REQ-INSTANCE-ENTRIES
- **Class:** happy
- **Layer:** integration
- **Content:** The sample starts its counting job for counter `1` and one for counter `2`, and each emits a message; a
    third job and message name no instance. An agent reads `jobs.list` and `messages.list` over REST and MCP: each row
    carries `instance` and `instanceName` or neither. With `instance` `counter:1` both reads return exactly the rows of
    counter 1. After counter 1 is renamed the next read carries the new name. After counter 1 ends its rows keep their
    `instance` text and carry no name. Catches a narrowing that also returns rows without an instance and a name copied
    at start that never updates.
- **State:** active · **Status:** ✅

### TEST-INSTANCE-ENTRIES-FORM

- **Proves:** REQ-INSTANCE-ENTRIES
- **Class:** error
- **Layer:** unit
- **Content:** Starting a job through the jobs library with the instance text `counter 1`, `counter:`, `:1`, a text of
    300 characters, or `a:b:c` is refused with a failure that names the form `kind:instance`, and no job exists
    afterwards. `counter:1` and no instance are accepted. The jobs assembly still references only the .NET runtime and
    the limits package. Reading jobs with a malformed `instance` filter answers `InvalidParameters`. Catches a jobs
    library that learns about the base and a malformed instance that reaches a page.
- **State:** active · **Status:** ✅

### TEST-INSTANCE-SETTINGS-OWNER

- **Proves:** REQ-INSTANCE-SETTINGS-OWNER
- **Class:** happy
- **Layer:** UI
- **Content:** The sample adds counter `2` with a settings manager of its own that holds `sample.counter.step` = 5, and
    counter `1` without one. Settings shows a tab for each; the tab of counter 2 shows 5. The user sets 7: both windows
    show it as edited; Apply stores it, the sample's manager holds 7, and the sample's change notice fires once. An
    agent reads 7 with `settings.read` for the scope `counter:2`, sets 9 pending, and applies; the manager holds 9. An
    invalid value is refused with the same sentence as on a base-owned instance. Catches a second copy of the values
    inside the base and a page that treats the two kinds of instance differently.
- **State:** active · **Status:** ✅

### TEST-INSTANCE-SETTINGS-OWNER-GONE

- **Proves:** REQ-INSTANCE-SETTINGS-OWNER
- **Class:** absence
- **Layer:** integration
- **Content:** Counter `2` with the sample's own settings manager ends while a pending edit exists. Its tab disappears,
    the pending edit is dropped, the manager is not disposed and still answers 7 to the sample, and nothing of it was
    written into the base's settings files. Adding an instance with a manager that lacks a declared setting of the scope
    is refused with a sentence naming the key. Catches a base that disposes or stores what it does not own.
- **State:** active · **Status:** ✅
