$connections = Get-NetTCPConnection -LocalPort 47331 -State Listen -ErrorAction SilentlyContinue
foreach ($connection in $connections) {
  $proc = Get-CimInstance Win32_Process -Filter "ProcessId = $($connection.OwningProcess)"
  if ($proc.Name -eq "node.exe") {
    Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
    Write-Output ("stopped " + $proc.ProcessId)
  }
}
