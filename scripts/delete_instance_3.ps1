$cs = 'Server=HICD09062024\\SQLEXPRESS;Database=ClaimsPortal;User Id=claims;Password=claims;Encrypt=false;'
$sqls = @(
    'DELETE FROM WorkflowStepInstances WHERE InstanceId = 3',
    'DELETE FROM CoverageDecisions WHERE InstanceId = 3',
    'DELETE FROM WorkflowInstances WHERE InstanceId = 3'
)
try {
    $conn = New-Object System.Data.SqlClient.SqlConnection $cs
    $conn.Open()
    foreach ($s in $sqls) {
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = $s
        $n = $cmd.ExecuteNonQuery()
        Write-Output "Executed: $s -> $n rows affected"
    }
    $conn.Close()
    Write-Output "Delete completed"
} catch {
    Write-Output "ERROR: $($_.Exception.Message)"
    exit 1
}
