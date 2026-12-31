param(
  [Parameter(Mandatory = $true)][string]$Root,
  [Parameter(Mandatory = $true)][string]$ExtensionId,
  [int]$Port = 47331,
  [int]$TimeoutSeconds = 300
)
$ErrorActionPreference = "Stop"

$crxBytes = [System.IO.File]::ReadAllBytes((Join-Path $Root "approval-notify.crx"))
$xmlBytes = [System.IO.File]::ReadAllBytes((Join-Path $Root "update.xml"))

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("http://127.0.0.1:$Port/")
$listener.Start()

$edgeUserData = Join-Path $env:LOCALAPPDATA "Microsoft\Edge\User Data"

function Test-ExtensionInstalled {
  if (-not (Test-Path -LiteralPath $edgeUserData)) { return $false }
  foreach ($dir in Get-ChildItem -LiteralPath $edgeUserData -Directory -ErrorAction SilentlyContinue) {
    $marker = Join-Path $dir.FullName "Extensions\$ExtensionId"
    if (Test-Path -LiteralPath $marker) { return $true }
  }
  return $false
}

$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$confirmed = $false
$pending = $listener.GetContextAsync()

while ((Get-Date) -lt $deadline) {
  if ($pending.Wait(300)) {
    $context = $pending.Result
    $response = $context.Response
    $path = $context.Request.Url.AbsolutePath
    try {
      if ($path -eq "/update.xml") {
        $response.ContentType = "text/xml; charset=utf-8"
        $response.ContentLength64 = $xmlBytes.Length
        $response.OutputStream.Write($xmlBytes, 0, $xmlBytes.Length)
      } elseif ($path -eq "/approval-notify.crx") {
        $response.ContentType = "application/x-chrome-extension"
        $response.ContentLength64 = $crxBytes.Length
        $response.OutputStream.Write($crxBytes, 0, $crxBytes.Length)
      } else {
        $response.StatusCode = 404
      }
    } finally {
      $response.OutputStream.Close()
    }
    $pending = $listener.GetContextAsync()
  }

  if (Test-ExtensionInstalled) {
    $confirmed = $true
    Start-Sleep -Seconds 2
    break
  }
}

$listener.Stop()
$listener.Close()

# 확장 설치 허용 경로(ExtensionInstallSources)는 이 임시 서버에서 받는 동안에만 필요하다.
# 자동 설치(ExtensionInstallForcelist)는 이 항목 없이도 동작하므로, 끝나면 지운다.
try {
  $sources = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey("SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallSources", $true)
  if ($sources) {
    foreach ($name in @($sources.GetValueNames())) {
      $data = [string]$sources.GetValue($name)
      if ($data -eq "http://127.0.0.1/*" -or $data -like "http://127.0.0.1:*/*") { $sources.DeleteValue($name) }
    }
    $empty = @($sources.GetValueNames()).Count -eq 0 -and @($sources.GetSubKeyNames()).Count -eq 0
    $sources.Close()
    if ($empty) { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey("SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallSources") }
  }
} catch {}

if ($confirmed) {
  Write-Output "INSTALL_CONFIRMED"
  exit 0
}
Write-Output "INSTALL_TIMEOUT"
exit 0
