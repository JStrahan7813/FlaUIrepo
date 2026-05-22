---
name: maintain-rw-e2e-tests
description: >-
  Adds, updates, and refactors FlaUI UIA3 E2E tests for Read&Write Desktop
  (NUnit, net8.0-windows): test classes under tests/RW.Desktop.E2E, page objects,
  AppManager lifecycle, selectors, and env-driven skips. The repository layout and
  test code are the living test plan—no separate TEST_PLAN.md. Use when extending
  or changing E2E coverage, fixing flaky UI tests, or working with Internal vs
  External page objects, RwTestBase, or RW_E2E_* configuration.
---

# Maintain R&W Desktop E2E (FlaUI)

## Mental model: repo as test plan

- **Scenarios live in code**: `tests/RW.Desktop.E2E/Tests/**/*.cs` — namespace/folder (e.g. `Smoke`) = tier; **class** = feature or flow; **method** = one scenario.
- **Selectors and surfaces live in page objects** — not in a separate document. Update XML doc comments on test classes when behavior or preconditions change.
- **Operational context** stays in `tests/RW.Desktop.E2E/README.md` (build, env vars, layout table).

For **FlaUI patterns and R&W domain** (prediction, TTS, Check It, multi-app flow), align with [.cursor/skills/test_framework_creator/skill.md](../test_framework_creator/skill.md).

## Stack (do not drift)

| Item | Value |
|------|--------|
| UI stack | **FlaUI UIA3** only (`FlaUI.UIA3`, `UIA3Automation` in `AppManager`) |
| Target | `net8.0-windows` |
| Test framework | NUnit 4 |
| Threading | **`[Apartment(ApartmentState.STA)]`** on fixtures — inherit `RwTestBase` |

## Layout to respect

| Area | Path | Role |
|------|------|------|
| Tests | `Tests/<Tier>/...Tests.cs` | New tests: pick tier folder (`Smoke`, or add `Regression` etc.); inherit `RwTestBase`. |
| R&W UI | `PageObjects/Internal/` | Toolbar, settings — **AutomationId-first**; constants grouped (e.g. nested `AutomationIds` in `ReadWriteToolbar`). |
| Host apps | `PageObjects/External/` | Notepad, Word, Chrome, Edge — **ready state before R&W**. |
| Base | `PageObjects/RwPageBase.cs` | `Focus()` → `WindowFocus.BringToForeground`. |
| Apps + automation | `Infrastructure/AppManager.cs` | Single `UIA3Automation`; launch vs attach; **launched** apps closed on dispose, **attached** not killed. |
| Waits | `Infrastructure/UiRetry.cs`, FlaUI `Retry` | **No raw long `Thread.Sleep`** except tiny coordination inside infrastructure (e.g. resolver poll). |
| R&W window | `Infrastructure/RwWindowResolver.cs` | Use `GetInteractiveWindow` when main HWND/UA is not ready. |
| Config | `Infrastructure/RwConfiguration.cs` | `RW_E2E_RW_EXECUTABLE`, `RW_E2E_UI_TIMEOUT_SEC`, default paths/timeouts. |

## Adding a new test

1. **Choose tier** — e.g. `Tests/Smoke/` for fast checks; add a new subfolder if the team splits by area.
2. **Subclass `RwTestBase`** — get `Apps` in each test (`SetUp` creates `AppManager`).
3. **Order of operations** — bring **target app** to a ready state, then R&W (see `ReadWriteBasicTests`).
4. **Resolve windows** — R&W: `RwWindowResolver.GetInteractiveWindow(app, Apps.Automation, RwConfiguration.DefaultUiTimeout)` after `LaunchOrAttachReadAndWrite()` / `AttachReadAndWrite()`. Host: `GetMainWindow` + page object.
5. **Assertions** — prefer stable UI state (visible control, text via patterns); for audio-heavy features, prefer **visible** indicators where the existing framework notes (TTS highlight, etc.).
6. **Missing prerequisites** — use `Assert.Ignore` with a clear message when R&W cannot launch/attach (mirror `RwSharedReadAndWriteSession` / `ReadWriteBasicTests`).

## Adding or changing page objects

- **Internal vs External** — R&W chrome → `Internal/`; Word/Chrome/Notepad/Edge → `External/`.
- **Constructors** take a FlaUI `Window` (or element) from the owning test/infrastructure — keep constructors thin.
- **Finding elements** — `UiRetry.FindFirstDescendant` / `FindFirstChild` or `Retry.WhileNull` with `RwConfiguration.ShortUiPoll`.
- **AutomationIds** — capture with Accessibility Insights; replace placeholders (e.g. `ReadWriteToolbar.AutomationIds.PlayButton`).
- **Focus** — call `Focus()` / `BringToForeground` before clicks or typing (`RwPageBase` / `WindowFocus`).

## Modifying existing tests

- **Renames** — update namespace, file name, and any CI filters that match test name.
- **Flakiness** — increase wait via `RwConfiguration.DefaultUiTimeout` or explicit `TimeSpan` on retries; fix focus/order before adding sleeps.
- **Process lifecycle** — if a new helper attaches vs launches, ensure `AppManager.Track(..., closeOnDispose: ...)` behavior stays correct for CI vs local attach.

## Verify

From repo root:

```powershell
dotnet test RW.Desktop.E2E.sln
```

Use `tests/RW.Desktop.E2E/RW.Desktop.E2E.runsettings` with `dotnet test --settings ...` when reproducing CI/env-specific behavior.

Allure: results land in repo-root `allure-results/`; local HTML via Allure CLI (`allure serve` / `allure generate`). See `tests/RW.Desktop.E2E/README.md`.

## Anti-patterns here

- UIA2 or mixed stacks.
- Tests that assume R&W is running without `LaunchOrAttach` / ignore path.
- Duplicating `AppManager` or `UIA3Automation` per test — use `RwTestBase` + `Apps`.
- Hard-coded sleeps in tests — use `Retry` / `UiRetry` / existing infrastructure.
