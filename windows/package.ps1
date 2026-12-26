#requires -Version 5.1
param([string]$BinaryDirectory = $PSScriptRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$bin = (Resolve-Path -LiteralPath $BinaryDirectory).Path
$launcher = Join-Path $bin 'DualWeChat.exe'
$manager = Join-Path $bin 'DualWeChat Manager.exe'
$version = [Reflection.AssemblyName]::GetAssemblyName($manager).Version
if ([Reflection.AssemblyName]::GetAssemblyName($launcher).Version -ne $version) {
    throw 'Build both executables from the same version before packaging.'
}
& "$PSScriptRoot\test.ps1" -BinaryDirectory $bin

# Use an explicit allowlist. Never recursively archive the developer's working directory.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot 'dist')).FullName
$name = 'DualWeChat-Windows-v' + $version.ToString(3) + '.zip'
$output = Join-Path $dist $name
$tmp = Join-Path $dist ([IO.Path]::GetRandomFileName())
try {
    $zip = [IO.Compression.ZipFile]::Open($tmp, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($program in @($launcher, $manager)) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $program, [IO.Path]::GetFileName($program))
        }
        $license = (Resolve-Path -LiteralPath "$PSScriptRoot\..\LICENSE").Path
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $license, 'LICENSE.txt')
        $commercial = (Resolve-Path -LiteralPath "$PSScriptRoot\..\COMMERCIAL.md").Path
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $commercial, 'COMMERCIAL.md')
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('START-HERE.txt').Open(), [Text.Encoding]::UTF8)
        try { $writer.Write([IO.File]::ReadAllText("$PSScriptRoot\START-HERE.txt")) }
        finally { $writer.Dispose() }
    } finally { $zip.Dispose() }
    if (Test-Path -LiteralPath $output) {
        $previous = $tmp + '.bak'
        [IO.File]::Replace($tmp, $output, $previous)
        Remove-Item -LiteralPath $previous
    }
    else { [IO.File]::Move($tmp, $output) }
    $sha = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$output.sha256", "$sha  $name" + [Environment]::NewLine, [Text.Encoding]::ASCII)
    Write-Output "Created $output"
    Write-Output "SHA-256  $sha"
} finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
}
