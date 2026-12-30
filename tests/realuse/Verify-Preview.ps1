#requires -Version 7.0
<#!
    Windows 화면보호기 설정이 호출하는 것과 같은 '/p <hwnd>' 경로를 검증한다.
    Win32 부모 창을 만들고, 내보낸 .scr을 /p로 띄워 자식 창으로 임베드되는지,
    미리보기 픽셀이 시간에 따라 변하는지 확인한다.
#>
[CmdletBinding()]
param(
    [string]$ScreenSaver = (Join-Path ([IO.Path]::GetTempPath()) 'wssc_ui_verify\UIExport.scr')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class PreviewNative
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    public static List<string> Children(IntPtr parent, uint targetPid)
    {
        var result = new List<string>();
        EnumChildWindows(parent, (hWnd, _) =>
        {
            uint pid;
            GetWindowThreadProcessId(hWnd, out pid);
            if (pid == targetPid)
            {
                var title = new StringBuilder(256);
                var className = new StringBuilder(256);
                GetWindowText(hWnd, title, title.Capacity);
                GetClassName(hWnd, className, className.Capacity);
                result.Add($"{hWnd}|{className}|{title}|visible={IsWindowVisible(hWnd)}");
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }
}
'@

$failures = [System.Collections.Generic.List[string]]::new()
function Check([bool]$condition, [string]$name) {
    Write-Host ("{0}  {1}" -f $(if ($condition) { 'PASS' } else { 'FAIL' }), $name)
    if (-not $condition) { $failures.Add($name) }
}
function Get-Shot([System.Windows.Forms.Form]$form) {
    $rect = [PreviewNative+RECT]::new()
    [void][PreviewNative]::GetWindowRect($form.Handle, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = [System.Drawing.Bitmap]::new($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $hdc = $graphics.GetHdc()
        try { [void][PreviewNative]::PrintWindow($form.Handle, $hdc, 2) }
        finally { $graphics.ReleaseHdc($hdc) }
        $stream = [IO.MemoryStream]::new()
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        return [Convert]::ToBase64String($stream.ToArray())
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
}

if (-not (Test-Path $ScreenSaver)) { throw "미리보기에 사용할 .scr이 없습니다: $ScreenSaver" }

$logPath = Join-Path $env:LOCALAPPDATA 'AhBiYout Screen SaverCraft\error.log'
$logBefore = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }

$form = [System.Windows.Forms.Form]::new()
$form.Width = 420
$form.Height = 300
$form.TopMost = $true
$proc = $null
$sProc = $null
try {
    $form.Show()
    $form.Activate()
    [System.Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 500
    $handle = $form.Handle.ToInt64()
    "HOST handle=$handle"

    # .scr은 ShellExecute로 열면 Windows가 인자를 /S로 바꾸므로 CreateProcess로 직접 실행한다.
    $psi = [Diagnostics.ProcessStartInfo]::new($ScreenSaver)
    $psi.Arguments = "/p $handle"
    $psi.UseShellExecute = $false
    $proc = [Diagnostics.Process]::Start($psi)
    Start-Sleep -Seconds 2
    Check (-not $proc.HasExited) '/p 프로세스 실행 중'
    if ($proc.HasExited) { throw "/p 프로세스가 종료되었습니다. exit=$($proc.ExitCode)" }

    $children = @()
    for ($i = 0; $i -lt 10; $i++) {
        $children = @([PreviewNative]::Children($form.Handle, [uint32]$proc.Id))
        if ($children.Count -gt 0) { break }
        Start-Sleep -Milliseconds 500
    }
    Check ($children.Count -gt 0) '/p 자식 창이 부모에 임베드됨'
    foreach ($child in $children) { "  CHILD $child" }

    $first = Get-Shot $form
    Start-Sleep -Milliseconds 900
    $second = Get-Shot $form
    Check ($first -ne $second) '미리보기 프레임이 시간에 따라 변화'

    # /s 검증 전에 /p 미리보기와 TopMost 호스트 창을 정리한다.
    # 호스트가 포커스를 쥐고 있으면 런타임 창이 렌더 전에 Deactivated되어 정상적으로 즉시 종료된다.
    if ($proc -and -not $proc.HasExited) {
        Stop-Process -Id $proc.Id -Force
        $proc.WaitForExit(5000) | Out-Null
    }
    $proc = $null
    $form.Hide()
    [System.Windows.Forms.Application]::DoEvents()
    Start-Sleep -Milliseconds 300

    # /s 뒤에 숫자 인자가 붙어도 전체화면 런타임으로 실행되어야 한다.
    $psi = [Diagnostics.ProcessStartInfo]::new($ScreenSaver)
    $psi.UseShellExecute = $false
    $psi.ArgumentList.Add('/s')
    $psi.ArgumentList.Add('12345')
    $sProc = [Diagnostics.Process]::Start($psi)
    $sRoot = [System.Windows.Automation.AutomationElement]::RootElement
    $sCond = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, [int]$sProc.Id),
        [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, 'AhBiYout Screen SaverCraft'))
    $sWindow = $null
    for ($i = 0; $i -lt 20 -and $null -eq $sWindow; $i++) {
        Start-Sleep -Milliseconds 250
        if ($sProc.HasExited) { break }
        $sWindow = $sRoot.FindFirst([System.Windows.Automation.TreeScope]::Children, $sCond)
    }
    Check ($null -ne $sWindow) '/s <숫자> 인자도 전체화면 런타임으로 실행'
    if (-not $sProc.HasExited) { Stop-Process -Id $sProc.Id -Force }

    $logAfter = if (Test-Path $logPath) { (Get-Item $logPath).LastWriteTime } else { $null }
    Check ($logBefore -eq $logAfter) '/p 실행 중 오류 로그 없음'
}
catch {
    Write-Host "FAIL  예외: $($_.Exception.Message)"
    $failures.Add('예외 없이 완료')
}
finally {
    if ($sProc -and -not $sProc.HasExited) { Stop-Process -Id $sProc.Id -Force }
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force }
    $form.Close()
    $form.Dispose()
}

if ($failures.Count -gt 0) { Write-Host "실패: $($failures.Count)건"; exit 1 }
Write-Host '/p 미리보기 실사용 검증 통과'
exit 0
