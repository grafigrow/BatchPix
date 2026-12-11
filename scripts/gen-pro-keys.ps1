param(
    [int]$Count = 250
)
$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $PSScriptRoot
$ExePath = Join-Path $RootDir "dist\BatchPix.exe"
if (-not (Test-Path $ExePath)) { throw "Build BatchPix.exe first using .\scripts\build.ps1" }

$OutFile = Join-Path $RootDir "dist\GUMROAD-PRO-KEYS.txt"
$keys = for ($i = 1; $i -le $Count; $i++) {
    $seed = "gumroad-batchpix-pro-2026-" + $i.ToString("0000")
    (& $ExePath --genkey $seed | Out-String).Trim()
}
$keys | Out-File -FilePath $OutFile -Encoding utf8
Write-Host "Generated $Count authentic BatchPix Pro ($2.99) keys into $OutFile (gitignored)." -ForegroundColor Green
