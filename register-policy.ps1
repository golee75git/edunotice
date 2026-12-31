$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root "dist"
trap {
  $_ | Out-File -FilePath (Join-Path $dist "policy-error.txt") -Encoding utf8
  exit 1
}
$req = Get-Content (Join-Path $dist "policy-request.json") -Raw -Encoding UTF8 | ConvertFrom-Json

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
  if ($data.StartsWith("$($req.id);")) { $forceName = $name; break }
}
if (-not $forceName) { $forceName = Next-ValueName $force }
$force.SetValue($forceName, "$($req.id);$($req.updateUrl)", [Microsoft.Win32.RegistryValueKind]::String)
$force.Close()

$updateUri = [Uri]$req.updateUrl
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

Set-Content -Path (Join-Path $dist "policy-ok.txt") -Value "ok" -Encoding ascii
