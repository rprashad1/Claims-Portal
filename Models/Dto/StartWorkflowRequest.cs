namespace ClaimsPortal.Models.Dto
{
    public class StartWorkflowRequest
    {
        public long VersionId { get; set; }
        public string? ClaimNumber { get; set; }
        public long? SubClaimId { get; set; }
    }
}
