# Word: Summaries and Refine

Existing Word coverage includes document launch/text entry, Dictionary, yellow highlighting,
Prediction by click/function key, speech tracking, and Screenshot Reader.
Read&Write scenarios inherit `RwSharedReadAndWriteTestBase`; `WordDocument` enters text,
selects it and checks the selection before the toolbar action.

## Launch path and hotkeys

Verified in `C:\Development\ReadandWrite`:

- `features/SettingsAndToolkit/Settings/Defaults.cs:2522-2585` defines the default hotkeys.
  Summaries and Refine have no default hotkey. Ctrl+Alt+S is Scan text;
  Ctrl+Alt+K focuses the toolbar.
- `core/ReadAndWriteCore/AppBarListener.cs`, `HotKey_Pressed`, has no Summaries/Refine case.
  Adding a custom hotkey in the test profile alone therefore would not launch these features.
- `AppBarListener.ClickButton`, cases `Summaries` and `Refine`, reads the target selection
  and calls `WorkplaceSuite.StartWorkplaceSuite`. Summaries requires nonempty selected text;
  both features reject selections above 1500 words.
- `WorkplaceSuite.GetWorkplaceSuiteExePath` resolves
  `<ReadAndWrite executable directory>\WorkplaceSuite\Workplace Suite.exe`.
- Toolbar automation IDs are built from the icon name plus `Button` in
  `ReadAndWriteWpf/UI/RWAppBarViewModel.cs:1182`: `SummariesButton`, `RefineButton`.

The test invokes Summaries through the shared toolbar UIA helpers.
Only the E2E repository was changed.

## Scenario

- `Word_SelectText_SummariesToolbar_ProducesOutput`: enter/select a paragraph in Word,
  save the selected Word text for diagnosis, click Summaries and immediately capture the
  Read&Write toolbar for diagnosis. UIA checks that the clicked Summaries button becomes
  disabled within five seconds. Wait for the Suite window, allow three seconds
  for rendering, then wait for generation to finish. One final Suite-only AI request checks
  that the window is open with Apply Lens no longer loading and that it displays a readable
  summary of the selected source, expecting `Yes Yes`.
  All checks belong to one NUnit test.

After locating the toolbar button (including any expansion/overflow), the test restores Word
to the foreground, selects and checks the source, then saves `word_summaries_selection.png`
in its own Allure step immediately before invocation. This Word frame is attached to NUnit
and Allure for diagnosis without an AI request. Capture/attachment errors are not suppressed.
The toolbar frame is diagnostic only; its disabled state is checked through UIA `IsEnabled`,
not image recognition. The AI request receives only the completed Summaries window.

Captions were checked in the installed
`C:\Program Files (x86)\Texthelp\Read And Write 12\WorkplaceSuite\resources\app.asar`:
`Copy content to clipboard` and `Apply Lens`. UIA locates the Suite window and waits
for both buttons to become enabled before the final screenshot. It does not judge
the visible panel or output. Those assertions use AiEyes on saved,
DPI-corrected window-region screenshots, following the Dictionary and Screenshot Reader tests.
The toolbar loading frame is saved immediately after the click, before waiting for the Suite
window. There is no toolbar AI request. Window discovery checks
every 500 ms and returns as soon as the window is found, up to a 30-second timeout. After
discovery and three seconds for rendering, the test waits for Copy and Apply Lens to become enabled before
foregrounding and capturing Summaries. The final AI request must return `Yes Yes`. Output prompts reject placeholder, error and loading
screens and an unchanged copy of the full source. No exact AI response is required.
Allure records each vision assertion and attaches the corresponding Suite-window frame.

Window lookup is restricted to Workplace Suite processes beside the configured Read&Write
executable. Each test closes the Suite window it used and terminates Suite processes,
including when window discovery fails. Window discovery allows at most 30 seconds;
generation allows three minutes. The model must be downloaded before the test run.

## Refine scenario

`WordRefineTests.Word_SelectText_RefineToolbar_ProducesRewrittenMessage` follows the Summaries
flow for the Refine button beside it. Verified in `C:\Development\ReadandWrite`:

