param([switch]$ForcePlaceholder)
$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $PSScriptRoot
$DistDir = Join-Path $RootDir "dist"
$StoreExe = Join-Path $DistDir "BatchPixStore.exe"
$SharpDll = Join-Path $DistDir "libsharpyuv.dll"
$WebpDll = Join-Path $DistDir "libwebp.dll"
$ManifestSrc = Join-Path $RootDir "store\msix\AppxManifest.xml"
$AssetsSrc = Join-Path $RootDir "store\msix\Assets"

foreach ($f in @($StoreExe, $SharpDll, $WebpDll)) {
    if (-not (Test-Path $f)) { throw "Missing $f. Run .\scripts\build.ps1 -Edition Store first." }
}
$ManifestText = Get-Content $ManifestSrc -Raw
if (-not $ForcePlaceholder -and $ManifestText -match "PLACEHOLDER") {
    throw "AppxManifest.xml still contains PLACEHOLDER notice. Reserve 'BatchPix: Bulk Image Resizer & Compressor by GrafiGrow' in Partner Center first."
}
$MakeAppx = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $MakeAppx) { throw "makeappx.exe not found" }

$StageDir = Join-Path $DistDir "msix-stage"
if (Test-Path $StageDir) { Remove-Item -Recurse -Force $StageDir }
New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "Assets") | Out-Null
Copy-Item $StoreExe (Join-Path $StageDir "BatchPix.exe") -Force
Copy-Item $SharpDll (Join-Path $StageDir "libsharpyuv.dll") -Force
Copy-Item $WebpDll (Join-Path $StageDir "libwebp.dll") -Force
Copy-Item $ManifestSrc (Join-Path $StageDir "AppxManifest.xml") -Force
Copy-Item "$AssetsSrc\*" (Join-Path $StageDir "Assets") -Force

$OutMsix = Join-Path $DistDir "BatchPixByGrafiGrow.msix"
if (Test-Path $OutMsix) { Remove-Item -Force $OutMsix }
& $MakeAppx.FullName pack /o /d $StageDir /p $OutMsix
if ($LASTEXITCODE -ne 0) { throw "makeappx failed" }
Write-Host "Packed: $OutMsix" -ForegroundColor Green
