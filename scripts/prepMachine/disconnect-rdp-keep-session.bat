@echo off
REM Use this script to end your RDP session WITHOUT locking the desktop.
REM Closing the RDP window or logging off will lock/disconnect the session,
REM which breaks UI automation tests (no foreground window = no SendInput/dictionary lookup).
REM
REM tscon must run as SYSTEM to transfer sessions without a password (error 1326 otherwise).
REM Uses a temporary scheduled task (built-in Windows, no extra tools needed).

for /f "tokens=3" %%i in ('query session ^| findstr /i "Active"') do (
    schtasks /create /tn "_ConnectToConsole" /tr "tscon %%i /dest:console" /sc once /st 00:00 /ru SYSTEM /f >nul 2>&1
    schtasks /run /tn "_ConnectToConsole" >nul 2>&1
    timeout /t 2 /nobreak >nul
    schtasks /delete /tn "_ConnectToConsole" /f >nul 2>&1
    goto :done
)
echo No active session found.
:done
