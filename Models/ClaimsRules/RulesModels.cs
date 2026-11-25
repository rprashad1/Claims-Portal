using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ClaimsPortal.Models.ClaimsRules;

public enum PartyType
{
    InsuredDriver, InsuredPassenger, Pedestrian, Bicyclist,
    ThirdPartyDriver, ThirdPartyPassenger, PedestrianProperty,
    BicyclistProperty, ThirdPartyVehicle, OtherProperty, InsuredVehicle
}

public enum FeatureType { PIP, BI, PD, Collision, Comprehensive }
public enum PhysicalDamageCause { Unknown, Collision, Fire, Theft, Flood, Vandalism, Glass, Animal, OtherNonCollision }
public enum RuleStatus { All, Scheduled, Active, Expired, Disabled }

public abstract class AuditedRuleRecord
{
    public DateTimeOffset EffectiveDate { get; set; }
    public DateTimeOffset? ExpirationDate { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedDate { get; set; }
    public string ModifiedBy { get; set; } = "";
    public DateTimeOffset ModifiedDate { get; set; }
    public string ChangeReason { get; set; } = "";
    public Guid ConcurrencyToken { get; set; }
}

public sealed class CoverageProgram : AuditedRuleRecord
{
    public long CoverageProgramId { get; set; }
    public string ProgramCode { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Jurisdiction { get; set; } = "";
    public string VehicleUse { get; set; } = "";
    public bool IsTlc { get; set; }
    public bool SupportsSplitLimits { get; set; }
    public bool SupportsCombinedSingleLimits { get; set; }
    public bool SupportsNyPip { get; set; }
    public bool SupportsTlcApip { get; set; }
    public bool SupportsObel { get; set; }
}

public sealed class AutoFeatureRule : AuditedRuleRecord
{
    public long AutoFeatureRuleId { get; set; }
    public long CoverageProgramId { get; set; }
    public string RuleCode { get; set; } = "";
    public PartyType PartyType { get; set; }
    public bool? InjuryFlag { get; set; }
    public bool? PropertyDamageFlag { get; set; }
    public bool? VehicleDamageFlag { get; set; }
    public PhysicalDamageCause? Cause { get; set; }
    public FeatureType FeatureType { get; set; }
    public int Priority { get; set; }
    public int RuleVersion { get; set; }
    public bool IsActive { get; set; } = true;
}

public abstract class RuleHistoryRecord
{
    public long HistoryId { get; set; }
    public string Action { get; set; } = "";
    public Guid OperationId { get; set; }
    public string RequestHash { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTimeOffset CreatedDate { get; set; }
    public string ChangeReason { get; set; } = "";
    public string? BeforeJson { get; set; }
    public string AfterJson { get; set; } = "";
}

public sealed class CoverageProgramHistory : RuleHistoryRecord
{
    public long CoverageProgramId { get; set; }
    [JsonIgnore] public CoverageProgram Program { get; set; } = null!;
}

public sealed class AutoFeatureRuleHistory : RuleHistoryRecord
{
    public long AutoFeatureRuleId { get; set; }
    [JsonIgnore] public AutoFeatureRule Rule { get; set; } = null!;
}

public sealed class ProgramInput
{
    [Required, StringLength(50)] public string ProgramCode { get; set; } = "";
    [Required, StringLength(150)] public string Name { get; set; } = "";
    [StringLength(1000)] public string Description { get; set; } = "";
    [Required, StringLength(2, MinimumLength = 2)] public string Jurisdiction { get; set; } = "NY";
    [Required, StringLength(100)] public string VehicleUse { get; set; } = "";
    public bool IsTlc { get; set; }
    [Required] public bool? SupportsSplitLimits { get; set; }
    [Required] public bool? SupportsCombinedSingleLimits { get; set; }
    [Required] public bool? SupportsNyPip { get; set; }
    [Required] public bool? SupportsTlcApip { get; set; }
    [Required] public bool? SupportsObel { get; set; }
    public DateTime EffectiveDate { get; set; } = DateTime.UtcNow.Date;
    public DateTime? ExpirationDate { get; set; }
    [Required, StringLength(1000)] public string ChangeReason { get; set; } = "";
}

public sealed class FeatureRuleInput
{
    [Range(1, long.MaxValue)] public long CoverageProgramId { get; set; }
    [Required, StringLength(50)] public string RuleCode { get; set; } = "";
    public PartyType PartyType { get; set; }
    public bool? InjuryFlag { get; set; }
    public bool? PropertyDamageFlag { get; set; }
    public bool? VehicleDamageFlag { get; set; }
    public PhysicalDamageCause? Cause { get; set; }
    public FeatureType FeatureType { get; set; }
    [Range(0, 10000)] public int Priority { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime EffectiveDate { get; set; } = DateTime.UtcNow.Date;
    public DateTime? ExpirationDate { get; set; }
    [Required, StringLength(1000)] public string ChangeReason { get; set; } = "";
}

public sealed record RulesPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize, DateTimeOffset AsOfUtc);
public sealed record RuleTestInput(long CoverageProgramId, DateTimeOffset EvaluationDate, PartyType PartyType,
    bool? InjuryFlag, bool? PropertyDamageFlag, bool? VehicleDamageFlag,
    PhysicalDamageCause? Cause = null, bool? CollisionPresent = null, bool? ComprehensivePresent = null);
public sealed record RuleMatch(long RuleId, string RuleCode, int RuleVersion, int Priority, FeatureType FeatureType);
public sealed record RuleResolution(string ProgramCode, DateTimeOffset EvaluationDate,
    IReadOnlyList<FeatureType> ExpectedFeatures, IReadOnlyList<RuleMatch> Matches,
    IReadOnlyList<string> ReviewReasons, string Notice)
{
    public bool ReviewRequired => ReviewReasons.Count > 0;
}
