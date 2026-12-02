# Chụp ảnh giao diện Phấn Trắng từ các cờ khởi động (--demo, --settings, --guide, --menu-shot, --bar-shot…).
# Dùng trên CI (windows-latest) để soát giao diện, lấy ảnh cho Store và Hướng dẫn; không bao giờ làm đỏ build.
#
#   powershell -ExecutionPolicy Bypass -File tests\screenshots.ps1            chụp hết vào dist\giao-dien
#   powershell -ExecutionPolicy Bypass -File tests\screenshots.ps1 -List      chỉ liệt kê ảnh và cờ, không mở app
#   -Only demo,settings-basic     chỉ chụp vài ảnh · -Exe <đường dẫn> · -OutDir <thư mục>
#
# Mỗi ảnh chạy app trong một hồ sơ tạm riêng (USERPROFILE + APPDATA tạm: .NET lấy thư mục AppData từ hồ sơ,
# không từ biến APPDATA), caidat.ini có usageStats=0 nên không gửi gì lên /api/u, welcomeShown=1 (trừ ảnh welcome).
# Không đụng cài đặt thật của máy. Nếu Phấn Trắng đang chạy (một bản duy nhất) thì dừng, không tắt bản đó.
param(
    [switch]$List,
    [string[]]$Only,
    [string]$Exe,
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $root 'dist\PhanTrang.exe' }
if (-not $OutDir) { $OutDir = Join-Path $root 'dist\giao-dien' }

# tên ảnh · cờ · giây đợi · khoá thêm cho caidat.ini
$shots = @(
    @{ Name = 'menu-khay';               Args = @('--menu-shot={png}');                  Wait = 3 },
    @{ Name = 'nut-gon-100';             Args = @('--bar-shot={png}');                   Wait = 3 },
    @{ Name = 'nut-gon-125';             Args = @('--bar-shot={png}', '--scale=1.25');   Wait = 3 },
    @{ Name = 'nut-gon-150';             Args = @('--bar-shot={png}', '--scale=1.5');    Wait = 3 },
    @{ Name = 'nut-gon-co-nho-100';      Args = @('--bar-shot={png}');                   Wait = 3; Ini = @{ toolbarSize = 's' } },
    @{ Name = 'nut-day-du-100';          Args = @('--bar-shot={png}');                   Wait = 3; Ini = @{ toolbarLayout = 'full' } },
    @{ Name = 'nut-day-du-150';          Args = @('--bar-shot={png}', '--scale=1.5');    Wait = 3; Ini = @{ toolbarLayout = 'full' } },
    @{ Name = 'nut-them-100';            Args = @('--bar-shot={png}', '--popup=extra');  Wait = 3 },
    @{ Name = 'nut-them-150';            Args = @('--bar-shot={png}', '--popup=extra', '--scale=1.5'); Wait = 3 },
    @{ Name = 'hai-thanh-hai-man';       Args = @('--bars-shot={png}');                  Wait = 3 },   # YC-040: thanh của hai màn giả, mỗi thanh theo bảng của nó
    @{ Name = 'khung-lop-hoc-100';       Args = @('--panel-shot={png}');                 Wait = 3 },
    @{ Name = 'khung-lop-hoc-125';       Args = @('--panel-shot={png}', '--scale=1.25'); Wait = 3 },
    @{ Name = 'khung-lop-hoc-thu';       Args = @('--panel-shot={png}', '--folded');     Wait = 3 },
    @{ Name = 'thanh-gon-ngoai-bang';    Args = @('--on');                               Wait = 3 },
    @{ Name = 'thanh-day-du-ngoai-bang'; Args = @('--on');                               Wait = 3; Ini = @{ toolbarLayout = 'full' } },
    @{ Name = 'them-ngoai-bang';         Args = @('--on', '--popup=extra');              Wait = 3 },
    @{ Name = 'demo';                    Args = @('--demo');                             Wait = 4 },
    @{ Name = 'demo-thanh-day-du';       Args = @('--demo');                             Wait = 4; Ini = @{ toolbarLayout = 'full' } },
    @{ Name = 'demo-board';              Args = @('--demo', '--demo-board');             Wait = 4 },
    @{ Name = 'demo-them';               Args = @('--demo', '--popup=extra');            Wait = 4 },
    @{ Name = 'demo-type';               Args = @('--demo-type');                        Wait = 4 },
    @{ Name = 'demo-image';              Args = @('--demo-image');                       Wait = 4 },
    @{ Name = 'hinh';                    Args = @('--on', '--tool=shape', '--popup=tool:shape'); Wait = 3 },
    @{ Name = 'settings-basic';          Args = @('--settings', '--page=basic');        Wait = 3 },
    @{ Name = 'settings-advanced';       Args = @('--settings', '--page=advanced');     Wait = 3 },
    @{ Name = 'settings-about';          Args = @('--settings', '--page=about');        Wait = 3 },
    @{ Name = 'settings-old-pointer';    Args = @('--settings', '--page=pointer');      Wait = 3 },   # id cũ → Cơ bản
    @{ Name = 'guide';                   Args = @('--guide');                            Wait = 3 },
    @{ Name = 'guide-bangden';           Args = @('--guide=bangden');                    Wait = 3 },
    @{ Name = 'welcome';                 Args = @('--welcome');                          Wait = 3; Welcome = $true }
)
if ($Only) { $Only = @($Only | ForEach-Object { $_ -split ',' }); $shots = @($shots | Where-Object { $Only -contains $_.Name }) }   # -File gives "a,b" as one string

