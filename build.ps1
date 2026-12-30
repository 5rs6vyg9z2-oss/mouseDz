param(
    [string]$OutputPath = (Join-Path $PSScriptRoot 'build'),
    [string]$LibraryRoot = (Join-Path $env:USERPROFILE '.m2\repository\net\java\dev\jna'),
    [switch]$Run
)

$ErrorActionPreference = 'Stop'
$version = '5.18.1'
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
$lib = Join-Path $output 'lib'
New-Item -ItemType Directory -Path $output,$lib -Force | Out-Null
foreach ($artifact in 'jna','jna-platform') {
    $source = Join-Path $LibraryRoot "$artifact\$version\$artifact-$version.jar"
    if (!(Test-Path -LiteralPath $source)) {
        throw "JNA $version está ausente em $source. Informe -LibraryRoot com o cache Maven das dependências."
    }
    Copy-Item -LiteralPath $source -Destination $lib -Force
}
$mavenRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $LibraryRoot)))
$gson = Join-Path $mavenRoot 'com\google\code\gson\gson\2.13.2\gson-2.13.2.jar'
if (!(Test-Path -LiteralPath $gson)) { throw "Gson 2.13.2 está ausente em $gson." }
Copy-Item -LiteralPath $gson -Destination $lib -Force
$sourceFiles = (Get-ChildItem (Join-Path $PSScriptRoot 'src\mousedz') -Filter '*.java').FullName
$classes = Join-Path $output ('compile-' + [guid]::NewGuid().ToString('N'))
$manifest = Join-Path $classes 'manifest.mf'
$mainJar = Join-Path $output 'mouseDz.jar'
New-Item -ItemType Directory -Path $classes | Out-Null
try {
    & javac.exe -encoding UTF-8 --release 21 -cp "$lib\*" -d $classes @sourceFiles
    if ($LASTEXITCODE -ne 0) { throw 'Falha na compilação Java.' }
    @'
Manifest-Version: 1.0
Main-Class: mousedz.Desktop
Class-Path: lib/jna-5.18.1.jar lib/jna-platform-5.18.1.jar
  lib/gson-2.13.2.jar

'@ | Set-Content -LiteralPath $manifest -Encoding ascii
    & jar.exe --create --file $mainJar --manifest $manifest -C $classes mousedz
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao empacotar o MouseDZ Java.' }
} finally {
    $resolvedClasses = (Resolve-Path -LiteralPath $classes).Path
    $resolvedOutput = (Resolve-Path -LiteralPath $output).Path
    if ((Split-Path -Parent $resolvedClasses) -eq $resolvedOutput -and
        (Split-Path -Leaf $resolvedClasses) -match '^compile-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolvedClasses -Recurse -Force
    }
}
$versionSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src\mousedz\DesktopUpdates.java') -Raw
$packageVersion = [regex]::Match($versionSource, 'VERSION = "([0-9.]+)"').Groups[1].Value
if (!$packageVersion) { throw 'Versão Java indisponível.' }
$zip = Join-Path $output "mouseDz-java-$packageVersion-windows-x64.zip"
Compress-Archive -LiteralPath $mainJar,$lib,(Join-Path $PSScriptRoot 'LICENSE') -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Value "$hash  $([IO.Path]::GetFileName($zip))" -Encoding ascii
if ($Run) {
    & java.exe -jar $mainJar
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao executar mouseDz.' }
}
