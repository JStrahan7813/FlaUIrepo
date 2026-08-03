# Common Issues

Common problems encountered when writing or running these E2E tests, and how to resolve them.

---

## Chrome tests

### Highlight not applied — RW extension does not respond

**Symptom:** The selected text turns blue briefly (Chrome selection highlight) then goes grey. Clicking the RW highlight button turns the selection blue again but no yellow highlight is applied. The test either fails the AI vision check or the selection is lost before the toolbar click.

**Cause:** The RW Desktop Support Chrome extension communicates with the RW app via Chrome's Native Messaging API. If that connection is not yet established when the test tries to highlight, the extension cannot forward the command to RW.

**Fix:** The test scripts now:
1. Kill Chrome with `CloseMainWindow()` before the run so the previous Native Messaging channel is torn down cleanly.
2. Wait 5 seconds after Chrome launches before navigating, giving the extension time to connect.
3. Reload the page after navigation to force the extension to re-inject its content scripts.

If this still flakes, increase the post-launch sleep in `ChromeWithReadWriteTests.cs`.

---

### `Focus()` on the RW toolbar clears the Chrome text selection

**Symptom:** Text is selected in Chrome, the toolbar highlight button is clicked, but no highlight appears. Adding debug logging shows the selection is empty by the time RW receives the command.

**Cause:** `ReadWriteToolbar.ClickHighlight()` was calling `Focus()` on the toolbar window before invoking the button. Focusing a different window transfers OS focus away from Chrome, which discards the active text selection.

**Fix:** `Focus()` was removed from `ClickHighlight()`. The button is now invoked via the UIA `InvokePattern` directly, without moving focus.

---

### Chrome text selection with keyboard shortcuts does not work on non-editable content

**Symptom:** `Home`, `Shift+End`, `Ctrl+A`, or caret-based selection moves the page scroll position instead of selecting text.

**Cause:** Non-editable HTML elements (headings, paragraphs) do not support a text cursor unless Caret Browsing (F7) is enabled. Without it, keyboard selection keys scroll the viewport.

**Fix:** Use mouse drag selection (`Mouse.Down` / `Mouse.MoveTo` / `Mouse.Up`) for specific elements, or `Ctrl+A` via `SelectAllContent()` for full-page selection. Caret Browsing was trialled but dismissed due to dialog-handling complexity.

---

### UIA cannot find injected highlight `<span>` elements

**Symptom:** Test attempts to find a `<span>` with a yellow background in the UIA tree after highlighting, but the element is never found even when the highlight is visually present.

**Cause:** Chrome does not expose dynamically injected DOM elements (such as the `<span>` wrappers RW injects around highlighted text) in its accessibility tree in a reliably queryable way.

**Fix:** Removed all UIA-based highlight verification. Visual confirmation is done instead with `AiEyes.CheckAsync` (OpenAI GPT-4o-mini screenshot check).

---

## FlaUI / UIA

### `ControlType.Dialog` does not exist

**Symptom:** Compile error — `ControlType.Dialog` is not a member of `FlaUI.Core.Definitions.ControlType`.

**Fix:** Use `ControlType.Window`. In FlaUI's UIA3 binding, dialogs appear as `Window` in the control type tree.

---

## PowerShell scripts

### `$collection.Count` throws under `Set-StrictMode -Version Latest`

**Symptom:** Script errors with *"The property 'Count' cannot be found on this object"* when the result of `Get-Process` is a single object rather than an array.

**Cause:** Under strict mode, a scalar object does not have a `.Count` property; only arrays do.

**Fix:** Wrap the call in `@()` to force an array: `@(Get-Process -Name "chrome" -ErrorAction SilentlyContinue)`.

---

## Pipeline

### OpenAI API key not available in test process

**Symptom:** `AiEyes.CheckAsync` fails with *"OpenAI API key is not set"* in CI even though the pipeline secret variable exists.

**Cause:** In Azure DevOps Classic Editor, secret variables are not automatically injected into the child process environment. They must be explicitly mapped.

**Fix:** In the pipeline task that runs the test script, open the **Environment Variables** section and add:

| Name | Value |
|------|-------|
| `gptKey` | `$(gptKey)` |

The `AiEyes` helper checks `gptKey` first, then `OPENAI_API_KEY`.

---

## Read&Write

### RW starts but toolbar is not visible / test cannot find the toolbar window

**Symptom:** `AppManager.LaunchReadAndWrite()` completes and a `ReadAndWrite.exe` process exists, but the toolbar UIA element cannot be found within the timeout.

**Likely causes:**
- The AppData licence file is missing or corrupt — RW opens to a sign-in screen instead of the toolbar.
- Registry keys required by this version of RW are not present — install the appropriate RW version and sign in (see README first-time setup).
- A previous test run left a stale RW process that attached to the existing window but has since become unresponsive.

**Fix:** Ensure the first-time machine setup steps in the README have been completed (install RW, sign in once). Kill any stale `ReadAndWrite.exe` processes and re-run.