function Get-IniText($shot) {
    $ini = [ordered]@{ usageStats = '0' }
    if (-not $shot.Welcome) { $ini['welcomeShown'] = '1' }
    if ($shot.Ini) { foreach ($k in $shot.Ini.Keys) { $ini[$k] = $shot.Ini[$k] } }
    ($ini.Keys | ForEach-Object { "$_=$($ini[$_])" }) -join "`r`n"
}

if ($List) {
    foreach ($s in $shots) {
        $ini = (Get-IniText $s) -replace "`r`n", ' '
        "{0,-26} {1,-45} [{2}]" -f "$($s.Name).png", ($s.Args -join ' '), $ini
    }
    return
}

Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ShotNative {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint param, IntPtr p, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    // SRCCOPY | CAPTUREBLT: also the layered windows (drawing layer, toolbar); Graphics.CopyFromScreen refuses this flag
    public static bool Grab(IntPtr dst, int left, int top, int w, int h) {
        IntPtr screen = GetDC(IntPtr.Zero);
        try { return BitBlt(dst, 0, 0, w, h, screen, left, top, 0x00CC0020 | 0x40000000); }
        finally { ReleaseDC(IntPtr.Zero, screen); }
    }
}
'@
[void][ShotNative]::SetProcessDPIAware()   # chụp đúng điểm ảnh thật khi màn hình phóng to

function Test-Running {
    $m = $null
    if ([System.Threading.Mutex]::TryOpenExisting('PhanTrang-SingleInstance', [ref]$m)) { $m.Dispose(); return $true }
    return $false
}

function Stop-App($proc) {
    # thoát êm qua tín hiệu riêng của app (chỉ khi chính script này mở nó), rồi mới buộc tắt
    try { $ev = [System.Threading.EventWaitHandle]::OpenExisting('PhanTrang-Quit'); [void]$ev.Set(); $ev.Dispose() } catch { }
    if (-not $proc.WaitForExit(4000)) { try { $proc.Kill(); [void]$proc.WaitForExit(3000) } catch { } }
    [void][ShotNative]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 0)   # trả con trỏ chuột hệ thống nếu app bị tắt khi đang ẩn
}

function Save-Screen($path) {
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $dc = $g.GetHdc()
            try { if (-not [ShotNative]::Grab($dc, $b.Left, $b.Top, $b.Width, $b.Height)) { throw "BitBlt lỗi (phiên không có màn hình?)" } }
            finally { $g.ReleaseHdc($dc) }
        } finally { $g.Dispose() }
        $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $bmp.Dispose() }
}

