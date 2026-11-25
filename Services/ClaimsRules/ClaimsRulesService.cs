using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ClaimsPortal.Data;
using ClaimsPortal.Models.ClaimsRules;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPortal.Services.ClaimsRules;

public sealed class ClaimsRulesService(
    IDbContextFactory<ClaimsRulesDbContext> factory,
    ClaimsRulesAccess access,
    TimeProvider clock,
    ILogger<ClaimsRulesService> logger)
{
    internal static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };
    public static readonly string[] ExampleProgramCodes = ["NY_STANDARD_AUTO", "NY_TLC", "UBER_TNC", "BLACKCAR", "LIVERY", "NEMT"];

    public static RuleStatus Status(AuditedRuleRecord record, DateTimeOffset at) =>
        record.ExpirationDate <= at ? RuleStatus.Expired :
        record is AutoFeatureRule { IsActive: false } ? RuleStatus.Disabled :
        record.EffectiveDate > at ? RuleStatus.Scheduled : RuleStatus.Active;

    public async Task<CoverageProgram> ProgramAsync(long id)
    {
        await access.RequireAsync(false);
        await using var db = await factory.CreateDbContextAsync();
        return await db.CoveragePrograms.AsNoTracking().SingleOrDefaultAsync(x => x.CoverageProgramId == id)
            ?? throw new ClaimsRulesException("Coverage program not found.");
    }

    public async Task<RulesPage<CoverageProgram>> ProgramsAsync(string search = "", RuleStatus status = RuleStatus.All, int page = 1, int pageSize = 25)
    {
        await access.RequireAsync(false);
        ValidatePage(page, pageSize);
        await using var db = await factory.CreateDbContextAsync();
        var now = clock.GetUtcNow();
        var query = Filter(db.CoveragePrograms.AsNoTracking(), status, now);
        search = BoundedSearch(search);
        if (search.Length > 0) query = query.Where(x => x.ProgramCode.Contains(search) || x.Name.Contains(search));
        return new(await query.OrderBy(x => x.ProgramCode).ThenBy(x => x.CoverageProgramId)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(), await query.CountAsync(), page, pageSize, now);
    }

    public async Task<RulesPage<AutoFeatureRule>> RulesAsync(string search = "", long? programId = null, RuleStatus status = RuleStatus.All, int page = 1, int pageSize = 25)
    {
        await access.RequireAsync(false);
        ValidatePage(page, pageSize);
        await using var db = await factory.CreateDbContextAsync();
        var now = clock.GetUtcNow();
        var query = Filter(db.AutoFeatureRules.AsNoTracking(), status, now);
        search = BoundedSearch(search);
        if (search.Length > 0) query = query.Where(x => x.RuleCode.Contains(search));
        if (programId.HasValue) query = query.Where(x => x.CoverageProgramId == programId);
        return new(await query.OrderBy(x => x.CoverageProgramId).ThenBy(x => x.Priority).ThenBy(x => x.RuleCode)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(), await query.CountAsync(), page, pageSize, now);
    }

    public async Task<RulesPage<CoverageProgramHistory>> ProgramHistoryAsync(long id, int page = 1)
    {
        await access.RequireAsync(false);
        ValidatePage(page, 25);
        await using var db = await factory.CreateDbContextAsync();
        var query = db.CoverageProgramHistory.AsNoTracking().Where(x => x.CoverageProgramId == id);
        return new(await query.OrderByDescending(x => x.HistoryId).Skip((page - 1) * 25).Take(25).ToListAsync(),
            await query.CountAsync(), page, 25, clock.GetUtcNow());
    }

    public async Task<RulesPage<AutoFeatureRuleHistory>> RuleHistoryAsync(long id, int page = 1)
    {
        await access.RequireAsync(false);
        ValidatePage(page, 25);
        await using var db = await factory.CreateDbContextAsync();
        var query = db.AutoFeatureRuleHistory.AsNoTracking().Where(x => x.AutoFeatureRuleId == id);
        return new(await query.OrderByDescending(x => x.HistoryId).Skip((page - 1) * 25).Take(25).ToListAsync(),
            await query.CountAsync(), page, 25, clock.GetUtcNow());
    }

    public Task<CoverageProgram> SaveProgramAsync(ProgramInput input, Guid operationId, long id = 0, Guid token = default) =>
        MutateAsync(id, token, operationId, id == 0 ? "Create" : "Edit", input, async (db, now) =>
        {
            ValidateInput(input);
            var code = Code(input.ProgramCode);
            var start = Utc(input.EffectiveDate);
            var end = Utc(input.ExpirationDate);
            if (!input.SupportsSplitLimits!.Value && !input.SupportsCombinedSingleLimits!.Value)
                Fail("Declare at least one liability structure.");
            var jurisdiction = input.Jurisdiction.Trim().ToUpperInvariant();
            if (!Regex.IsMatch(jurisdiction, "^[A-Z]{2}$")) Fail("Jurisdiction must be a two-letter state code.");
            if (input.SupportsNyPip!.Value && jurisdiction != "NY") Fail("NY PIP requires NY jurisdiction.");
            if (input.IsTlc && jurisdiction != "NY") Fail("TLC classification requires NY jurisdiction.");
            if (input.SupportsTlcApip!.Value && (!input.SupportsNyPip.Value || !input.IsTlc))
                Fail("TLC APIP requires NY PIP and explicit TLC classification.");
            if (input.SupportsObel!.Value && !input.SupportsNyPip.Value) Fail("OBEL requires NY PIP.");
            CoverageProgram value;
            if (id == 0)
            {
                ValidateNewDates(start, end, now);
                value = new() { ProgramCode = code, Jurisdiction = jurisdiction, VehicleUse = input.VehicleUse.Trim(),
                    IsTlc = input.IsTlc, EffectiveDate = start, ExpirationDate = end };
                db.CoveragePrograms.Add(value);
            }
            else
            {
                value = await db.CoveragePrograms.SingleOrDefaultAsync(x => x.CoverageProgramId == id)
                    ?? throw new ClaimsRulesException("Coverage program not found.");
                now = clock.GetUtcNow();
                CheckToken(value, token);
                if (Status(value, now) == RuleStatus.Expired) Fail("Expired programs are read-only.");
                if (value.ProgramCode != code || value.Jurisdiction != jurisdiction || value.VehicleUse != input.VehicleUse.Trim()
                    || value.IsTlc != input.IsTlc || value.EffectiveDate != start || value.ExpirationDate != end)
                    Fail("Program identity, classification and dates cannot be edited; use Expire for the end date.");
                if (value.Name == input.Name.Trim() && value.Description == input.Description.Trim()
                    && value.SupportsSplitLimits == input.SupportsSplitLimits && value.SupportsCombinedSingleLimits == input.SupportsCombinedSingleLimits
                    && value.SupportsNyPip == input.SupportsNyPip && value.SupportsTlcApip == input.SupportsTlcApip && value.SupportsObel == input.SupportsObel)
                    Fail("No fields changed.");
            }
            if (!input.SupportsNyPip.Value && await db.AutoFeatureRules.AnyAsync(r => r.CoverageProgramId == value.CoverageProgramId
                && r.FeatureType == FeatureType.PIP && r.IsActive && (r.ExpirationDate == null || r.ExpirationDate > now)))
                Fail("Expire or disable PIP rules before removing NY PIP support.");
            value.Name = input.Name.Trim();
            value.Description = input.Description.Trim();
            value.SupportsSplitLimits = input.SupportsSplitLimits.Value;
            value.SupportsCombinedSingleLimits = input.SupportsCombinedSingleLimits!.Value;
            value.SupportsNyPip = input.SupportsNyPip.Value;
            value.SupportsTlcApip = input.SupportsTlcApip.Value;
            value.SupportsObel = input.SupportsObel.Value;
            value.ChangeReason = input.ChangeReason.Trim();
            return value;
        });

    public Task<AutoFeatureRule> SaveRuleAsync(FeatureRuleInput input, Guid operationId, long id = 0, Guid token = default) =>
        MutateAsync(id, token, operationId, id == 0 ? "Create" : "Edit", input, async (db, now) =>
        {
            ValidateInput(input);
            var program = await db.CoveragePrograms.SingleOrDefaultAsync(x => x.CoverageProgramId == input.CoverageProgramId)
                ?? throw new ClaimsRulesException("Coverage program not found.");
            now = clock.GetUtcNow();
            if (Status(program, now) == RuleStatus.Expired) Fail("Cannot change rules for an expired program.");
            ValidateRule(input, program);
            var code = Code(input.RuleCode);
            var start = Utc(input.EffectiveDate);
            var end = Utc(input.ExpirationDate);
            if (start < program.EffectiveDate || (program.ExpirationDate.HasValue && (!end.HasValue || end > program.ExpirationDate)))
                Fail("Rule dates must lie within the program interval.");
            AutoFeatureRule value;
            if (id == 0)
            {
                ValidateNewDates(start, end, now);
                value = new() { CoverageProgramId = program.CoverageProgramId, RuleCode = code };
                db.AutoFeatureRules.Add(value);
            }
            else
            {
                value = await db.AutoFeatureRules.SingleOrDefaultAsync(x => x.AutoFeatureRuleId == id)
                    ?? throw new ClaimsRulesException("Auto feature rule not found.");
                now = clock.GetUtcNow();
                CheckToken(value, token);
                if (Status(value, now) == RuleStatus.Expired) Fail("Expired rules are read-only.");
                if (value.CoverageProgramId != input.CoverageProgramId || value.RuleCode != code)
                    Fail("Rule code and program ownership are immutable.");
                if (value.ExpirationDate.HasValue && (!end.HasValue || end > value.ExpirationDate))
                    Fail("An existing rule expiration cannot be extended or cleared.");
                if (start != value.EffectiveDate)
                    ValidateNewDates(start, end, now);
                else if (end != value.ExpirationDate && end.HasValue && (end <= start || end <= now))
                    Fail("Choose a future exclusive expiration after the original start.");
                if (value.PartyType == input.PartyType && value.InjuryFlag == input.InjuryFlag
                    && value.PropertyDamageFlag == input.PropertyDamageFlag && value.VehicleDamageFlag == input.VehicleDamageFlag
                    && value.Cause == input.Cause && value.FeatureType == input.FeatureType && value.Priority == input.Priority
                    && value.IsActive == input.IsActive && value.EffectiveDate == start && value.ExpirationDate == end)
                    Fail("No fields changed.");
            }
            value.PartyType = input.PartyType;
            value.InjuryFlag = input.InjuryFlag;
            value.PropertyDamageFlag = input.PropertyDamageFlag;
            value.VehicleDamageFlag = input.VehicleDamageFlag;
            value.Cause = input.Cause;
            value.FeatureType = input.FeatureType;
            value.Priority = input.Priority;
            value.IsActive = input.IsActive;
            value.EffectiveDate = start;
            value.ExpirationDate = end;
            value.ChangeReason = input.ChangeReason.Trim();
            return value;
        });

    public Task<CoverageProgram> ExpireProgramAsync(long id, Guid token, Guid operationId, DateTimeOffset? end, string reason) =>
        MutateAsync(id, token, operationId, "Expire", new { end, reason }, async (db, now) =>
        {
            var value = await db.CoveragePrograms.SingleOrDefaultAsync(x => x.CoverageProgramId == id)
                ?? throw new ClaimsRulesException("Coverage program not found.");
            now = clock.GetUtcNow();
            Expire(value, token, end, reason, now);
            return value;
        });

    public Task<AutoFeatureRule> ExpireRuleAsync(long id, Guid token, Guid operationId, DateTimeOffset? end, string reason) =>
        MutateAsync(id, token, operationId, "Expire", new { end, reason }, async (db, now) =>
        {
            var value = await db.AutoFeatureRules.SingleOrDefaultAsync(x => x.AutoFeatureRuleId == id)
                ?? throw new ClaimsRulesException("Auto feature rule not found.");
            now = clock.GetUtcNow();
            Expire(value, token, end, reason, now);
            return value;
        });

    private async Task<T> MutateAsync<T>(long id, Guid token, Guid operationId, string action, object input,
        Func<ClaimsRulesDbContext, DateTimeOffset, Task<T>> change) where T : AuditedRuleRecord
    {
        var actor = await access.RequireAsync(true);
        if (operationId == Guid.Empty || id < 0) Fail("Valid operation and record identifiers are required.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{typeof(T).Name}|{id}|{token}|{action}|{JsonSerializer.Serialize(input, input.GetType(), JsonOptions)}")));
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        RuleHistoryRecord? replay = typeof(T) == typeof(CoverageProgram)
            ? await db.CoverageProgramHistory.SingleOrDefaultAsync(x => x.CreatedBy == actor && x.OperationId == operationId)
            : await db.AutoFeatureRuleHistory.SingleOrDefaultAsync(x => x.CreatedBy == actor && x.OperationId == operationId);
        if (replay != null)
        {
            if (replay.RequestHash != hash) Fail("Operation key was already used with a different request.");
            var result = JsonSerializer.Deserialize<T>(replay.AfterJson, JsonOptions)
                ?? throw new InvalidOperationException("Stored history snapshot is invalid.");
            if (result is CoverageProgram p && replay is CoverageProgramHistory ph) p.CoverageProgramId = ph.CoverageProgramId;
            if (result is AutoFeatureRule r && replay is AutoFeatureRuleHistory rh) r.AutoFeatureRuleId = rh.AutoFeatureRuleId;
            return result;
        }
        var now = clock.GetUtcNow();
        var value = await change(db, now);
        db.Actor = actor;
        db.Action = action;
        db.OperationId = operationId;
        db.RequestHash = hash;
        db.DecisionTime = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return value;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(ex, "Claims Rules concurrent mutation rejected for {Actor}", actor);
            throw new ClaimsRulesException("Stale configuration. Reload before saving.", ex);
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Claims Rules write failed for {Actor}", actor);
            throw new ClaimsRulesException("Configuration write failed. Check duplicate codes or operation keys, then reload.", ex);
        }
    }

    private static void Expire(AuditedRuleRecord value, Guid token, DateTimeOffset? end, string reason, DateTimeOffset now)
    {
        CheckToken(value, token);
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000) Fail("A change reason of 1-1000 characters is required.");
        var requested = end?.ToUniversalTime() ?? now;
        if (Status(value, now) == RuleStatus.Expired || requested <= value.EffectiveDate || requested < now
            || (value.ExpirationDate.HasValue && requested >= value.ExpirationDate))
            Fail("Expiration must be prospective, after the start, and shorten any existing end.");
        value.ExpirationDate = requested;
        value.ChangeReason = reason.Trim();
    }

    private static IQueryable<T> Filter<T>(IQueryable<T> query, RuleStatus status, DateTimeOffset now) where T : AuditedRuleRecord
    {
        if (!Enum.IsDefined(status)) Fail("Invalid status filter.");
        query = status switch
        {
            RuleStatus.Expired => query.Where(x => x.ExpirationDate <= now),
            RuleStatus.Scheduled => query.Where(x => x.EffectiveDate > now && (x.ExpirationDate == null || x.ExpirationDate > now)),
            RuleStatus.Active => query.Where(x => x.EffectiveDate <= now && (x.ExpirationDate == null || x.ExpirationDate > now)),
            _ => query
        };
        if (typeof(T) == typeof(AutoFeatureRule))
        {
            if (status is RuleStatus.Active or RuleStatus.Scheduled)
                query = query.Where(x => EF.Property<bool>(x, nameof(AutoFeatureRule.IsActive)));
            if (status == RuleStatus.Disabled)
                query = query.Where(x => !EF.Property<bool>(x, nameof(AutoFeatureRule.IsActive)) && (x.ExpirationDate == null || x.ExpirationDate > now));
        }
        else if (status == RuleStatus.Disabled) query = query.Where(x => false);
        return query;
    }

    public static void ValidateRule(FeatureRuleInput input, CoverageProgram program)
    {
        if (!Enum.IsDefined(input.PartyType) || !Enum.IsDefined(input.FeatureType) || (input.Cause.HasValue && !Enum.IsDefined(input.Cause.Value)))
            Fail("Unknown party, feature or cause.");
        var person = input.PartyType is PartyType.InsuredDriver or PartyType.InsuredPassenger or PartyType.Pedestrian
            or PartyType.Bicyclist or PartyType.ThirdPartyDriver or PartyType.ThirdPartyPassenger;
        var vehicle = input.PartyType is PartyType.ThirdPartyVehicle or PartyType.InsuredVehicle;
        FeatureType[] allowed = input.PartyType switch
        {
            PartyType.InsuredDriver => [FeatureType.PIP],
            PartyType.InsuredPassenger or PartyType.Pedestrian or PartyType.Bicyclist => [FeatureType.PIP, FeatureType.BI],
            PartyType.ThirdPartyDriver or PartyType.ThirdPartyPassenger => [FeatureType.BI],
            PartyType.InsuredVehicle => [FeatureType.Collision, FeatureType.Comprehensive],
            _ => [FeatureType.PD]
        };
        if (!allowed.Contains(input.FeatureType)) Fail("Feature type is not valid for this party type.");
        if (person ? input.InjuryFlag != true || input.PropertyDamageFlag != null || input.VehicleDamageFlag != null
            : vehicle ? input.VehicleDamageFlag != true || input.InjuryFlag != null || input.PropertyDamageFlag != null
            : input.PropertyDamageFlag != true || input.InjuryFlag != null || input.VehicleDamageFlag != null)
            Fail("Set the relevant positive flag to Yes and leave unrelated flags Any.");
        if (input.FeatureType == FeatureType.PIP && !program.SupportsNyPip) Fail("This program does not declare NY PIP support.");
        if (input.PartyType == PartyType.InsuredVehicle)
        {
            if (input.Cause is null or PhysicalDamageCause.Unknown
                || (input.FeatureType == FeatureType.Collision) != (input.Cause == PhysicalDamageCause.Collision))
                Fail("Choose Collision cause for Collision, or an explicit non-collision cause for Comprehensive.");
        }
        else if (input.Cause != null) Fail("Cause applies only to insured vehicle damage.");
    }

    private static void CheckToken(AuditedRuleRecord value, Guid token)
    {
        if (token == Guid.Empty || value.ConcurrencyToken != token) Fail("Stale or missing concurrency token. Reload before saving.");
    }
    private static void ValidateInput(object input)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), errors, true))
            Fail(string.Join(" ", errors.Select(x => x.ErrorMessage)));
    }
    private static string Code(string code)
    {
        var trimmed = code.Trim();
        if (trimmed.Any(character => character > 127)) Fail("Codes must contain ASCII characters only.");
        var result = trimmed.ToUpperInvariant();
        if (!Regex.IsMatch(result, "^[A-Z][A-Z0-9_]{1,49}$")) Fail("Code must contain 2-50 ASCII uppercase letters, digits or underscores, starting with a letter.");
        return result;
    }
    public static DateTimeOffset Utc(DateTime date) => new(DateTime.SpecifyKind(date, DateTimeKind.Utc));
    private static DateTimeOffset? Utc(DateTime? date) => date.HasValue ? Utc(date.Value) : null;
    private static void ValidateNewDates(DateTimeOffset start, DateTimeOffset? end, DateTimeOffset now)
    {
        if (start < Utc(now.UtcDateTime.Date) || (end.HasValue && (end <= start || end <= now)))
            Fail("Use today or a future UTC start, with a future exclusive expiration after the start.");
    }
    private static string BoundedSearch(string search)
    {
        if (search.Length > 150) Fail("Search is limited to 150 characters.");
        return search.Trim();
    }
    private static void ValidatePage(int page, int size)
    {
        if (page < 1 || page > 100000 || size is < 1 or > 100) Fail("Invalid page; page size must be 1-100.");
    }
    private static void Fail(string message) => throw new ClaimsRulesException(message);
}
