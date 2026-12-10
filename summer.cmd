@echo off
setlocal

rem Double-click starts a separate persistent CMD session.
if /i not "%~1"=="--session" (
    start "ZipLang / Doeakland" "%ComSpec%" /d /k ""%~f0" --session"
    exit /b 0
)

title ZipLang / Doeakland
cd /d "%~dp0"

echo.
echo  ZipLang / Doeakland command environment
echo  ---------------------------------------
echo.

where ziplang >nul 2>&1
if errorlevel 1 (
    echo ZipLang CLI was not found on PATH.
    echo Install ZipLang or add its CLI folder to PATH, then reopen this window.
) else (
    echo ZipLang CLI detected:
    where ziplang
)

echo.
echo This launcher keeps CMD open for interactive commands.
echo Key validation is not connected in this launcher version.
echo Do not treat a local key file's presence as proof of a valid entitlement.
echo.
echo Type "exit" when you want to close this window.
echo.
endlocal
