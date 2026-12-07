@echo off
setlocal
cd /d "%~dp0"
dotnet run --project "src\ZipLang.LimitServer\ZipLang.LimitServer.csproj"
