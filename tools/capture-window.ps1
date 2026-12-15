# Captures the largest top-level window owned by a process name to a PNG.
# PrintWindow first (works while occluded), falling back to a screen blit for
# GPU-composited windows that paint nothing into the WM_PRINT path. Picking the
# largest window matters: Discord owns several tiny helper windows, and the
# first MainWindowHandle is not always the real one.
param(
    [Parameter(Mandatory = $true)][string]$ProcessName,
    [Parameter(Mandatory = $true)][string]$OutPath
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Win {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
}
"@

$candidates = @()
foreach ($p in Get-Process -Name $ProcessName -ErrorAction SilentlyContinue) {
    if ($p.MainWindowHandle -eq 0) { continue }
    $r = New-Object Win+RECT
    if (-not [Win]::GetWindowRect($p.MainWindowHandle, [ref]$r)) { continue }
    $w = $r.Right - $r.Left
    $h = $r.Bottom - $r.Top
    if ($w -le 0 -or $h -le 0) { continue }
    $candidates += [pscustomobject]@{
        Pid = $p.Id; Handle = $p.MainWindowHandle; W = $w; H = $h
        Area = [int64]$w * $h; Title = $p.MainWindowTitle
    }
}

if ($candidates.Count -eq 0) { Write-Error "no window for $ProcessName"; exit 1 }
$pick = $candidates | Sort-Object Area -Descending | Select-Object -First 1
$hwnd = $pick.Handle

[void][Win]::ShowWindow($hwnd, 5)
[void][Win]::SetForegroundWindow($hwnd)
Start-Sleep -Milliseconds 800

$r = New-Object Win+RECT
[void][Win]::GetWindowRect($hwnd, [ref]$r)
$w = $r.Right - $r.Left
$h = $r.Bottom - $r.Top

$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
$ok = [Win]::PrintWindow($hwnd, $hdc, 2)
$g.ReleaseHdc($hdc)
$g.Dispose()

if (-not $ok) {
    $bmp.Dispose()
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size $w, $h))
    $g.Dispose()
}

$bmp.Save($OutPath, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Output "saved $OutPath ($w x $h) pid=$($pick.Pid) title='$($pick.Title)' printwindow=$ok"
