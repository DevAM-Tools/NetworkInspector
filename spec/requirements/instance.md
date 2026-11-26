# Instance

An instance is one of several things of an application-defined kind that live while the application runs: a counter of
the sample, a session of Network Inspector. Commands for one instance run one after another (REQ-CMD-TARGETS) and an
instance of a scope kind has its own settings (REQ-SETTINGS-SCOPES). This area gives an instance a face and connects jobs,
messages, and application-owned settings to it. Terms: [UI terms](../../docs/domain/ui-terms.md) § Instance.

## User stories

- As an end user, I see by name and colour which instance a tab, a job, or a message belongs to. → REQ-INSTANCE-BADGE
- As an application developer, I map my own objects (sessions) onto instances and keep their settings in my own settings
  manager. → REQ-INSTANCE-IDENTITY, REQ-INSTANCE-SETTINGS-OWNER
- As an agent, I read the jobs and messages of one instance. → REQ-INSTANCE-ENTRIES

### Instance

- **REQ-INSTANCE-IDENTITY** — The system shall give every instance a display name and a colour of the data palette, both
    changeable while the instance lives by the application and by agents, and every instance kind a UI name; a display
    name shall be 1 to 64 characters of letters, digits, spaces, and `. _ - ( ) #`, without a space at either end and
    unique within its kind, checked on every surface; a refused name shall change nothing and answer with one sentence
    naming the rule.
  - **Done when:** The sample names counter `1` `Front door` in palette colour 4; an agent reads both with
    `instances.list`, renames it to `Back door` over REST, and every window shows the new name; the names ` x`, a name of
    65 characters, `a<b`, and the name of counter `2` are each refused with a sentence, and the old name stays.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/Commands/InstanceFace.cs`](../../NetworkInspector.BaseApp.Core/Commands/InstanceFace.cs) `InstanceName.TryCheck`, [`NetworkInspector.BaseApp.Core/Commands/Targets.cs`](../../NetworkInspector.BaseApp.Core/Commands/Targets.cs) `TargetRegistry`, [`NetworkInspector.BaseApp.Core/Commands/Base/InstanceCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/InstanceCommands.cs)
- **REQ-INSTANCE-BADGE** — Where the base shows an instance (the Settings tab of an instance scope and the target of a
    command; further places name this requirement), it shall show a badge with the instance id in the instance colour, the
    display name beside it where room allows, and a tooltip naming kind, id, and name.
  - **Done when:** The Settings tab of counter `1` reads `1 Front door` in its colour with the tooltip `Counter 1 · Front
    door`; after `Say hello to this counter` on counter `1`, the Commands page shows the same badge as the target of
    `sampleplugin.greet`; at 390 px the tab shows the badge and the tooltip still names the counter.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp/Components/Shared/InstanceBadge.razor.cs`](../../NetworkInspector.BaseApp/Components/Shared/InstanceBadge.razor.cs) `InstanceBadge`, [`NetworkInspector.BaseApp/Components/Pages/CommandsPage.razor.cs`](../../NetworkInspector.BaseApp/Components/Pages/CommandsPage.razor.cs) `_TargetOf`
- **REQ-INSTANCE-ENTRIES** — A job and a message shall be able to name the one instance they belong to; the jobs library
    shall check only the form `kind:instance` (keeps REQ-JOBS-INDEPENDENT); agents shall read the instance and its display
    name with each job and message and narrow both reads by instance.
  - **Done when:** The sample's counting job and its messages name `counter:1`; an agent reads `jobs.list` and
    `messages.list` with `instance` `counter:1` and gets only those, each with `instance` and `instanceName`; starting a
    job with the instance text `counter 1` is refused with a sentence naming the form.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.Jobs/JobManager.cs`](../../NetworkInspector.Jobs/JobManager.cs) `_IsInstanceForm`, [`NetworkInspector.BaseApp.Core/Messages/MessageHub.cs`](../../NetworkInspector.BaseApp.Core/Messages/MessageHub.cs) `Emit`, [`NetworkInspector.BaseApp.Core/Commands/Base/JobCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/JobCommands.cs), [`NetworkInspector.BaseApp.Core/Commands/Base/MessageCommands.cs`](../../NetworkInspector.BaseApp.Core/Commands/Base/MessageCommands.cs)
- **REQ-INSTANCE-SETTINGS-OWNER** — An instance of a scope kind shall take its settings either from the base or from a
    settings manager the application hands over when it adds the instance; the Settings page, the pending set, and the
    settings commands shall work the same on both, and the base shall neither store nor dispose a manager it was handed
    (extends REQ-SETTINGS-SCOPES).
  - **Done when:** The sample adds counter `2` with its own settings manager holding the step 5; Settings shows the tab
    with 5; the user sets 7 and applies, and the sample's manager holds 7; an agent reads 7 with `settings.read`; after
    the counter ends the tab is gone and the sample still reads 7 from its manager.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [`NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs`](../../NetworkInspector.BaseApp.Core/UserSettings/SettingsService.cs) `AddInstanceManager`
