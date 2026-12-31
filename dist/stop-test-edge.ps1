$procs = Get-CimInstance Win32_Process -Filter "Name = 'msedge.exe'"
foreach ($proc in $procs) {
  if ($proc.CommandLine -like "*edge-test-profile*") {
    Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
  }
}
$computer = Get-CimInstance Win32_ComputerSystem
Write-Output ("Domain=" + $computer.Domain)
Write-Output ("PartOfDomain=" + $computer.PartOfDomain)
