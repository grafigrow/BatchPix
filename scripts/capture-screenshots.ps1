$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $PSScriptRoot
$OutDir = Join-Path $RootDir "store-assets\screenshots"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$ExePath = Join-Path $RootDir "dist\BatchPixStore.exe"
if (-not (Test-Path $ExePath)) { $ExePath = Join-Path $RootDir "dist\BatchPix.exe" }
if (-not (Test-Path $ExePath)) { throw "Missing compiled BatchPix binary. Run build.ps1 first." }

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
[Reflection.Assembly]::LoadFrom($ExePath) | Out-Null
[BatchPix.NativeMethods]::EnableHighDpi()

$tmpSettings = Join-Path $env:TEMP "batchpix_cap_tmp.ini"
Remove-Item $tmpSettings -Force -ErrorAction SilentlyContinue

$stages = @(
    @{ Stage = 0; File = "01-batch-queue-savings.png" },
    @{ Stage = 1; File = "02-resize-webp-presets.png" },
    @{ Stage = 2; File = "03-watermark-bulk-rename.png" },
    @{ Stage = 3; File = "04-multicore-privacy.png" }
)

foreach ($s in $stages) {
    $form = [BatchPix.BatchPixMainForm]::new($tmpSettings)
    $form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::None
    $form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
    $form.Bounds = [System.Drawing.Rectangle]::new(0, 0, 1920, 1080)
    $form.Show()
    $form.LoadShowcaseSnapshot($s.Stage)
    [System.Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 150
    [System.Windows.Forms.Application]::DoEvents()
    $bmp = New-Object System.Drawing.Bitmap(1920, 1080)
    $form.DrawToBitmap($bmp, [System.Drawing.Rectangle]::new(0, 0, 1920, 1080))
    $out = Join-Path $OutDir $s.File
    $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $form.Close()
    $form.Dispose()
    Write-Host "Saved full-screen $out (1920x1080)" -ForegroundColor Green
}

Remove-Item $tmpSettings -Force -ErrorAction SilentlyContinue
Write-Host "ALL BATCHPIX FULL-SCREEN SCREENSHOTS CAPTURED in $OutDir" -ForegroundColor Cyan
