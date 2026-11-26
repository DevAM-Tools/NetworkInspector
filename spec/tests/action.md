# Tests — Action

Cards that prove action definitions, subjects, the context menu built from them, actions in menus and tools, and the agent
read.

### TEST-ACTION-DEFINE

- **Proves:** REQ-ACTION-DEFINE
- **Class:** happy
- **Layer:** integration
- **Content:** The sample defines the action `sample.counter.reset` for the subject kind `counter` with label, icon,
    tooltip, the command `sample.counter.reset`, and a check; the sample plugin defines `sample.plugin.greet` for the
    same kind; the base defines one action without a subject kind. Reading the actions for `counter:1` gives the
    sample's action first and the plugin's second, each with its owner, and the parameters of the command hold the
    counter. The action without a subject kind is not among them. Catches an action that loses its owner or its
    subject, and a wrong order.
- **State:** active · **Status:** ✅

### TEST-ACTION-DEFINE-DUPLICATE

- **Proves:** REQ-ACTION-DEFINE
- **Class:** error
- **Layer:** integration
- **Content:** A test plugin defines `sample.counter.reset` again. The plugin is `failed`, its reason names the id and
    both owners, the sample's action still runs, and none of the plugin's other contributions are present. An action
    that names a command that does not exist is refused at build with a sentence naming the command. Catches a second
    definition that silently replaces the first and an action that fails only when a person clicks it.
- **State:** active · **Status:** ✅

### TEST-ACTION-SUBJECT

- **Proves:** REQ-ACTION-SUBJECT
- **Class:** happy
- **Layer:** UI
- **Content:** A row of the sample's counter list and the header of a counter widget both declare the subject `counter:1`.
    A right click on the row, a right click on the header, a long press on the card at 390 × 844, and the context menu
    key on the focused row each open a menu with the same counter actions. A row of Messages declares the subject kind
    `message`; an action a test plugin defines for `message` shows in that row's menu (the base defines no message
    action in this batch). An element without a subject shows only its owner's entries.
    Catches a subject that only one kind of element can declare and a menu that depends on how it was opened.
- **State:** active · **Status:** ✅

### TEST-ACTION-SUBJECT-UNKNOWN

- **Proves:** REQ-ACTION-SUBJECT
- **Class:** error
- **Layer:** integration
- **Content:** A test application defines an action for the kind `nosuch`: its build fails with `Subject kind nosuch is
    not declared.` A plugin that does the same is `failed` with that sentence. An element that declares the subject kind
    `nosuch` at run time shows no actions and writes one Warning naming the kind. Declaring the kind `job` a second time
    is refused with a sentence naming both owners. Catches a typo in a kind that silently hides an action.
- **State:** active · **Status:** ✅

### TEST-ACTION-MENU

- **Proves:** REQ-ACTION-MENU
- **Class:** happy
- **Layer:** UI
- **Content:** With the sample and its plugin loaded the user right-clicks the row of counter 1, which is at 5. The menu
    shows, in this order: the header line naming the counter, the owner's entry `Copy`, the sample's action `Reset to 0`
    with its icon and tooltip, and the submenu `Sample plugin` holding `Say hello to this counter`. The user picks the
    plugin's action: its command runs with `counter:1` as target, the command log shows it with origin `ui`, and a toast
    names the result. The same menu on counter 2 runs the command for counter 2. Catches actions mixed with the owner's
    entries, a plugin action at the top level, and a command run for the wrong subject.
- **State:** active · **Status:** ✅

### TEST-ACTION-MENU-DISABLED

- **Proves:** REQ-ACTION-MENU
- **Class:** error
- **Layer:** UI
- **Content:** For a counter at 0 the action `Reset to 0` shows with `aria-disabled="true"` and the tooltip `Already 0`; a
    click and Enter run no command. A test plugin's action whose check throws is missing from the menu, the other
    entries work, and `messages.list` holds exactly one Error naming the action after three openings. A check that
    answers disabled without a reason is refused at the definition with a sentence. Catches a disabled action without a
    reason, an Error per opening, and a throwing check that breaks the menu.
- **State:** active · **Status:** ✅

### TEST-ACTION-MENU-COLLECTION

- **Proves:** REQ-ACTION-MENU
- **Class:** collection
- **Layer:** UI
- **Content:** A subject kind with no action shows only the owner's entries and no empty submenu. With one plugin that
    has one action the menu shows one submenu named after the plugin; with two plugins two submenus in load order; a
    plugin with two actions shows both in definition order. A subject kind with actions but an owner without entries
    shows the actions without a separator on top. Catches an empty submenu and an unstable order.
- **State:** active · **Status:** ✅

### TEST-ACTION-FORGED-SUBJECT

- **Proves:** REQ-ACTION-MENU
- **Class:** trust-boundary
- **Layer:** integration
- **Content:** A browser message asks to run the action `sample.counter.reset` for the subject `counter:99`, which does
    not exist, then for the subject kind `job` with a counter's value, then with a subject value of 1 MiB. Each is refused
    by the command pipeline with its error code (`NotFound`, `InvalidParameters`, `LimitExceeded` or the pipeline's
    size refusal), nothing changes, and the answer holds no stack trace. Catches an action that trusts the subject the
    browser sends.
- **State:** active · **Status:** ✅

### TEST-ACTION-TOOLS

- **Proves:** REQ-ACTION-TOOLS
- **Class:** happy
- **Layer:** UI
- **Content:** The sample's app menu entry `Reset counter 1` and the Reset tool in the header of the widget of counter 1
    both name the action `sample.counter.reset`. Both show the action's label, icon, and tooltip. With the counter at 0
    both are disabled with `Already 0`; after `Add one` both are enabled; picking either sets the counter to 0 and the
    command log shows the same command twice. An entry that names an action that does not exist is refused at build with
    a sentence. Catches two surfaces that drift apart in label or state.
- **State:** active · **Status:** ✅

### TEST-ACTION-READ

- **Proves:** REQ-ACTION-READ
- **Class:** happy
- **Layer:** integration
- **Content:** An agent reads `actions.list` with kind `counter` over REST and over MCP and gets the same two rows in the
    same order: id, English label, tooltip, command name, and owner. With an unknown kind the answer is the error
    `NotFound` naming the kind; without a kind the answer lists all actions, paged. The command line gives the same rows
    as JSON. The agent runs the command named by a row for `counter:1` and the counter is 0. Catches a read that differs
    by surface and an action an agent can see but not run.
- **State:** active · **Status:** ✅
