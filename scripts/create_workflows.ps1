# Creates templates, versions, steps, and starts instances for C26000063
$baseUrls = @('http://localhost:5000','http://localhost:5041')
function PostJson($path, $obj) {
    foreach ($b in $baseUrls) {
        try {
            $url = "$b$path"
            Write-Output "POST $url"
            $resp = Invoke-RestMethod -Method Post -Uri $url -Body (ConvertTo-Json $obj -Depth 10) -ContentType 'application/json' -ErrorAction Stop
            return @{resp=$resp; base=$b}
        } catch {
            Write-Output "POST to $b failed: $($_.Exception.Message)"
        }
    }
    throw "All POST attempts failed for $path"
}
function GetJson($path) {
    foreach ($b in $baseUrls) {
        try {
            $url = "$b$path"
            Write-Output "GET $url"
            $resp = Invoke-RestMethod -Method Get -Uri $url -ErrorAction Stop
            return @{resp=$resp; base=$b}
        } catch {
            Write-Output "GET to $b failed: $($_.Exception.Message)"
        }
    }
    throw "All GET attempts failed for $path"
}
$payloadDir = Join-Path $PSScriptRoot 'api_payloads'
# Load template payloads
$bi = Get-Content -Raw (Join-Path $payloadDir 'bi_template.json') | ConvertFrom-Json
$pd = Get-Content -Raw (Join-Path $payloadDir 'pd_template.json') | ConvertFrom-Json
$pip = Get-Content -Raw (Join-Path $payloadDir 'pip_template.json') | ConvertFrom-Json
# Create templates
$biResp = PostJson '/api/workflow/templates' $bi
$pdResp = PostJson '/api/workflow/templates' $pd
$pipResp = PostJson '/api/workflow/templates' $pip
$biResp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'bi_template_resp.json') -Encoding utf8
$pdResp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'pd_template_resp.json') -Encoding utf8
$pipResp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'pip_template_resp.json') -Encoding utf8
# Extract template ids (try several property names)
function ExtractId($obj) {
    if ($null -ne $obj.templateId) { return [int64]$obj.templateId }
    if ($null -ne $obj.id) { return [int64]$obj.id }
    if ($null -ne $obj.templateID) { return [int64]$obj.templateID }
    throw "Unable to extract id from response: $($obj | ConvertTo-Json -Depth 5)"
}
$biTemplateId = ExtractId($biResp.resp)
$pdTemplateId = ExtractId($pdResp.resp)
$pipTemplateId = ExtractId($pipResp.resp)
Write-Output "Template IDs - BI:$biTemplateId PD:$pdTemplateId PIP:$pipTemplateId"
$biTemplateId | Out-File (Join-Path $payloadDir 'bi_template_id.txt')
$pdTemplateId | Out-File (Join-Path $payloadDir 'pd_template_id.txt')
$pipTemplateId | Out-File (Join-Path $payloadDir 'pip_template_id.txt')
# Create versions (versionNumber=1)
$now = (Get-Date).ToString('o')
$biVersion = @{ TemplateId = $biTemplateId; VersionNumber = 1; Notes = 'Initial BI version'; EffectiveDate = $now; IsActive = $true }
$pdVersion = @{ TemplateId = $pdTemplateId; VersionNumber = 1; Notes = 'Initial PD version'; EffectiveDate = $now; IsActive = $true }
$pipVersion = @{ TemplateId = $pipTemplateId; VersionNumber = 1; Notes = 'Initial PIP version'; EffectiveDate = $now; IsActive = $true }
$biVresp = PostJson '/api/workflow/versions' $biVersion
$pdVresp = PostJson '/api/workflow/versions' $pdVersion
$pipVresp = PostJson '/api/workflow/versions' $pipVersion
$biVresp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'bi_version_resp.json') -Encoding utf8
$pdVresp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'pd_version_resp.json') -Encoding utf8
$pipVresp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'pip_version_resp.json') -Encoding utf8
$biVersionId = ExtractId($biVresp.resp)
$pdVersionId = ExtractId($pdVresp.resp)
$pipVersionId = ExtractId($pipVresp.resp)
Write-Output "Version IDs - BI:$biVersionId PD:$pdVersionId PIP:$pipVersionId"
$biVersionId | Out-File (Join-Path $payloadDir 'bi_version_id.txt')
$pdVersionId | Out-File (Join-Path $payloadDir 'pd_version_id.txt')
$pipVersionId | Out-File (Join-Path $payloadDir 'pip_version_id.txt')
# Step lists (from user)
$pdSteps = @(
    'Verify Coverage',
    'Schedule Inspection',
    'Complete Inspection',
    'Obtain Estimate',
    'Review Estimate',
    'Authorize Repairs',
    'Issue Payment',
    'Close Subclaim'
)
$biSteps = @(
    'Verify Coverage',
    'Liability Review',
    'Injury Documentation',
    'Medical Records Review',
    'Settlement Negotiation',
    'Settlement Approval',
    'Payment',
    'Closure'
)
$pipSteps = @(
    'Verify Coverage',
    'Medical Bills Review',
    'Benefit Calculation',
    'Payment Approval',
    'Payment Issued',
    'Closure'
)
function PostSteps($versionId, $stepNames) {
    $i = 1
    foreach ($name in $stepNames) {
        $payload = @{ VersionId = $versionId; StepKey = ($name -replace '\\s+','_') -replace '[^A-Za-z0-9_]',''; Name = $name; StepOrder = $i; ResponsibleRole = 'ClaimsUser'; Required = $true; AutoComplete = $false; SlaDays = $null; BlockClosure = $false; StatusTrigger = $null }
        $resp = PostJson '/api/workflow/steps' $payload
        $resp.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir ("steps_${versionId}_$i.json")) -Encoding utf8
        Write-Output ("Posted step " + $i + " for version " + $versionId + ": " + $name)
        $i++
    }
}
PostSteps $pdVersionId $pdSteps
PostSteps $biVersionId $biSteps
PostSteps $pipVersionId $pipSteps
# Start instances for claim C26000063 subclaims 671 and 672 (BI=671, PD=672 per your note)
$start1 = @{ VersionId = $biVersionId; ClaimNumber = 'C26000063'; SubClaimId = 671 }
$start2 = @{ VersionId = $pdVersionId; ClaimNumber = 'C26000063'; SubClaimId = 672 }
$si1 = PostJson '/api/workflow/instances/start' $start1
$si2 = PostJson '/api/workflow/instances/start' $start2
$si1.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'start_671_resp.json') -Encoding utf8
$si2.resp | ConvertTo-Json -Depth 10 | Out-File (Join-Path $payloadDir 'start_672_resp.json') -Encoding utf8
Write-Output "Started instances: 671 -> $($si1.resp | ConvertTo-Json -Depth 3); 672 -> $($si2.resp | ConvertTo-Json -Depth 3)"

# Done
Write-Output 'WORKFLOW CREATION COMPLETE'
