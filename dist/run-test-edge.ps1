$procs = Get-CimInstance Win32_Process -Filter "Name = 'msedge.exe'"
foreach ($proc in $procs) {
  if ($proc.CommandLine -like "*edge-test-profile*") {
    Stop-Process -Id $proc.ProcessId -Force -ErrorAction SilentlyContinue
  }
}
Start-Sleep -Seconds 1
$edge = "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
$profile = "C:\edunotice\dist\edge-test-profile"
Start-Process $edge -ArgumentList @(
  "--user-data-dir=$profile",
  "--no-first-run",
  "--no-default-browser-check",
  "--disable-sync",
  "--enable-logging",
  "--log-file=C:\edunotice\dist\edge-test.log",
  "about:blank"
)
