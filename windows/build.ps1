#requires -Version 5.1
param([switch]$IconsOnly, [switch]$LaunchersOnly, [switch]$ManagerOnly, [string]$OutputDirectory = $PSScriptRoot)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$app = 'DualWeChat'
$assets = Join-Path $PSScriptRoot '..\assets'
$sources = Join-Path $PSScriptRoot 'src'
$themes = @(Get-ChildItem -LiteralPath $assets -File -Filter 'icon-*.png')
if ($themes.Count -ne 10) { throw "Expected ten themes for $app." }
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not $IconsOnly -and -not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw "Cannot find the .NET Framework C# compiler at $compiler"
}

# Build the two EXE icons with the same layout and encoder as the live taskbar.
$code = [IO.File]::ReadAllText((Join-Path $sources 'Theme.cs'))
$themeClass = Add-Type -TypeDefinition "namespace $app.Pack { $code }" -ReferencedAssemblies System.Drawing,System.Core -PassThru -WarningAction SilentlyContinue | Where-Object { $_.Name -eq 'Theme' }
$static = [Reflection.BindingFlags]'Static,NonPublic'
function New-ProductIcon([string]$Path, [bool]$Manager) {
    $source = [Drawing.Image]::FromFile((Join-Path $assets 'icon-ocean.png'))
    try { $tile = $themeClass.GetMethod('WindowsArtwork', $static).Invoke($null, @($source, $app)) }
    finally { $source.Dispose() }
    try {
        if ($Manager) {
            # Add a gear at the bottom right to distinguish settings from launch.
            $graphics = [Drawing.Graphics]::FromImage($tile)
            $ink = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(28,42,54))
            try {
                $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
                $scale = $tile.Width / 512.0
                $graphics.ScaleTransform($scale, $scale)
                $graphics.TranslateTransform(386,386)
                $paper=[Drawing.Brushes]::White
                $graphics.FillEllipse($paper,-126,-126,252,252)
                $graphics.FillEllipse($ink,-110,-110,220,220)
                foreach ($i in 1..8) {
                    $graphics.FillRectangle($paper,-15,-82,30,29)
                    $graphics.RotateTransform(45)
                }
                $graphics.FillEllipse($paper,-66,-66,132,132)
                $graphics.FillEllipse($ink,-32,-32,64,64)
            } finally { $graphics.Dispose(); $ink.Dispose() }
        }
        $bytes = $themeClass.GetMethod('IconBytes', $static).Invoke($null, @($tile))
        [IO.File]::WriteAllBytes($Path, $bytes)
    } finally { $tile.Dispose() }
}

foreach ($name in $app, "$app Manager") {
    $manager = $name -ne $app
    if (($LaunchersOnly -and $manager) -or ($ManagerOnly -and !$manager)) { continue }
    $icon = Join-Path $OutputDirectory "$name.ico"
    New-ProductIcon $icon $manager
    if ($IconsOnly) { continue }
    $output = Join-Path $OutputDirectory "$name.exe"
    $options = @(
        '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001'
        '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll'
        "/win32icon:$icon", "/out:$output"
        (Join-Path $sources 'Theme.cs')
        (Join-Path $sources 'WeChatClient.cs')
    )
    if ($manager) {
        $launcher = Join-Path $OutputDirectory "$app.exe"
        if (!(Test-Path -LiteralPath $launcher)) { throw 'Build the launcher before the manager.' }
        $options += "/resource:$launcher,DualWeChat.launcher.exe"
        foreach ($file in 'Manager.cs','Manager.Pages.cs','Manager.Themes.cs','Installation.cs','ProfileBackups.cs') {
            $options += (Join-Path $sources $file)
        }
    } else {
        $options += (Join-Path $sources 'Launcher.cs'),
            (Join-Path $sources 'Taskbar.cs'), (Join-Path $sources "$app.cs")
    }
    foreach ($theme in $themes) {
        $options += "/resource:$($theme.FullName),$app.$($theme.Name.Substring(5))"
    }
    & $compiler @options
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile $name (exit $LASTEXITCODE)." }
    Write-Output "Built $output"
}
