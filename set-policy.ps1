param(
  [Parameter(Mandatory = $true)][string]$Id,
  [Parameter(Mandatory = $true)][string]$UpdateUrl
)
$ErrorActionPreference = "Stop"

function Open-PolicyKey([string]$subkey) {
  $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($subkey)
  if (-not $key) { throw "정책 키를 만들지 못했습니다: $subkey" }
  return $key
}

function Next-ValueName($key) {
  $max = 0
  foreach ($name in @($key.GetValueNames())) {
    $number = 0
    if ([int]::TryParse($name, [ref]$number) -and $number -gt $max) { $max = $number }
  }
  return [string]($max + 1)
}

$force = Open-PolicyKey "SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallForcelist"
$forceName = $null
foreach ($name in @($force.GetValueNames())) {
  $data = [string]$force.GetValue($name)
  if ($data.StartsWith("$($Id);")) { $forceName = $name; break }
}
if (-not $forceName) { $forceName = Next-ValueName $force }
$force.SetValue($forceName, "$($Id);$($UpdateUrl)", [Microsoft.Win32.RegistryValueKind]::String)
$force.Close()

$updateUri = [Uri]$UpdateUrl
$pattern = "http://127.0.0.1:$($updateUri.Port)/*"
$source = Open-PolicyKey "SOFTWARE\Policies\Microsoft\Edge\ExtensionInstallSources"
foreach ($name in @($source.GetValueNames())) {
  $data = [string]$source.GetValue($name)
  $ours = $data -eq "http://127.0.0.1/*" -or $data -like "http://127.0.0.1:*/*"
  if ($ours -and $data -ne $pattern) { $source.DeleteValue($name) }
}
$exists = $false
foreach ($name in @($source.GetValueNames())) {
  if ([string]$source.GetValue($name) -eq $pattern) { $exists = $true }
}
if (-not $exists) {
  $source.SetValue((Next-ValueName $source), $pattern, [Microsoft.Win32.RegistryValueKind]::String)
}
$source.Close()

Write-Output "ok"
