# Runs every other .ps1 script in this folder, one after another. A new script added here is picked up automatically,
# so it must run with no arguments. A failed script does not stop the rest.
$ErrorActionPreference = "Stop"

$shell = (Get-Process -Id $PID).Path # the same PowerShell that is running this script
$scripts = @(Get-ChildItem -Path $PSScriptRoot -Filter *.ps1 | Where-Object { $_.Name -ne "update-all.ps1" } | Sort-Object Name)
$failed = @()

foreach ($script in $scripts) {
    Write-Host ""
    Write-Host "== $($script.Name) ==" -ForegroundColor Cyan
    # A separate process, so one script's errors, exit or variables do not affect the others.
    & $shell -NoProfile -ExecutionPolicy Bypass -File $script.FullName
    if ($LASTEXITCODE -ne 0) { $failed += $script.Name }
}

Write-Host ""
if ($failed.Count -gt 0) {
    Write-Host "Failed ($($failed.Count) of $($scripts.Count)): $($failed -join ', ')" -ForegroundColor Red
    exit 1
}
Write-Host "All $($scripts.Count) scripts finished." -ForegroundColor Green
