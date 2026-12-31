param(
    [ValidatePattern('^[a-f0-9]{40}$')][string]$LegacyRevision = 'f4219603185ad4e02bc0a7d11d2f09376f4fd91f',
    [switch]$LoopbackOnly
)
$ErrorActionPreference = 'Stop'
$fixture = Join-Path $env:TEMP ('mouseDz-java-' + [guid]::NewGuid().ToString('N'))
$classes = Join-Path $fixture 'classes'
New-Item -ItemType Directory -Path $fixture,$classes | Out-Null

function Invoke-Checked($File, $Arguments) {
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$File saiu com código $LASTEXITCODE." }
}

$java = (Get-Command java.exe).Source
$jdk = Split-Path -Parent $java
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& (Join-Path $PSScriptRoot 'build.ps1') -OutputPath $fixture
Invoke-Checked (Join-Path $jdk 'javac.exe') @('-encoding', 'UTF-8', '--release', '21', '-cp',
    "$fixture\mouseDz.jar;$fixture\lib\*", '-d', $classes, (Join-Path $PSScriptRoot 'tests\InteropTest.java'))
$csharp = Join-Path $fixture 'Interop.exe'
$legacy = Join-Path $fixture 'csharp-reference'
$archive = Join-Path $fixture 'csharp-reference.tar'
New-Item -ItemType Directory -Path $legacy | Out-Null
Invoke-Checked git.exe @('-C', $PSScriptRoot, 'archive', '--format=tar', "--output=$archive", $legacyRevision, 'src')
Invoke-Checked tar.exe @('-xf', $archive, '-C', $legacy)
$originalSources = (Get-ChildItem (Join-Path $legacy 'src') -Filter '*.cs').FullName
Invoke-Checked $csc (@('/nologo', '/codepage:65001', '/platform:x64', '/main:CsharpInterop', "/out:$csharp",
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Security.dll',
    '/r:System.Runtime.Serialization.dll', (Join-Path $PSScriptRoot 'tests\CsharpInterop.cs')) + $originalSources)
Invoke-Checked $csharp @('init', $fixture)
$keytool = Join-Path $jdk 'keytool.exe'
$keystore = Join-Path $fixture 'java.pfx'
Invoke-Checked $keytool @('-genkeypair', '-alias', 'interop', '-keyalg', 'RSA', '-keysize', '2048',
    '-dname', 'CN=mouseDz Java Interop', '-validity', '2', '-storetype', 'PKCS12',
    '-keystore', $keystore, '-storepass', 'changeit')

$portFile = Join-Path $fixture 'port'
$javaMain = @('-cp', "$classes;$fixture\mouseDz.jar;$fixture\lib\*", 'mousedz.InteropTest')
Invoke-Checked $java ($javaMain + @('init', $fixture))
function Test-Direction($ServerFile, $ServerArguments, $ClientFile, $ClientArguments) {
    if (Test-Path -LiteralPath $portFile) { Remove-Item -LiteralPath $portFile }
    $quoted = ($ServerArguments | ForEach-Object { '"' + $_ + '"' }) -join ' '
    $server = Start-Process -FilePath $ServerFile -ArgumentList $quoted -NoNewWindow -PassThru
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(10)
        while (!(Test-Path -LiteralPath $portFile) -and !$server.HasExited -and [DateTime]::UtcNow -lt $deadline) {
            Start-Sleep -Milliseconds 50
        }
        if (!(Test-Path -LiteralPath $portFile)) { throw 'O receptor não abriu a porta de teste.' }
        Invoke-Checked $ClientFile $ClientArguments
        if (!$server.WaitForExit(15000) -or $server.ExitCode -ne 0) { throw 'O receptor falhou.' }
    } finally {
        if (!$server.HasExited) { $server.Kill(); $server.WaitForExit() }
    }
}

Test-Direction $csharp @('listen', $fixture) $java ($javaMain + @('connect', $fixture))
Test-Direction $java ($javaMain + @('listen', $fixture)) $csharp @('connect', $fixture)
Test-Direction $csharp @('share-listen', $fixture) $java ($javaMain + @('share', $fixture))
Test-Direction $csharp @('file-listen', $fixture) $java ($javaMain + @('file', $fixture))
if (!$LoopbackOnly) {
    Test-Direction $csharp @('discover-listen', $fixture) $java ($javaMain + @('discover', $fixture))
}
Test-Direction $csharp @('drag-listen', $fixture) $java ($javaMain + @('drag', $fixture))
