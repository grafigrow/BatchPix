param(
    [string]$Version = "1.0.0",
    [ValidateSet("Direct", "Store")]
    [string]$Edition = "Direct",
    [switch]$SkipInstaller
)

$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $PSScriptRoot
$SrcDir = Join-Path $RootDir "src"
$LibDir = Join-Path $RootDir "lib"
$AssetsDir = Join-Path $RootDir "assets"
$DistDir = Join-Path $RootDir "dist"
$PortableStage = Join-Path $DistDir "portable\BatchPix-v$Version-Portable"

Write-Host "==> Building BatchPix v$Version ($Edition Edition)" -ForegroundColor Cyan

$Csc = @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $Csc) { throw "Could not find csc.exe (.NET Framework 4.x)." }

$SharpDll = Join-Path $LibDir "libsharpyuv.dll"
$SharpGz = Join-Path $LibDir "libsharpyuv.dll.gz"
$WebpDll = Join-Path $LibDir "libwebp.dll"
$WebpGz = Join-Path $LibDir "libwebp.dll.gz"
foreach ($req in @($SharpDll, $SharpGz, $WebpDll, $WebpGz)) {
    if (-not (Test-Path $req)) { throw "Missing $req" }
}

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$OutExe = if ($Edition -eq "Store") { Join-Path $DistDir "BatchPixStore.exe" } else { Join-Path $DistDir "BatchPix.exe" }
$IconPath = Join-Path $AssetsDir "app.ico"
$ManifestPath = Join-Path $SrcDir "app.manifest"
$CsFiles = Get-ChildItem -Path $SrcDir -Filter "*.cs" | ForEach-Object { $_.FullName }

$CscArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/codepage:65001",
    "/utf8output",
    "/r:System.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Core.dll",
    "/resource:$SharpGz,BatchPix.libsharpyuv.dll.gz",
    "/resource:$WebpGz,BatchPix.libwebp.dll.gz",
    "/win32manifest:$ManifestPath",
    "/out:$OutExe"
)
if ($Edition -eq "Store") {
    $CscArgs += "/define:STORE_EDITION"
}
if (Test-Path $IconPath) {
    $CscArgs += "/win32icon:$IconPath"
}
$CscArgs += $CsFiles

Write-Host "==> Compiling x64 binary with embedded MIT/BSD libwebp..."
& $Csc @CscArgs
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $OutExe)) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Copy-Item $SharpDll (Join-Path $DistDir "libsharpyuv.dll") -Force
Copy-Item $WebpDll (Join-Path $DistDir "libwebp.dll") -Force
$ExeInfo = Get-Item $OutExe
Write-Host "    Compiled: $($ExeInfo.FullName) ($($ExeInfo.Length) bytes)" -ForegroundColor Green

if ($Edition -eq "Direct") {
    if (Test-Path (Join-Path $DistDir "portable")) { Remove-Item -Recurse -Force (Join-Path $DistDir "portable") }
    New-Item -ItemType Directory -Force -Path $PortableStage | Out-Null
    Copy-Item $OutExe (Join-Path $PortableStage "BatchPix.exe")
    Copy-Item $SharpDll (Join-Path $PortableStage "libsharpyuv.dll")
    Copy-Item $WebpDll (Join-Path $PortableStage "libwebp.dll")
    if (Test-Path $IconPath) { Copy-Item $IconPath (Join-Path $PortableStage "app.ico") }
    Copy-Item (Join-Path $RootDir "LICENSE") (Join-Path $PortableStage "LICENSE")
    Copy-Item (Join-Path $RootDir "README.md") (Join-Path $PortableStage "README.md")

    $PortableZip = Join-Path $DistDir "BatchPix-v$Version-Portable-win.zip"
    if (Test-Path $PortableZip) { Remove-Item $PortableZip -Force }
    Compress-Archive -Path "$PortableStage\*" -DestinationPath $PortableZip -CompressionLevel Optimal
    Write-Host "    Packaged Portable ZIP: $PortableZip" -ForegroundColor Green

    if (-not $SkipInstaller) {
        $Iscc = @("C:\Program Files (x86)\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "C:\Program Files\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
        if ($Iscc) {
            $IssPath = Join-Path $RootDir "installer\BatchPix.iss"
            Write-Host "==> Building Windows Setup Installer with $Iscc"
            & $Iscc "/DMyAppVersion=$Version" $IssPath
            if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed" }
            Write-Host "    Built Setup Installer: $(Join-Path $DistDir "BatchPix-v$Version-Setup.exe")" -ForegroundColor Green
        }
    }

    $Artifacts = Get-ChildItem -Path $DistDir -File | Where-Object { $_.Name -match '^(BatchPix\.exe|BatchPix-.*\.(exe|zip))$' } | Sort-Object Name
    $SumLines = foreach ($f in $Artifacts) {
        $h = (Get-FileHash -Path $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$h  $($f.Name)"
    }
    $SumFile = Join-Path $DistDir "SHA256SUMS.txt"
    $SumLines | Out-File -FilePath $SumFile -Encoding utf8
    Write-Host "==> Checksums written to $SumFile" -ForegroundColor Green
    Get-Content $SumFile
}
