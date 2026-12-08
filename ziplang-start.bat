@echo off
setlocal
cd /d "%~dp0"
title ZipLang Workspace Launcher

where dotnet >nul 2>nul
if errorlevel 1 (
  echo [ZipLang] .NET 10 SDK is required.
  echo Install it from https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)

dotnet --list-sdks | findstr /b "10." >nul
if errorlevel 1 (
  echo [ZipLang] .NET 10 SDK was not found.
  echo Install it from https://dotnet.microsoft.com/download/dotnet/10.0
  pause
  exit /b 1
)

set "CLI=%~dp0src\ZipLang.Cli\bin\Release\net10.0\ziplang.dll"
if not exist "%CLI%" (
  echo [ZipLang] First run: building the CLI...
  call "%~dp0build.bat"
  if errorlevel 1 exit /b 1
)

echo [ZipLang] Starting local Workspace...
start "ZipLang Workspace Server" cmd /k dotnet "%CLI%" workspace
timeout /t 2 /nobreak >nul
start "" "http://127.0.0.1:4783"
echo [ZipLang] Workspace opened. Keep the server window running.
