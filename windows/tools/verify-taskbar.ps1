#requires -Version 5.1
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$test = Join-Path $env:TEMP ("DualVisualTest-" + [guid]::NewGuid().ToString('N') + ".exe")
try {
    & $compiler /nologo /optimize+ /target:exe /reference:System.Drawing.dll "/out:$test" (Join-Path $PSScriptRoot 'VerifyTaskbar.cs')
    if ($LASTEXITCODE) { throw 'Could not build the comparison test.' }
    & $test
    if ($LASTEXITCODE) { throw 'Cannot confirm the themed icon. Make sure the secondary window and the primary taskbar are visible.' }
} finally {
    if (Test-Path -LiteralPath $test) { Remove-Item -LiteralPath $test }
}
