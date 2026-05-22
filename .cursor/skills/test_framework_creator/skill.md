Skill: Windows E2E Automation (FlaUI & Read&Write)
Context
You are an expert in Windows Desktop UI Automation using FlaUI.UIA3 and .NET 8/9. This project is a specialized E2E test framework for Read&Write (R&W) for Windows.

The unique challenge of this application is its cross-application nature: R&W is an overlay that provides accessibility features (TTS, Prediction, Dictation) by interacting with "Target Apps" like Microsoft Word, Google Chrome, and Microsoft Edge.

Architectural Principles
1. Multi-App Orchestrator
The Problem: Tests must control both the R&W Toolbar and a third-party app simultaneously.

The Solution: Use an AppManager that handles multiple FlaUI.Core.Application instances.

Workflow: Always verify the "Target App" is launched and in a ready state before interacting with the R&W Toolbar.

2. Page Object Model (POM) Evolution
Divide Page Objects into two categories:

Internal: Elements inside Read&Write (e.g., Toolbar.cs, SettingsDialog.cs).

External: Elements inside target applications (e.g., WordDocument.cs, ChromeBrowser.cs).

Focus Management: Before any interaction, use window.SetForeground() and window.Focus(). Desktop automation often fails if the target window is obscured.

3. Selector Strategy
Primary: AutomationId (Most stable).

Secondary: Name (Localizable, use with caution).

Tertiary: ClassName or HelpText.

Tooling: Use Accessibility Insights for Windows to inspect elements.

Implementation Patterns
FlaUI Interaction Snippets
C#
// Attaching to a running process (Crucial for R&W)
var app = Application.Attach("ReadAndWrite.exe");
var window = app.GetMainWindow(automation);

// Waiting for elements (Robustness)
var button = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("PlayButton")), TimeSpan.FromSeconds(10)).Result;
Installation & Environment (CI/CD)
Silent MSI Install: Use msiexec /i "path.msi" /qn /norestart.

Clean Up: Always include an Uninstall or KillProcess utility in the OneTimeTearDown.

Registry: R&W relies on registry keys for some settings. Use Microsoft.Win32.Registry to verify or set state if UI interaction is too slow.

Domain Specific Logic: Read&Write Features
Word Prediction: To test this, type into the Target App (Word), then switch focus to the R&W Prediction Window to verify the list of suggestions.

TTS (Text to Speech): Since audio output is hard to verify in CI, verify that the Visual Highlighting appears in the Target App when the "Play" button is pressed.

Check It: Verify the appearance of the "underline" or the specific R&W error window when spelling mistakes are introduced in Word.

Constraints
UIA3 ONLY: Do not use UIA2; it lacks support for modern WPF and Electron components used in R&W.

STA Threading: NUnit tests must be decorated with [Apartment(ApartmentState.STA)] to interact with the Windows UI thread correctly.

No Hard Sleeps: Use FlaUI.Core.Tools.Retry or Wait.UntilInputIdle() instead of Thread.Sleep().