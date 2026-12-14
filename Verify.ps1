param([Parameter(Mandatory=$true)][string]$GameRoot)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $GameRoot).Path
Set-Location -LiteralPath $PSScriptRoot
& .\Build.ps1
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /optimize+ /codepage:65001 /target:exe /platform:x64 /out:out\Verify.exe Setup.cs SteamLocator.cs Verify.cs
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& .\out\Verify.exe $root
if ($LASTEXITCODE -ne 0) { throw 'Check failed.' }
