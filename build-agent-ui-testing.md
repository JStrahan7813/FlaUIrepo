# Build Agent Setup for UI Automation Tests

UI automation tests (FlaUI, Read&Write toolbar, Word integration) require an **active interactive desktop session** on the build agent. This document explains why and how to maintain it.

## Why an Active Desktop Is Required

When UI tests run, they interact with real Windows applications (Word, the RW toolbar, the Dictionary dialog). Windows routes certain operations — `GetForegroundWindow()`, `SendInput()`, focus changes — through the active desktop session.

When a user disconnects an RDP session by closing the window, Windows puts that session into a **Disconnected** state. In this state:
- `GetForegroundWindow()` returns NULL
- Applications like Read&Write cannot detect the active document or read text selections
- UI tests fail silently (the Dictionary dialog opens but the looked-up word is empty)

## One-Time Agent Setup

These steps only need to be done once when setting up the agent machine.

1. Ensure the `azdevops-agent` user has auto-logon configured so the session starts automatically on boot.
2. Disable the screensaver and lock screen for `azdevops-agent` so the session never locks itself.
3. Copy `scripts\disconnect-rdp-keep-session.bat` to the `azdevops-agent` desktop.
4. **Install Read&Write and sign in.** Download the installer (use the pipeline download step if needed — see README for details) and run it under the `azdevops-agent` account. Launch Read&Write and sign in once. This populates the registry keys and AppData profile files that every test run depends on. Repeat this step if a new RW build introduces sign-in changes or new registry keys.

## Signing Out After Maintenance (Every Time)

When you RDP into the agent for maintenance, **do not close the RDP window**. Closing it disconnects the session and breaks UI tests.

Instead, use the script on the desktop:

1. Finish your maintenance work.
2. Right-click `disconnect-rdp-keep-session.bat` on the desktop.
3. Select **Run as administrator**.
4. The RDP window will close automatically.

The script transfers your session to the local console using a Windows scheduled task running as SYSTEM (`tscon <sessionId> /dest:console`). The desktop remains active and tests continue to work.

> **Why "Run as administrator"?**  
> `tscon` requires SYSTEM privileges to transfer sessions. The script creates a temporary scheduled task under the SYSTEM account to do this — which itself requires admin rights to create.

## Pipeline Configuration

Add the following as the **first step** in any pipeline stage that runs UI tests:

```yaml
- task: PowerShell@2
  displayName: 'Verify UI test desktop is active'
  inputs:
    filePath: '$(Build.SourcesDirectory)/scripts/prepare-ui-test-desktop.ps1'
    pwsh: false
```

This step:
- Checks whether the `azdevops-agent` session is active or disconnected
- Sets the screen resolution to 1920×1080 for consistent UI layout
- **Fails the pipeline immediately** with a clear message if the session is disconnected, rather than letting tests run and produce confusing failures 30 seconds later

If the pipeline fails at this step with a message like `The desktop session is DISCONNECTED`, RDP in and run `disconnect-rdp-keep-session.bat` as administrator.

## Troubleshooting

| Symptom | Likely Cause | Fix |
|---|---|---|
| Dictionary dialog opens but looked-up word is empty | Session is disconnected | Run `disconnect-rdp-keep-session.bat` as admin |
| `prepare-ui-test-desktop.ps1` fails immediately in pipeline | Session is disconnected | Run `disconnect-rdp-keep-session.bat` as admin |
| `tscon` gives error 1326 | Not running as admin | Right-click the bat file → Run as administrator |
| Session goes disconnected again after running the script | Auto-logon or lock screen not configured | Disable lock screen / screensaver for `azdevops-agent` |
