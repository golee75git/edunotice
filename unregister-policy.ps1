$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$idPath = Join-Path $root "dist\extension-id.txt"
$id = ""
if (Test-Path -LiteralPath $idPath) { $id = (Get-Content -LiteralPath $idPath -Raw).Trim() }

function Open-Existing([string]$subkey) {
  return [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($subkey, $true)
}

function Remove-KeyIfEmpty([string]$subkey) {
  $key = Open-Existing $subkey
  if (-not $key) { return }
  $empty = @($key.GetValueNames()).Count -eq 0 -and @($key.GetSubKeyNames()).Count -eq 0
  $key.Close()
  if ($empty) { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKey($subkey) }
}

if ($id) {
  $force = Open-Existing "SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallForcelist"
  if ($force) {
    foreach ($name in @($force.GetValueNames())) {
      $data = [string]$force.GetValue($name)
      if ($data.StartsWith("${id};")) { $force.DeleteValue($name) }
    }
    $force.Close()
  }
}

$source = Open-Existing "SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallSources"
if ($source) {
  foreach ($name in @($source.GetValueNames())) {
    $data = [string]$source.GetValue($name)
    if ($data -eq "http://127.0.0.1/*" -or $data -like "http://127.0.0.1:*/*") { $source.DeleteValue($name) }
  }
  $source.Close()
}

Remove-KeyIfEmpty "SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallForcelist"
Remove-KeyIfEmpty "SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallSources"
Write-Output "removed"
