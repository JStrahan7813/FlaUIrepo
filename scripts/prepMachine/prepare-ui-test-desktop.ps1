# Verifies the agent desktop session is interactive and sets the screen resolution.
# UI automation tests require an active interactive desktop — if the session is disconnected,
# tests will silently fail (GetForegroundWindow returns NULL, RW cannot read selections, etc.).
#
# IMPORTANT: This script cannot reconnect a disconnected session — that requires SYSTEM
# privileges. If the pipeline is failing with UI test issues, RDP into the agent and run
# scripts\disconnect-rdp-keep-session.bat before disconnecting to keep the session active.

param(
    [int]$Width  = 1920,
    [int]$Height = 1080
)

# ── 1. Verify the session is interactive ─────────────────────────────────────
Write-Host "Checking desktop session state..."

$isInteractive = [Environment]::UserInteractive
Write-Host "UserInteractive: $isInteractive"

# Also check via query session if available
try {
    $queryOutput = & "$env:windir\System32\query.exe" session 2>&1
    Write-Host ($queryOutput | Out-String)
    $currentUserSession = $queryOutput | Where-Object { $_ -match $env:USERNAME }
    if ($currentUserSession -match 'Disc') {
        $isInteractive = $false
    }
    $LASTEXITCODE = 0  # query.exe can exit 1 when disconnected sessions exist; don't let it fail the script
} catch {
    Write-Host "query session not available - relying on UserInteractive flag only."
}

if (-not $isInteractive) {
    Write-Error @"
The desktop session for '$env:USERNAME' is DISCONNECTED.
UI automation tests will fail because there is no active foreground window.

To fix: RDP into the agent machine and run:
  scripts\disconnect-rdp-keep-session.bat
Then disconnect using that script (not by closing the RDP window).
This transfers the session to the console and keeps the desktop active.
"@
    exit 1
}

Write-Host "Session is active - desktop OK."

# ── 2. Set screen resolution (no elevation required) ─────────────────────────
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Display {
    [StructLayout(LayoutKind.Sequential)]
    public struct DEVMODE {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
        public int dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll")] public static extern bool EnumDisplaySettings(string d, int n, ref DEVMODE dm);
    [DllImport("user32.dll")] public static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);

    // Called from C# so the device name is a real null: PowerShell binds $null to a [string]
    // parameter as "", which EnumDisplaySettings rejects.
    public static int GetLogPixels() {
        DEVMODE dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(dm);
        if (!EnumDisplaySettings(null, -1, ref dm)) { return -1; }
        return dm.dmLogPixels;
    }
}
"@

Write-Host "Setting resolution to ${Width}x${Height}..."
$dm = New-Object Display+DEVMODE
$dm.dmSize = [System.Runtime.InteropServices.Marshal]::SizeOf($dm)
[Display]::EnumDisplaySettings($null, -1, [ref]$dm) | Out-Null
$dm.dmPelsWidth  = $Width
$dm.dmPelsHeight = $Height
$dm.dmFields     = 0x00080000 -bor 0x00100000   # DM_PELSWIDTH | DM_PELSHEIGHT
$result = [Display]::ChangeDisplaySettings([ref]$dm, 0)
if ($result -eq 0) {
    Write-Host "Resolution set to ${Width}x${Height} successfully."
} else {
    Write-Warning "ChangeDisplaySettings returned $result - resolution may not have changed."
}

# ── 3. Require 100% scaling ──────────────────────────────────────────────────
# Above 100% the tests silently misbehave: screen captures fill only part of the bitmap and clicks
# land at the wrong coordinates, which reads as a Read&Write bug rather than an agent one. Windows
# only applies a DPI change at logon, so this can set it but cannot make it take effect - hence
# fail rather than run a job whose results would be untrustworthy. Runs as the agent user, so
# HKCU is the right hive.
$logPixels = [Display]::GetLogPixels()
Write-Host "Display DPI (dmLogPixels): $logPixels"

if ($logPixels -eq 96) {
    Write-Host "Display scaling is 100% - correct for UI tests."
    exit 0
}

if ($logPixels -le 0) {
    # Real display hardware often leaves dmLogPixels unset; only the virtual adapter reports it.
    Write-Warning "The display mode does not report a DPI; leaving scaling alone."
    exit 0
}

$scale = [int][math]::Round($logPixels / 96 * 100)
Set-ItemProperty -LiteralPath "HKCU:\Control Panel\Desktop" -Name "Win8DpiScaling" -Value 1 -Type DWord
Set-ItemProperty -LiteralPath "HKCU:\Control Panel\Desktop" -Name "LogPixels" -Value 96 -Type DWord

Write-Error @"
Display scaling is ${scale}% (dmLogPixels=$logPixels); UI tests need 100%.
The registry has been set to 100% for '$env:USERNAME', but Windows only applies DPI changes at
logon. REBOOT the agent - auto-logon restores the console session at 100% - then re-run.
"@
exit 1
