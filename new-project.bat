@echo off
setlocal
cd /d "%~dp0"
if "%~1"=="" (
  set /p "PROJECT=Project folder name: "
) else (
  set "PROJECT=%~1"
)
if not defined PROJECT (
  echo [ZipLang] Project name cannot be empty.
  exit /b 1
)
if exist "%PROJECT%" (
  echo [ZipLang] Folder already exists: %PROJECT%
  exit /b 1
)
call "%~dp0ziplang.bat" init "%PROJECT%"
if errorlevel 1 exit /b 1
echo.
echo [ZipLang] Project created.
echo Next:
echo   cd "%PROJECT%"
echo   ..\ziplang.bat check main.zl
echo   ..\ziplang.bat preview main.zl
