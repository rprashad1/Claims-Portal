$baseUrls = @('http://localhost:5000','http://localhost:5041')
function PostJson($path, $obj) {
    foreach ($b in $baseUrls) {
        try {
            $url = "${b}${path}"
            Write-Output "POST $url"
            $resp = Invoke-RestMethod -Method Post -Uri $url -Body (ConvertTo-Json $obj -Depth 10) -ContentType 'application/json' -ErrorAction Stop
            return @{resp=$resp; base=$b}
        } catch {
            Write-Output "POST to $b failed: $($_.Exception.Message)"
        }
    }
    throw "All POST attempts failed for $path"
}
$start = @{ VersionId = 2; ClaimNumber = 'C26000063'; SubClaimId = 670 }
$resp = PostJson '/api/workflow/instances/start' $start
$resp.resp | ConvertTo-Json -Depth 5 | Out-File (Join-Path $PSScriptRoot 'start_670_resp.json') -Encoding utf8
Write-Output "Started: $($resp.resp | ConvertTo-Json -Depth 5)"
