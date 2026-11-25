using System.Data;
using ClaimsPortal.Data;
using ClaimsPortal.Models.ClaimsRules;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPortal.Services.ClaimsRules;

public sealed class RuleResolutionService(IDbContextFactory<ClaimsRulesDbContext> factory, ClaimsRulesAccess access)
{
    public async Task<RuleResolution> PreviewAsync(RuleTestInput input)
    {
        await access.RequireAsync(false);
        await using var db = await factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var program = await db.CoveragePrograms.AsNoTracking().SingleOrDefaultAsync(x => x.CoverageProgramId == input.CoverageProgramId)
            ?? throw new ClaimsRulesException("Select an existing coverage program; there is no default program.");
        var rules = await db.AutoFeatureRules.AsNoTracking().Where(x => x.CoverageProgramId == program.CoverageProgramId).ToListAsync();
        return Resolve(program, rules, input);
    }

    public static RuleResolution Resolve(CoverageProgram program, IEnumerable<AutoFeatureRule> rules, RuleTestInput input)
    {
        if (program.CoverageProgramId != input.CoverageProgramId || !Enum.IsDefined(input.PartyType)
            || (input.Cause.HasValue && !Enum.IsDefined(input.Cause.Value)))
            throw new ClaimsRulesException("Invalid program, party or cause input.");
        const string notice = "Synthetic preview of current rule definitions only. Not a coverage decision, historical approved release, or feature creation.";
        var matches = new List<RuleMatch>();
        var review = new List<string>();
        if (program.EffectiveDate > input.EvaluationDate || program.ExpirationDate <= input.EvaluationDate)
            return new(program.ProgramCode, input.EvaluationDate, [], [], ["Program is outside its effective interval."], notice);

        foreach (var rule in rules.Where(x => x.CoverageProgramId == program.CoverageProgramId
            && x.PartyType == input.PartyType && x.IsActive && x.EffectiveDate <= input.EvaluationDate
            && (x.ExpirationDate == null || x.ExpirationDate > input.EvaluationDate)).OrderBy(x => x.Priority).ThenBy(x => x.RuleCode))
        {
            bool?[] expected = [rule.InjuryFlag, rule.PropertyDamageFlag, rule.VehicleDamageFlag];
            bool?[] actual = [input.InjuryFlag, input.PropertyDamageFlag, input.VehicleDamageFlag];
            if (expected.Where((flag, index) => flag.HasValue && actual[index].HasValue && flag != actual[index]).Any())
                continue;
            if (expected.Where((flag, index) => flag.HasValue && !actual[index].HasValue).Any())
            {
                review.Add($"{rule.RuleCode}: required injury/damage fact is Unknown.");
                continue;
            }
            if (rule.Cause.HasValue)
            {
                if (input.Cause is null or PhysicalDamageCause.Unknown)
                {
                    review.Add($"{rule.RuleCode}: physical-damage cause is Unknown.");
                    continue;
                }
                if (rule.Cause != input.Cause) continue;
                var present = rule.FeatureType == FeatureType.Collision ? input.CollisionPresent : input.ComprehensivePresent;
                if (!present.HasValue)
                {
                    review.Add($"{rule.RuleCode}: applicable synthetic physical coverage is Unknown.");
                    continue;
                }
                if (!present.Value) continue;
            }
            matches.Add(new(rule.AutoFeatureRuleId, rule.RuleCode, rule.RuleVersion, rule.Priority, rule.FeatureType));
        }
        var outputs = matches.Select(x => x.FeatureType).Distinct().ToList();
        if (outputs.Contains(FeatureType.Collision) && outputs.Contains(FeatureType.Comprehensive))
        {
            outputs.Remove(FeatureType.Collision);
            outputs.Remove(FeatureType.Comprehensive);
            review.Add("Conflicting physical-damage outputs require review; neither is expected.");
        }
        return new(program.ProgramCode, input.EvaluationDate, outputs, matches, review.Distinct().ToList(), notice);
    }
}
