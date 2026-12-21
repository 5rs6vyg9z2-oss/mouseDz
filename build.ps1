$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output=Join-Path $PSScriptRoot 'mouseDz.exe'
$manifest=Join-Path $PSScriptRoot 'src\app.manifest'
$icon=Join-Path $PSScriptRoot 'src\mouseDz.ico'
$sources=@('Program.cs','InputBridge.cs','Tests.cs')|ForEach-Object {Join-Path $PSScriptRoot ('src\'+$_)}
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$output" "/win32manifest:$manifest" "/win32icon:$icon" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Security.dll @sources
if($LASTEXITCODE -ne 0){throw 'Falha na compilação'}
Write-Host 'mouseDz.exe pronto.'
