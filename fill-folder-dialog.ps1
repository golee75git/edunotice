param(
  [Parameter(Mandatory = $true)][string]$Folder
)
$ErrorActionPreference = "Stop"

Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public class FolderDialogWatch {
  delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc lpEnumFunc, IntPtr lParam);
  [DllImport("user32.dll")] static extern int GetClassName(IntPtr hWnd, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  public static uint ProcessOf(IntPtr hWnd) { uint pid; GetWindowThreadProcessId(hWnd, out pid); return pid; }
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
  public static List<IntPtr> Dialogs() {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => {
      if (!IsWindowVisible(h)) return true;
      var cls = new StringBuilder(256);
      GetClassName(h, cls, cls.Capacity);
      if (cls.ToString() == "#32770") list.Add(h);
      return true;
    }, IntPtr.Zero);
    return list;
  }
  public static void Focus(IntPtr hWnd) {
    keybd_event(0x12, 0, 0, UIntPtr.Zero);
    SetForegroundWindow(hWnd);
    keybd_event(0x12, 0, 2, UIntPtr.Zero);
  }
}
"@

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient

$buttonNames = @("폴더 선택", "Select Folder")

# 확장 프로그램 폴더를 고르는 창인지 확인한다.
# 1) Edge 또는 크롬이 띄운 대화상자이고 2) 안에 "폴더 선택" 버튼이 있어야 한다.
# 다른 프로그램의 확인 창에는 경로를 붙여 넣거나 Enter를 누르지 않는다.
function Test-BrowserDialog([IntPtr]$hwnd) {
  try {
    $proc = Get-Process -Id ([FolderDialogWatch]::ProcessOf($hwnd)) -ErrorAction Stop
    return @("msedge", "chrome", "pickerhost") -contains $proc.ProcessName.ToLower()
  } catch { return $false }
}

function Find-SelectButton([IntPtr]$hwnd) {
  try {
    if (-not (Test-BrowserDialog $hwnd)) { return $null }
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($hwnd)
    if (-not $root) { return $null }
    foreach ($name in $buttonNames) {
      $cond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
      $found = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
      if ($found) { return $found }
    }
    return $null
  } catch { return $null }
}

$seen = New-Object "System.Collections.Generic.HashSet[IntPtr]"
foreach ($hwnd in [FolderDialogWatch]::Dialogs()) { [void]$seen.Add($hwnd) }

# 새 창이 다 그려지기 전일 수 있으므로 창마다 5초 동안 다시 확인한 뒤 제외한다.
$firstSeen = @{}
$deadline = (Get-Date).AddMinutes(3)
$dialog = [IntPtr]::Zero
while ((Get-Date) -lt $deadline) {
  foreach ($hwnd in [FolderDialogWatch]::Dialogs()) {
    if ($seen.Contains($hwnd)) { continue }
    if (-not $firstSeen.ContainsKey($hwnd)) { $firstSeen[$hwnd] = Get-Date }
    if (Test-BrowserDialog $hwnd) {
      if (Find-SelectButton $hwnd) {
        $dialog = $hwnd
        break
      }
      continue
    }
    if (((Get-Date) - $firstSeen[$hwnd]).TotalSeconds -gt 5) { [void]$seen.Add($hwnd) }
  }
  if ($dialog -ne [IntPtr]::Zero) { break }
  Start-Sleep -Milliseconds 400
}
if ($dialog -eq [IntPtr]::Zero) { exit 0 }
Start-Sleep -Milliseconds 300

[FolderDialogWatch]::Focus($dialog)
Start-Sleep -Milliseconds 200
Set-Clipboard -Value $Folder
[System.Windows.Forms.SendKeys]::SendWait("%d")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 100
[System.Windows.Forms.SendKeys]::SendWait("^v")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
Start-Sleep -Milliseconds 700

# Enter 뒤에도 같은 창이 남아 있으면 "폴더 선택"을 누른다.
$button = Find-SelectButton $dialog
if ($button) {
  try {
    $pattern = $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
  } catch {}
}
