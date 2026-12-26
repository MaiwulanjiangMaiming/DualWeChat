#requires -Version 5.1
param([switch]$CheckInstalled, [string]$BinaryDirectory = $PSScriptRoot)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Assert-Launcher([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

# Exercise the built binaries without opening any windows.
$app = 'DualWeChat'
$BinaryDirectory = (Resolve-Path -LiteralPath $BinaryDirectory).Path
$exe = Join-Path $BinaryDirectory "$app.exe"
$launcher = [Reflection.Assembly]::LoadFrom($exe)
$manager = [Reflection.Assembly]::LoadFrom((Join-Path $BinaryDirectory "$app Manager.exe"))
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$clientType = $launcher.GetType('Launcher', $true)

$roots = $clientType.GetMethod('RootIds', $flags)
$parents = [Collections.Generic.Dictionary[int,int]]::new()
Assert-Launcher ($roots.Invoke($null, @(,$parents)).Count -eq 0) 'Empty process list'
$parents.Add(10, 1)
$parents.Add(11, 10)
$parents.Add(12, 11)
Assert-Launcher (($roots.Invoke($null, @(,$parents)) -join ',') -eq '10') 'Helper counted as client'
$parents.Add(20, 2)
$parents.Add(21, 20)
Assert-Launcher ((($roots.Invoke($null, @(,$parents)) | Sort-Object) -join ',') -eq '10,20') 'Expected two clients'
Write-Output 'PASS  WeChat process counts with zero, one and two clients'

$keys = 'metal','aurora','neon','lava','matrix','sakura','ocean','sunset','grape','crimson'
$expected = @($keys | ForEach-Object { "$app.$_.png" } | Sort-Object)
foreach ($binary in $launcher, $manager) {
    $name = $binary.GetName().Name
    $resources = @($binary.GetManifestResourceNames() | Sort-Object)
    $allowed = $expected
    if ($binary -eq $manager) {
        $allowed = @(($expected + 'DualWeChat.launcher.exe') | Sort-Object)
        $payload = $binary.GetManifestResourceStream('DualWeChat.launcher.exe')
        try {
            Assert-Launcher ((Get-FileHash -InputStream $payload).Hash -eq (Get-FileHash -LiteralPath $exe).Hash) 'Wrong embedded launcher'
        } finally { $payload.Dispose() }
    }
    Assert-Launcher (($resources -join ',') -ceq ($allowed -join ',')) "Unexpected resources in $name : $resources"

    $theme = $binary.GetType('Theme', $true)
    $catalog = $theme.GetMethod('All', $flags).Invoke($null, @($app))
    $keyProperty = $theme.GetProperty('Key', [Reflection.BindingFlags]'Instance,NonPublic')
    $actualKeys = @($catalog | ForEach-Object { $keyProperty.GetValue($_) } | Sort-Object)
    Assert-Launcher (($actualKeys -join ',') -ceq (($keys | Sort-Object) -join ',')) "Wrong catalog in $name"
    foreach ($key in $keys) {
        $png = Join-Path $PSScriptRoot "..\assets\icon-$key.png"
        $stream = $binary.GetManifestResourceStream("$app.$key.png")
        try {
            $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
            Assert-Launcher ($hash -eq (Get-FileHash -LiteralPath $png -Algorithm SHA256).Hash) "Stale theme in $name ($key)"
        } finally { $stream.Dispose() }
    }
    Write-Output "PASS  $name embeds exactly its ten theme PNGs"
}

$theme = $manager.GetType('Theme', $true)
foreach ($key in $keys) {
    $image = $theme.GetMethod('Load', $flags).Invoke($null, @($app, $key))
    try {
        $mid = [int]($image.Width / 2)
        Assert-Launcher ($image.GetPixel(1,$mid).A -gt 245) "Left margin on $key"
        Assert-Launcher ($image.GetPixel($mid,1).A -gt 245) "Top margin on $key"
        Assert-Launcher ($image.GetPixel(0,0).A -eq 0) "Corner lost on $key"
        $tinted = $theme.GetMethod('Tint', $flags).Invoke($null, @($image, [Drawing.Color]::Coral))
        try {
            Assert-Launcher ($tinted.GetPixel(0,0).A -eq 0) "Tint lost transparency on $key"
            Assert-Launcher ($tinted.GetPixel(3,$mid) -ne $image.GetPixel(3,$mid)) "Tint did not change color on $key"
        } finally { $tinted.Dispose() }
    } finally { $image.Dispose() }
}
$ico = Join-Path $BinaryDirectory "$app.ico"
$bytes = [IO.File]::ReadAllBytes($ico)
$sizes = @(for ($i = 0; $i -lt [BitConverter]::ToUInt16($bytes,4); $i++) { $bytes[6+16*$i] })
foreach ($n in 16,24,32,42,48,56,64,0) {
    Assert-Launcher ($sizes -contains $n) "Missing icon resolution $n"
}
$decoded = $theme.GetMethod('Import', $flags).Invoke($null, @("$ico"))
try { Assert-Launcher ($decoded.Width -eq 256) 'ICO import did not select largest frame' }
finally { $decoded.Dispose() }
$png = Join-Path $PSScriptRoot "..\assets\icon-$($keys[0]).png"
$decoded = $theme.GetMethod('Import', $flags).Invoke($null, @("$png"))
try { Assert-Launcher ($decoded.Width -ge 512) 'PNG import failed' }
finally { $decoded.Dispose() }
Write-Output 'PASS  Ten theme images, tint, transparency, ICO frames and PNG/ICO import'

if ($CheckInstalled) {
    $start = [Diagnostics.ProcessStartInfo]::new($exe, '--check')
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::Start($start)
    try {
        $report = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        Assert-Launcher ($process.ExitCode -eq 0 -and $report.Contains('.exe')) "$app --check failed. $report"
        Write-Output $report.Trim()
    } finally {
        $process.Dispose()
    }
}

# Keep the integration fixtures separate from actual accounts, backups and Start menu.
$testDir = Join-Path ([IO.Path]::GetTempPath()) ('dct-' + [IO.Path]::GetRandomFileName())
[void][IO.Directory]::CreateDirectory($testDir)
try {
    $testExe = Join-Path $testDir 'Tests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    $options = @(
        '/nologo', '/target:exe', '/platform:anycpu', '/main:ManagerTests', '/define:ISOLATED_TEST', '/codepage:65001', "/out:$testExe"
        '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', "/resource:$exe,DualWeChat.launcher.exe"
    )
    foreach ($key in $keys) {
        $png = Join-Path $PSScriptRoot "..\assets\icon-$key.png"
        $options += "/resource:$png,DualWeChat.$key.png"
    }
    $options += (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File |
        Where-Object { $_.Name -notin 'Launcher.cs', 'DualWeChat.cs', 'Taskbar.cs' }).FullName
    $options += (Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*.cs' -File).FullName
    & $compiler @options
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile manager tests' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Manager tests failed' }
} finally {
    # Remove the runner only when both the name and temp directory match.
    if ((Split-Path -Parent $testDir) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        (Split-Path -Leaf $testDir) -like 'dct-*') {
        if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe }
        [IO.Directory]::Delete($testDir)
    }
}