- `AppBarListener.ClickButton`, case `Refine`, reads the selection, rejects empty or over-1500-word
  selections, disables the toolbar button and calls
  `WorkplaceSuite.StartWorkplaceSuite(text, App.refine)`.
- `WorkplaceSuite.LaunchWorkplaceSuite` starts the same `Workplace Suite.exe` with
  `--apps [{"name":"refine",...}]`. Window discovery matches the configured executable path
  and a window title containing `Refine`.
- Toolbar AutomationId is `RefineButton` (icon name `Refine`, `Defaults.cs` `ToolbarRefine`).

Captions were checked in the installed `app.asar`: the submit button is `Rewrite Message`
(`translator.buttonRewrite`) and the generated result sits under the
`Workplace-Friendly Version` heading (`translator.resultWorkplaceFriendly`). The window title is
`Refine`.

Flow: enter/select an informal message in Word, wait two seconds, capture the selection and copy
it to the clipboard, then click Refine on the toolbar. Discover the Refine window within
20 seconds and wait up to 20 seconds for its input text, read through UIA ValuePattern, to exactly
match the selected Word message. Scroll down to show the input and attach `word_refine_input.png`
to NUnit and Allure. Wait up to 20 seconds for `Rewrite Message` to become enabled.

Click `Rewrite Message` and immediately capture `word_refine_rewrite_started.png` as evidence.
Check the submit button's progress through screenshots and AiEyes up to three times: wait
10 seconds before the first check, then 20 seconds before each subsequent check. Each check is
logged in Allure with its screenshot. Continue as soon as progress disappears; fail if it is still
visible on the third check. Then scroll down again and capture `word_refine_output.png`.
The final AiEyes assertion requires readable generated result
text similar in meaning to the Word source, allowing paraphrasing and rejecting unrelated text,
loading indicators, placeholders, errors and missing output. The initial and final output
frames are attached to Allure, and each test step is logged sequentially.

## Run prerequisites

Use an English Workplace profile, an interactive desktop and Microsoft Word. The toolbar
features must be enabled and the model must be available or downloadable. The default
education profile is not sufficient. The standard Word fast group includes the Summaries scenario.

To use the installed application:

```powershell
$env:RW_E2E_RW_EXECUTABLE = 'C:\Program Files (x86)\Texthelp\Read And Write 12\ReadAndWrite.exe'
.\scripts\test-scripts\run-tests-with-cleanup.ps1 `
    -TestFilters WordWorkplaceSuiteTests `
    -Configuration Release
```

To test the application built from `C:\Development\ReadandWrite`, set
`RW_E2E_RW_EXECUTABLE` to its built `ReadAndWrite.exe`, for example
`src\readandwrite\ReadAndWriteWpf\bin\Debug\ReadAndWrite.exe` under that repository.
Deploy the matching WorkplaceSuite folder beside that executable. Pointing at the source
directory alone does not launch an application.

## Azure pipeline

Summaries is registered in `azure-pipelines.yml` as `Word Summaries Test` for normal mode,
using `scripts/test-scripts/run-word-summaries-test.ps1`. Fast mode runs the same scenario
through `fast-word-test-filters.txt`.
The runner defaults to the Summaries method. The class filter also selects this single test.
Refine is registered as `Word Refine Test` with `run-word-refine-test.ps1`, and its scenario is
in the same fast Word group.

The Azure agent needs `WorkplaceSuite\Workplace Suite.exe` in the downloaded RWBuildOutput
beside `ReadAndWrite.exe`, plus an English Workplace profile. If the agent is not already
provisioned, use the existing `copyFixturesToAppData=true` pipeline option, which copies
the licence fixture and `UK_Workplace_RWSettings.xml` to the test user's AppData.
The scenario requires `gptKey` or `OPENAI_API_KEY`. The normal Summaries pipeline entry
sets `needsOpenAiKey: true`; the fast Word group already receives `gptKey`.
Existing Allure publishing collects its results and attachments.
The normal runner validates TRX outcomes: skipped tests, zero results and missing TRX
files fail the run even if `dotnet test` returns zero.

## Validation

The previous UIA validation failed in a Visual Studio run because the Suite window did not
support IsOffscreen. Main assertions now use AiEyes. This version has not been executed;
its launch/loading captures and vision results still require an explicitly requested E2E run.
