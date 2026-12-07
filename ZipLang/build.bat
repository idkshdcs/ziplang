@echo off
setlocal
cd /d "%~dp0"
echo [ZipLang] Building CLI...
dotnet build "src\ZipLang.Cli\ZipLang.Cli.csproj" -c Release
if errorlevel 1 (
  echo [ZipLang] Build failed.
  exit /b 1
)
echo [ZipLang] Build complete.
