$procs = Get-Process -Name dotnet -ErrorAction SilentlyContinue | Where-Object { $_.Path -and ($_.Path -like '*Projects\ClaimsPortal*' -or $_.Path -like '*ClaimsPortal*') }
foreach($p in $procs) {
  Write-Output "Killing DOTNET PID: $($p.Id) Path: $($p.Path)"
  Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Seconds 1
Write-Output "Starting ClaimsPortal..."
dotnet run --project 'c:\Projects\ClaimsPortal\ClaimsPortal.csproj'
