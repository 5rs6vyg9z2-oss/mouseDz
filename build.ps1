param([string]$OutputPath)
$ErrorActionPreference='Stop'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output=if($OutputPath){[IO.Path]::GetFullPath($OutputPath)}else{Join-Path $PSScriptRoot 'mouseDz.exe'}
$manifest=Join-Path $PSScriptRoot 'src\app.manifest'
$icon=Join-Path $PSScriptRoot 'src\mouseDz.ico'
$sources=@('Program.cs','Interface.cs','InvitationClipboard.cs','SharingProtocol.cs','DragProtocol.cs','NativeDrag.cs','SharingLink.cs','SharingSession.cs','SharingUI.cs','ClipboardAccess.cs','InputBridge.cs','Pairing.cs','PeerDiscovery.cs','PacketQueue.cs','Updater.cs','UpdatePolling.cs','StartupEntry.cs','SharingTests.cs','DiscoveryTests.cs','Tests.cs')|ForEach-Object {Join-Path $PSScriptRoot ('src\'+$_)}
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$output" "/win32manifest:$manifest" "/win32icon:$icon" "/resource:$(Join-Path $PSScriptRoot 'src\MouseMascot.gif'),MouseDz.MouseMascot.gif" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Security.dll /reference:System.Runtime.Serialization.dll @sources
if($LASTEXITCODE -ne 0){throw 'Falha na compilação'}
Write-Host 'mouseDz.exe pronto.'
