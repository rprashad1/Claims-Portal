using ClaimsPortal.Data;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPortal.Services;

/// <summary>
/// Simple workflow rules engine: recalculates subclaim and claim statuses
/// based on workflow step instances and coverage decisions.
/// This is intentionally small and easy to extend.
/// </summary>
public class WorkflowService
{
    private readonly ClaimsPortalDbContext _db;

    public WorkflowService(ClaimsPortalDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Recalculate the derived status for a subclaim based on its workflow instance.
    /// Sets SubClaim.SubClaimStatus to one of: Created, CoverageReview, CoverageApproved,
    /// CoverageDenied, InspectionPending, InvestigationPending, PaymentPending, Settled, Closed
    /// </summary>
    public async Task RecalculateSubClaimStatus(long subClaimId)
    {
        var inst = await _db.WorkflowInstances.FirstOrDefaultAsync(i => i.SubClaimId == subClaimId && i.Status != "Cancelled");
        if (inst == null) return;

        // Load step instances and steps
        var stepInstances = await _db.WorkflowStepInstances.Where(si => si.InstanceId == inst.InstanceId).ToListAsync();
        var stepIds = stepInstances.Select(si => si.StepId).ToList();
        var steps = await _db.WorkflowSteps.Where(s => stepIds.Contains(s.StepId)).ToListAsync();

        // If there's an explicit coverage decision deny -> CoverageDenied
        var coverage = await _db.CoverageDecisions.Where(c => c.InstanceId == inst.InstanceId).OrderByDescending(c => c.PerformedAt).FirstOrDefaultAsync();
        string newStatus = "Created";
        if (coverage != null)
        {
            if (coverage.Decision == "Denied") newStatus = "CoverageDenied";
            else if (coverage.Decision == "Approved") newStatus = "CoverageApproved";
        }

        if (newStatus == "CoverageDenied")
        {
            await UpdateSubClaimStatus(subClaimId, newStatus);
            return;
        }

        // Determine earliest incomplete required step
        var requiredStepInstances = stepInstances
            .Join(steps, si => si.StepId, s => s.StepId, (si, s) => new { si, s })
            .Where(x => x.s.Required)
            .OrderBy(x => x.s.StepOrder)
            .ToList();

        var earliest = requiredStepInstances.FirstOrDefault(x => x.si.State != "Completed");
        if (earliest != null)
        {
            // Map step name or StatusTrigger to subclaim status
            newStatus = earliest.s.StatusTrigger ?? earliest.s.Name;
            // Normalize a few known cases
            if (newStatus.Contains("Coverage", StringComparison.OrdinalIgnoreCase)) newStatus = "CoverageReview";
            else if (newStatus.Contains("Inspection", StringComparison.OrdinalIgnoreCase)) newStatus = "InspectionPending";
            else if (newStatus.Contains("Investigation", StringComparison.OrdinalIgnoreCase)) newStatus = "InvestigationPending";
            else if (newStatus.Contains("Payment", StringComparison.OrdinalIgnoreCase)) newStatus = "PaymentPending";
        }
        else
        {
            // All required steps completed
            newStatus = "Closed";
        }

        await UpdateSubClaimStatus(subClaimId, newStatus);
    }

    private async Task UpdateSubClaimStatus(long subClaimId, string newStatus)
    {
        var sc = await _db.SubClaims.FirstOrDefaultAsync(s => s.SubClaimId == subClaimId);
        if (sc == null) return;
        sc.SubClaimStatus = string.IsNullOrEmpty(newStatus) ? 'O' : (char?)newStatus.FirstOrDefault() ?? sc.SubClaimStatus; // keep legacy char mapping minimal
        sc.ModifiedDate = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        // Audit
        _db.SubClaimAudits.Add(new SubClaimAudit { SubClaimId = subClaimId, Action = "StatusRecalc", Remarks = $"Recalculated status to {newStatus}", PerformedBy = "system", AuditDate = DateTime.UtcNow });
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Recalculate main claim status from all active subclaims.
    /// </summary>
    public async Task RecalculateClaimStatus(string claimNumber)
    {
        if (string.IsNullOrWhiteSpace(claimNumber)) return;
        var subclaims = await _db.SubClaims.Where(s => s.ClaimNumber == claimNumber).ToListAsync();
        if (!subclaims.Any()) return;

        // Aggregation logic per requirements:
        // - If all subclaims Closed/Denied -> Closed
        // - If any subclaim Denied and others Closed -> Closed
        // - If any subclaim Open/Active -> Open
        // Map to Fnol.FnolStatus char codes: 'O'=Open, 'C'=Closed, 'I'=In Review, 'D'=Denied
        var anyActive = subclaims.Any(s => s.SubClaimStatus != 'C' && s.SubClaimStatus != 'D');
        var anyDenied = subclaims.Any(s => s.SubClaimStatus == 'D');
        var fnol = await _db.FNOLs.FirstOrDefaultAsync(f => f.ClaimNumber == claimNumber);
        if (fnol == null) return;
        if (!anyActive) fnol.FnolStatus = 'C';
        else if (anyDenied && !anyActive) fnol.FnolStatus = 'C';
        else fnol.FnolStatus = 'O';
        fnol.ModifiedDate = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Compute claim health indicator: Green/Yellow/Red based on SLA deadlines
    /// </summary>
    public async Task<string> ComputeClaimHealth(string claimNumber)
    {
        if (string.IsNullOrWhiteSpace(claimNumber)) return "Green";
        var instances = await _db.WorkflowInstances.Where(i => i.ClaimNumber == claimNumber).ToListAsync();
        if (!instances.Any()) return "Green";

        // collect overdue and approaching step instances
        var now = DateTime.UtcNow;
        bool anyOverdue = false; bool anyApproaching = false;
        foreach (var inst in instances)
        {
            var sis = await _db.WorkflowStepInstances.Where(si => si.InstanceId == inst.InstanceId && si.State != "Completed").ToListAsync();
            foreach (var si in sis)
            {
                if (si.DueAt.HasValue)
                {
                    if (si.DueAt.Value < now) anyOverdue = true;
                    else if (si.DueAt.Value < now.AddDays(2)) anyApproaching = true;
                }
            }
        }

        if (anyOverdue) return "Red";
        if (anyApproaching) return "Yellow";
        return "Green";
    }
}
