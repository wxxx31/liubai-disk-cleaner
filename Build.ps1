param([string]$OutputPath = 'DiskCleaner.exe')

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'Microsoft .NET Framework C# compiler unavailable.'
}

if ([System.IO.Path]::IsPathRooted($OutputPath)) {
    $outputFile = [System.IO.Path]::GetFullPath($OutputPath)
} else {
    $outputFile = [System.IO.Path]::GetFullPath((Join-Path (Get-Location).Path $OutputPath))
}
$sourceFiles = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object { $_.FullName }
if ($sourceFiles.Count -eq 0) { throw 'No C# source files found.' }
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'app.ico'

& $compiler /nologo /warnaserror /codepage:65001 /target:winexe /platform:anycpu /optimize+ `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll `
    /reference:System.IO.Compression.dll /reference:Microsoft.CSharp.dll `
    "/out:$outputFile" "/win32manifest:$manifest" "/win32icon:$icon" $sourceFiles
if ($LASTEXITCODE -ne 0) { throw "C# build failed ($LASTEXITCODE)." }
Get-Item -LiteralPath $outputFile
