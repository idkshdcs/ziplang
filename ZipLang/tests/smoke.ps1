$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
Push-Location $repoRoot
try {
  dotnet build src\ZipLang.Cli\ZipLang.Cli.csproj -c Release
  New-Item -ItemType Directory -Force -Path .\tests\tmp-smoke | Out-Null
  Copy-Item .\examples\hello.zl .\tests\tmp-smoke\main.zl -Force
  Push-Location .\tests\tmp-smoke
  try {
    dotnet ..\..\src\ZipLang.Cli\bin\Release\net10.0\ziplang.dll build main.zl --target both
    if (!(Test-Path .\dist\web\index.html)) { throw 'web output missing' }
    if (!(Test-Path .\dist\desktop\ZipLangDesktop.csproj)) { throw 'desktop output missing' }
  } finally { Pop-Location }
  Write-Host 'ZipLang smoke test passed.'
} finally { Pop-Location }
