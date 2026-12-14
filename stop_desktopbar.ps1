$procs = Get-Process -Name "DesktopBar" -ErrorAction SilentlyContinue
if (-not $procs) {
    Write-Output "No DesktopBar process found."
    exit 0
}
foreach ($p in $procs) {
    if ($p.MainWindowHandle -ne 0) { $null = $p.CloseMainWindow() }
}
Start-Sleep -Milliseconds 500
Get-Process -Name "DesktopBar" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Write-Output "Stopped DesktopBar."