function Get-Colours($path) {
    # số màu khác nhau trên lưới 32×32 điểm: 1 nghĩa là ảnh trơn (đen/trống), không có gì để xem
    $bmp = [System.Drawing.Bitmap]::FromFile($path)
    try {
        $seen = @{}
        for ($i = 0; $i -lt 32; $i++) { for ($j = 0; $j -lt 32; $j++) {
            $seen[$bmp.GetPixel([int](($bmp.Width - 1) * $i / 31), [int](($bmp.Height - 1) * $j / 31)).ToArgb()] = 1 } }
        return $seen.Count
    } finally { $bmp.Dispose() }
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
$report = New-Object System.Collections.Generic.List[string]
function Note($line) { Write-Host $line; $report.Add($line) }

$screens = [System.Windows.Forms.Screen]::AllScreens | ForEach-Object { "$($_.Bounds.Width)x$($_.Bounds.Height)" + $(if ($_.Primary) { ' (chính)' } else { '' }) }
Note ("Màn hình: " + ($screens -join ', ') + " · vùng ảo " + [System.Windows.Forms.SystemInformation]::VirtualScreen.Size)
Note ("Phiên tương tác: " + [Environment]::UserInteractive + " · người dùng " + [Environment]::UserName)

if (-not (Test-Path $Exe)) { Note "Không có $Exe (build lỗi?): không chụp gì."; $report | Set-Content (Join-Path $OutDir 'tom-tat.txt') -Encoding UTF8; exit 0 }
if (Test-Running) { Note "Phấn Trắng đang chạy trên máy này (một bản duy nhất): không chụp, không tắt bản đang chạy."; exit 0 }

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('phantrang-anh-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$ok = 0; $bad = 0
$oldProfile = $env:USERPROFILE; $oldAppData = $env:APPDATA
try {
    foreach ($s in $shots) {
        $png = Join-Path $OutDir "$($s.Name).png"
        Remove-Item $png -ErrorAction SilentlyContinue
        $home2 = Join-Path $scratch $s.Name
        $appData = Join-Path $home2 'AppData\Roaming'
        $settingsDir = Join-Path $appData 'PhanTrang'
        $proc = $null
        try {
            New-Item -ItemType Directory -Force $settingsDir | Out-Null
            [IO.File]::WriteAllText((Join-Path $settingsDir 'caidat.ini'), (Get-IniText $s), (New-Object System.Text.UTF8Encoding $false))
            $args2 = @($s.Args | ForEach-Object { $_.Replace('{png}', $png) })
            # hồ sơ tạm cho tiến trình con: Environment.GetFolderPath(ApplicationData) đi theo USERPROFILE
            $env:USERPROFILE = $home2; $env:APPDATA = $appData
            $psi = New-Object System.Diagnostics.ProcessStartInfo $Exe
            $psi.Arguments = ($args2 | ForEach-Object { '"' + $_ + '"' }) -join ' '
            $psi.UseShellExecute = $false
            $psi.WorkingDirectory = Split-Path -Parent $Exe
            $proc = [System.Diagnostics.Process]::Start($psi)
            $env:USERPROFILE = $oldProfile; $env:APPDATA = $oldAppData
            Start-Sleep -Seconds $s.Wait
            if ($proc.HasExited) { throw "app đã thoát sớm (mã $($proc.ExitCode))" }
            if (-not ($s.Args | Where-Object { $_ -like '--menu-shot=*' -or $_ -like '--bar-shot=*' })) { Save-Screen $png }   # menu-khay, nut-*: app tự lưu ảnh, không chụp màn hình
            if (-not (Test-Path $png)) { throw 'không ra tệp ảnh' }
            $colours = Get-Colours $png
            if ($colours -le 1) { throw "ảnh trơn một màu (phiên không có màn hình thật?)" }
            Note ("ok   {0,-26} {1}" -f "$($s.Name).png", ($s.Args -join ' '))
            $ok++
        } catch {
            Note ("LỖI {0,-26} {1}: {2}" -f "$($s.Name).png", ($s.Args -join ' '), $_.Exception.Message)
            $bad++
        } finally {
            $env:USERPROFILE = $oldProfile; $env:APPDATA = $oldAppData
            if ($proc) { Stop-App $proc }
            $log = Join-Path $settingsDir 'nhatky.txt'
            if (Test-Path $log) { Get-Content $log -Encoding UTF8 | ForEach-Object { Note "     nhật kí app: $_" } }
            # dữ liệu "chưa từng gửi" giữ nguyên: không có deviceId nghĩa là Usage không bật
            $ini = Join-Path $settingsDir 'caidat.ini'
            if ((Test-Path $ini) -and (Select-String -Path $ini -Pattern '^deviceId=.+' -Quiet)) { Note "     CẢNH BÁO: caidat.ini có deviceId (đếm ẩn danh đã bật?)" }
        }
    }
} finally {
    $env:USERPROFILE = $oldProfile; $env:APPDATA = $oldAppData
    Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
}
Note "Xong: $ok ảnh, $bad lỗi → $OutDir"
$report | Set-Content (Join-Path $OutDir 'tom-tat.txt') -Encoding UTF8
exit 0   # chụp ảnh không bao giờ làm đỏ build; build + test là cổng chính
