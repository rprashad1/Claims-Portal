$urls = @('http://localhost:5000','http://localhost:5041')
foreach($b in $urls) {
  Write-Output "Testing $b"
  try {
    $r = Invoke-RestMethod -Uri ($b + '/api/workflow/instances/C26000063') -Method Get -TimeoutSec 10 -ErrorAction Stop
    Write-Output "OK $b"
    $r | ConvertTo-Json -Depth 5
    exit 0
  } catch {
    Write-Output ("Fail " + $b + ": " + $_.Exception.Message)
  }
}
exit 2
