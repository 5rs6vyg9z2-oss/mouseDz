$ErrorActionPreference = 'Stop'
$fixture = Join-Path $env:TEMP ('mouseDz-java-update-' + [guid]::NewGuid().ToString('N'))
$old = Join-Path $fixture 'old'
$next = Join-Path $fixture 'next'
$tests = Join-Path $fixture 'tests'
$local = Join-Path $fixture 'local'
New-Item -ItemType Directory -Path $fixture,$old,$next,$tests,$local | Out-Null

& (Join-Path $PSScriptRoot 'build.ps1') -OutputPath $old
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src') -Destination $next -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'build.ps1'),(Join-Path $PSScriptRoot 'LICENSE') -Destination $next
$versionFile = Join-Path $next 'src\mousedz\DesktopUpdates.java'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$source = [IO.File]::ReadAllText($versionFile)
$currentText = [regex]::Match($source, 'VERSION = "([0-9]+\.[0-9]+\.[0-9]+)"').Groups[1].Value
if (!$currentText) { throw 'Versão Java indisponível para o teste.' }
$current = [version]$currentText
$candidate = '{0}.{1}.{2}' -f $current.Major,$current.Minor,($current.Build + 1)
$source = $source.Replace(('VERSION = "{0}"' -f $current), ('VERSION = "{0}"' -f $candidate))
[IO.File]::WriteAllText($versionFile, $source, $utf8)
& (Join-Path $next 'build.ps1') -OutputPath $next

$oldJar = Join-Path $old 'mouseDz.jar'
& javac.exe --release 21 -cp "$oldJar;$old\lib\*" -d $tests (Join-Path $PSScriptRoot 'tests\UpdateFixture.java')
if ($LASTEXITCODE) { throw 'Falha ao compilar o teste de atualização.' }
$profile = Join-Path $local 'mouseDz-java'
$zip = Join-Path $next "mouseDz-java-$candidate-windows-x64.zip"
$token = & java.exe -cp "$tests;$oldJar;$old\lib\*" mousedz.UpdateFixture $profile $zip $candidate
if ($LASTEXITCODE -or $token -notmatch '^[a-f0-9-]{36}$') { throw 'Pacote de teste não preparado.' }

$before = $env:LOCALAPPDATA
$env:LOCALAPPDATA = $local
$java = (Get-Command java.exe).Source
$previous = $installer = $upgraded = $null
try {
    $previous = Start-Process -FilePath $java -ArgumentList ('-jar "' + $oldJar + '"') -PassThru -WindowStyle Hidden
    for ($i=0; $i -lt 70 -and !$previous.HasExited; $i++) {
        $previous.Refresh()
        if ($previous.MainWindowTitle -eq "mouseDz · Java $current") { break }
        Start-Sleep -Milliseconds 200
    }
    if ($previous.MainWindowTitle -ne "mouseDz · Java $current") { throw 'A janela inicial do teste não abriu.' }
    $reference = (Get-FileHash (Join-Path $profile 'identity.dpapi')).Hash
    $installer = Start-Process -FilePath $java -ArgumentList ('-jar "' + $oldJar + '" --apply-java-update ' + $token + ' ' + $previous.Id) -PassThru -WindowStyle Hidden
    if (!$previous.CloseMainWindow() -or !$previous.WaitForExit(10000)) { throw 'A versão antiga não encerrou.' }
    if (!$installer.WaitForExit(45000) -or $installer.ExitCode -ne 0) { throw 'O instalador não concluiu.' }
    $active = Get-Content -LiteralPath (Join-Path $profile 'active-java.txt') -Raw
    $marker = Get-Content -LiteralPath (Join-Path $profile "updates-java\$token\ready.txt") -Raw
    $result = Get-Content -LiteralPath (Join-Path $profile 'update-java-result.txt') -Raw
    if ($active -ne $token -or $marker -ne $candidate -or
        !$result.EndsWith("Instalado e reaberto: $candidate") -or
        (Get-FileHash (Join-Path $profile 'identity.dpapi')).Hash -ne $reference) {
        throw 'A atualização ou a preservação da identidade não foi confirmada.'
    }
    $upgraded = Get-Process javaw -ErrorAction SilentlyContinue | Where-Object {$_.MainWindowTitle -eq "mouseDz · Java $candidate"} | Where-Object {
        $child = Get-CimInstance Win32_Process -Filter "ProcessId=$($_.Id)"
        $child.ParentProcessId -eq $installer.Id
    } | Select-Object -First 1
    if (!$upgraded) { throw 'A janela da versão atualizada não está aberta.' }
    "PASS atualização Java $current → $candidate, hash inválido recusado e identidade preservada."
} finally {
    foreach ($process in @($upgraded,$previous,$installer)) {
        if ($process -and !$process.HasExited -and (!$process.CloseMainWindow() -or !$process.WaitForExit(5000))) {
            $process.Kill()
        }
    }
    $env:LOCALAPPDATA = $before
}
