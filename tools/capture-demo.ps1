param(
    [string]$OutFile = "docs\demo.png",
    [int]$WaitSeconds = 5,
    [string]$ExtraArgs = "--demo"
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

Add-Type -ReferencedAssemblies System.Drawing @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class WinCap {
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public static bool MakeDpiAware() { return SetProcessDPIAware(); }

    public static int[] GetRect(IntPtr hWnd) {
        RECT r;
        if (!GetWindowRect(hWnd, out r)) return null;
        return new int[] { r.Left, r.Top, r.Right, r.Bottom };
    }

    public static bool Capture(IntPtr hWnd, string path, out string info) {
        int[] r = GetRect(hWnd);
        if (r == null) { info = "GetWindowRect failed"; return false; }
        int w = r[2] - r[0], h = r[3] - r[1];
        if (w <= 0 || h <= 0) { info = "invalid rect " + w + "x" + h; return false; }
        using (Bitmap bmp = new Bitmap(w, h)) {
            using (Graphics g = Graphics.FromImage(bmp)) {
                IntPtr hdc = g.GetHdc();
                bool ok = PrintWindow(hWnd, hdc, 2);
                g.ReleaseHdc(hdc);
                if (!ok) { info = "PrintWindow failed"; return false; }
            }
            bmp.Save(path, ImageFormat.Png);
        }
        info = w + "x" + h;
        return true;
    }
}
"@

$root = Split-Path -Parent $PSScriptRoot
[void][WinCap]::MakeDpiAware()
$exe = Join-Path $root 'ModbusPoll.exe'
if (-not (Test-Path $exe)) { throw "ModbusPoll.exe not found - run build.bat first" }

$target = Join-Path $root $OutFile
$dir = Split-Path -Parent $target
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }

$proc = Start-Process -FilePath $exe -ArgumentList $ExtraArgs -PassThru
try {
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        $proc.Refresh()
        if ($proc.HasExited) { throw "process exited early, code $($proc.ExitCode)" }
        if ($proc.MainWindowHandle -ne 0) { break }
        Start-Sleep -Milliseconds 250
    }
    $proc.Refresh()
    $hwnd = $proc.MainWindowHandle
    if ($hwnd -eq 0) { throw "main window not created" }

    Start-Sleep -Seconds $WaitSeconds
    $proc.Refresh()
    if ($proc.HasExited) { throw "process exited before capture, code $($proc.ExitCode)" }

    [void][WinCap]::ShowWindow($hwnd, 9)      # SW_RESTORE
    [void][WinCap]::SetForegroundWindow($hwnd)
    Start-Sleep -Milliseconds 800

    $info = ""
    if (-not [WinCap]::Capture($hwnd, $target, [ref]$info)) { throw "capture failed: $info" }
    Write-Output "saved: $target ($info)"
}
finally {
    if (-not $proc.HasExited) { $proc.CloseMainWindow() | Out-Null; Start-Sleep -Milliseconds 600 }
    if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
}
