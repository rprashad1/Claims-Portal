Write-Output '--- Processes ---'
Get-Process -Name dotnet -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and ($_.Path -like '*Projects\ClaimsPortal*' -or $_.Path -like '*ClaimsPortal*') } |
    Select-Object Id,ProcessName,Path | Format-List

Write-Output '--- Netstat (5041) ---'
$lines = netstat -aon | Select-String ':5041' -SimpleMatch
if ($lines) { $lines } else { Write-Output 'No listener on :5041' }

Write-Output '--- HTTP HEAD / ---'
try {
    $r = Invoke-WebRequest -Uri 'http://localhost:5041' -Method Head -UseBasicParsing -TimeoutSec 5
    Write-Output "Status: $($r.StatusCode)"
} catch {
    Write-Output "HTTP error: $($_.Exception.Message)"
}

Write-Output '--- API: /api/workflow/instances/C26000063 ---'
try {
    $r = Invoke-RestMethod -Uri 'http://localhost:5041/api/workflow/instances/C26000063' -Method Get -ErrorAction Stop
    $r | ConvertTo-Json -Depth 6 | Write-Output
} catch {
    Write-Output "API error: $($_.Exception.Message)"
}
