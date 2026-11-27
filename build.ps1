# Builds dist\PhanTrang.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
# No Visual Studio or .NET SDK needed. Also makes dist\PhanTrang-Windows.zip for the website.
#   -OutDir <folder>   build somewhere else (e.g. for the Store package) and leave dist\ and a running copy alone
param([string]$OutDir)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = if ($OutDir) { $OutDir } else { Join-Path $root 'dist' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

New-Item -ItemType Directory -Force $dist | Out-Null
if (-not $OutDir) {
    $stop = Join-Path $root 'tools\stop-app.ps1'   # maintainer-only helper, not in the public repository
    if (Test-Path $stop) { & $stop; Start-Sleep -Milliseconds 300 }   # ask a running copy to close properly; never leave the pointer hidden
}

# App icon: the chalk-on-green-board mark, drawn here and packed as PNG-in-ICO (256, 48, 32, 16).
$ico = Join-Path $root 'build\app.ico'
New-Item -ItemType Directory -Force (Split-Path $ico) | Out-Null
Add-Type -AssemblyName System.Drawing
function Draw-Logo([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($size / 96.0, $size / 96.0)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(4, 4, 52, 52, 180, 90); $path.AddArc(40, 4, 52, 52, 270, 90); $path.AddArc(40, 40, 52, 52, 0, 90); $path.AddArc(4, 40, 52, 52, 90, 90); $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(30, 74, 59))), $path)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(190, 244, 241, 230)), 4
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawBezier($pen, 18, 74, 30, 64, 42, 82, 54, 72)
    $g.TranslateTransform(50, 44); $g.RotateTransform(-35)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(244, 241, 230))), -28, -10, 56, 20)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)), -24, -10, 50, 6)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(226, 218, 202))), -28, -9, 11, 18)
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return ,$ms.ToArray()
}
$sizes = 256, 48, 32, 16
$pngs = $sizes | ForEach-Object { ,(Draw-Logo $_) }
$w = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($ico))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()
[System.IO.File]::WriteAllBytes((Join-Path $root 'build\logo-256.png'), $pngs[0])

# «Cập nhật» asks the Microsoft Store itself (Windows.Services.Store): Windows' own API descriptions (WinMetadata\*.winmd,
# in every Windows 10/11) and the .NET Framework's bridge to them. Written to build\winrt.rsp so tests\run-tests.ps1 uses the same.
$fw = Split-Path $csc
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
if (-not (Test-Path (Join-Path $winmd 'Windows.Services.winmd'))) { $winmd = Join-Path $env:WINDIR 'Sysnative\WinMetadata' }   # 32-bit PowerShell on 64-bit Windows
# (src\StoreUpdate.cs awaits the Store by hand, so System.Runtime.WindowsRuntime.dll, bound to the SDK's single Windows.winmd, is not needed.)
$need = @((Join-Path $winmd 'Windows.Services.winmd'), (Join-Path $winmd 'Windows.Foundation.winmd'), (Join-Path $fw 'System.Runtime.dll'))
$missing = @($need | Where-Object { -not (Test-Path $_) })
if ($missing.Count -gt 0) { throw ("Thiếu tệp để dựng nút Cập nhật (cần Windows 10/11 và .NET Framework 4.5 trở lên): " + ($missing -join ', ')) }
$rsp = Join-Path $root 'build\winrt.rsp'
$refs = @(Get-ChildItem $winmd -Filter *.winmd | ForEach-Object { '/r:"' + $_.FullName + '"' }) + @('/r:"' + (Join-Path $fw 'System.Runtime.dll') + '"')
[System.IO.File]::WriteAllLines($rsp, $refs)

$sources = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /codepage:65001 /target:winexe /optimize+ /unsafe /platform:anycpu "/out:$dist\PhanTrang.exe" "/win32icon:$ico" `
    "/win32manifest:$root\src\app.manifest" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Xml.dll /r:System.Xml.Linq.dll "@$rsp" $sources
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$fonts = Join-Path $dist 'assets\fonts'
New-Item -ItemType Directory -Force $fonts | Out-Null
Copy-Item (Join-Path $root 'assets\fonts\*') $fonts -Force
Copy-Item (Join-Path $root 'README.md') $dist -Force -ErrorAction SilentlyContinue

if (-not $OutDir) {
    $zip = Join-Path $root 'PhanTrang-Windows.zip'
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path (Join-Path $dist 'PhanTrang.exe'), (Join-Path $dist 'assets'), (Join-Path $dist 'README.md') -DestinationPath $zip
}
Write-Host "Built $dist\PhanTrang.exe"
