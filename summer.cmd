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
echo Checking the installed ZipLang entitlement (online issuer required)...
ziplang key status
if errorlevel 1 echo ZipLang key is not currently valid or the issuer is unavailable.
echo.
echo Doeakland entitlement status:
where doeakland >nul 2>&1
if not errorlevel 1 doeakland key status
if errorlevel 1 echo Doeakland CLI not found or its key is not valid.
echo.
echo This launcher keeps CMD open for interactive commands.
echo.
echo Type "exit" when you want to close this window.
echo.
endlocal
