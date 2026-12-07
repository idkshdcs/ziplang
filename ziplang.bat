@echo off
setlocal
set "WORKDIR=%CD%"
set "ROOT=%~dp0"
set "CLI=%ROOT%src\ZipLang.Cli\bin\Release\net10.0\ziplang.dll"
if not exist "%CLI%" (
  call "%ROOT%build.bat"
  if errorlevel 1 exit /b 1
)
cd /d "%WORKDIR%"
dotnet "%CLI%" %*
