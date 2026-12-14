$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 first.' }
New-Item -ItemType Directory -Force -Path 'out' | Out-Null
& $compiler /nologo /optimize+ /codepage:65001 /target:winexe /platform:x64 /win32manifest:app.manifest /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:out\ARK-PvE-Fix.exe Setup.cs SteamLocator.cs Window.cs
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Get-FileHash -LiteralPath 'out\ARK-PvE-Fix.exe'
