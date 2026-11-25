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
# Start BI for insured driver (658)
$start1 = @{ VersionId = 2; ClaimNumber = 'C26000060'; SubClaimId = 658 }
$resp1 = PostJson '/api/workflow/instances/start' $start1
$resp1.resp | ConvertTo-Json -Depth 5 | Out-File (Join-Path $PSScriptRoot 'start_C26000060_658_resp.json') -Encoding utf8
Write-Output "Started 658: $($resp1.resp | ConvertTo-Json -Depth 5)"
# Start PD for third party owner (659)
$start2 = @{ VersionId = 3; ClaimNumber = 'C26000060'; SubClaimId = 659 }
$resp2 = PostJson '/api/workflow/instances/start' $start2
$resp2.resp | ConvertTo-Json -Depth 5 | Out-File (Join-Path $PSScriptRoot 'start_C26000060_659_resp.json') -Encoding utf8
Write-Output "Started 659: $($resp2.resp | ConvertTo-Json -Depth 5)"
Write-Output 'Done'
