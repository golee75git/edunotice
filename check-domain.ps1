$ErrorActionPreference = "Stop"
$computer = Get-CimInstance Win32_ComputerSystem
if ($computer.PartOfDomain) {
  Write-Output "true"
} else {
  Write-Output "false"
}
