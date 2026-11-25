using System.Text.Json;
using ClaimsPortal.Models.ClaimsRules;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPortal.Data;

public sealed class ClaimsRulesDbContext(DbContextOptions<ClaimsRulesDbContext> options) : DbContext(options)
{
    public DbSet<CoverageProgram> CoveragePrograms => Set<CoverageProgram>();
    public DbSet<CoverageProgramHistory> CoverageProgramHistory => Set<CoverageProgramHistory>();
    public DbSet<AutoFeatureRule> AutoFeatureRules => Set<AutoFeatureRule>();
    public DbSet<AutoFeatureRuleHistory> AutoFeatureRuleHistory => Set<AutoFeatureRuleHistory>();

    internal string? Actor { get; set; }
    internal string Action { get; set; } = "";
    internal Guid OperationId { get; set; }
    internal string RequestHash { get; set; } = "";
    internal DateTimeOffset DecisionTime { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var program = modelBuilder.Entity<CoverageProgram>();
        program.ToTable("CoverageProgram", table =>
        {
            table.HasTrigger("TR_CoverageProgram_Audit");
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint("CK_CoverageProgram_Dates", "[ExpirationDate] IS NULL OR [ExpirationDate] > [EffectiveDate]");
            table.HasCheckConstraint("CK_CoverageProgram_Limits", "[SupportsSplitLimits] = 1 OR [SupportsCombinedSingleLimits] = 1");
            table.HasCheckConstraint("CK_CoverageProgram_Pip", "[SupportsNyPip] = 0 OR [Jurisdiction] = 'NY'");
            table.HasCheckConstraint("CK_CoverageProgram_Apip", "[SupportsTlcApip] = 0 OR ([SupportsNyPip] = 1 AND [IsTlc] = 1)");
            table.HasCheckConstraint("CK_CoverageProgram_Obel", "[SupportsObel] = 0 OR [SupportsNyPip] = 1");
        });
        program.HasKey(x => x.CoverageProgramId);
        program.HasIndex(x => x.ProgramCode).IsUnique();
        program.Property(x => x.ProgramCode).HasMaxLength(50);
        program.Property(x => x.Name).HasMaxLength(150);
        program.Property(x => x.Description).HasMaxLength(1000);
        program.Property(x => x.Jurisdiction).HasMaxLength(2);
        program.Property(x => x.VehicleUse).HasMaxLength(100);
        ConfigureAudit(program);

        var rule = modelBuilder.Entity<AutoFeatureRule>();
        rule.ToTable("AutoFeatureRule", table =>
        {
            table.HasTrigger("TR_AutoFeatureRule_Audit");
            table.UseSqlOutputClause(false);
            table.HasCheckConstraint("CK_AutoFeatureRule_Dates", "[ExpirationDate] IS NULL OR [ExpirationDate] > [EffectiveDate]");
            table.HasCheckConstraint("CK_AutoFeatureRule_Version", "[RuleVersion] > 0 AND [Priority] >= 0 AND [Priority] <= 10000");
        });
        rule.HasKey(x => x.AutoFeatureRuleId);
        rule.HasIndex(x => new { x.CoverageProgramId, x.RuleCode }).IsUnique();
        rule.HasOne<CoverageProgram>().WithMany().HasForeignKey(x => x.CoverageProgramId).OnDelete(DeleteBehavior.Restrict);
        rule.Property(x => x.RuleCode).HasMaxLength(50);
        rule.Property(x => x.PartyType).HasConversion<string>().HasMaxLength(50);
        rule.Property(x => x.FeatureType).HasConversion<string>().HasMaxLength(30);
        rule.Property(x => x.Cause).HasConversion<string>().HasMaxLength(30);
        ConfigureAudit(rule);

        var ph = modelBuilder.Entity<CoverageProgramHistory>();
        ph.ToTable("CoverageProgramHistory", t => t.HasTrigger("TR_CoverageProgramHistory_Immutable"));
        ph.HasOne(x => x.Program).WithMany().HasForeignKey(x => x.CoverageProgramId).OnDelete(DeleteBehavior.Restrict);
        ConfigureHistory(ph);
        var rh = modelBuilder.Entity<AutoFeatureRuleHistory>();
        rh.ToTable("AutoFeatureRuleHistory", t => t.HasTrigger("TR_AutoFeatureRuleHistory_Immutable"));
        rh.HasOne(x => x.Rule).WithMany().HasForeignKey(x => x.AutoFeatureRuleId).OnDelete(DeleteBehavior.Restrict);
        ConfigureHistory(rh);
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var converter = new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, long>(
                value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero));
            foreach (var entity in modelBuilder.Model.GetEntityTypes())
                foreach (var property in entity.GetProperties().Where(p => p.ClrType == typeof(DateTimeOffset) || p.ClrType == typeof(DateTimeOffset?)).ToList())
                    modelBuilder.Entity(entity.ClrType).Property(property.Name).HasConversion(converter);
        }
    }

    private static void ConfigureAudit<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entity)
        where T : AuditedRuleRecord
    {
        entity.Property(x => x.CreatedBy).HasMaxLength(256);
        entity.Property(x => x.ModifiedBy).HasMaxLength(256);
        entity.Property(x => x.ChangeReason).HasMaxLength(1000);
        entity.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
    }

    private static void ConfigureHistory<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entity)
        where T : RuleHistoryRecord
    {
        entity.HasKey(x => x.HistoryId);
        entity.HasIndex(x => new { x.CreatedBy, x.OperationId }).IsUnique();
        entity.Property(x => x.CreatedBy).HasMaxLength(256);
        entity.Property(x => x.Action).HasMaxLength(30);
        entity.Property(x => x.RequestHash).HasMaxLength(64);
        entity.Property(x => x.ChangeReason).HasMaxLength(1000);
        entity.ToTable(table => table.UseSqlOutputClause(false));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new InvalidOperationException("Claims Rules writes must use the asynchronous audited writer.");

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        if (ChangeTracker.Entries<RuleHistoryRecord>().Any(e => e.State != EntityState.Unchanged)
            || ChangeTracker.Entries<AuditedRuleRecord>().Any(e => e.State == EntityState.Deleted))
            throw new InvalidOperationException("Claims Rules records cannot be deleted and history is append-only.");

        var entries = ChangeTracker.Entries<AuditedRuleRecord>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified).ToList();
        if (entries.Count == 0)
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (entries.Count != 1 || string.IsNullOrWhiteSpace(Actor) || Actor.Length > 256
            || OperationId == Guid.Empty || RequestHash.Length != 64 || Action is not ("Create" or "Edit" or "Expire"))
            throw new InvalidOperationException("An authorized audited mutation context is required.");

        var entry = entries[0];
        var value = entry.Entity;
        var before = entry.State == EntityState.Added ? null : JsonSerializer.Serialize(entry.OriginalValues.ToObject(), value.GetType(), ClaimsPortal.Services.ClaimsRules.ClaimsRulesService.JsonOptions);
        if (string.IsNullOrWhiteSpace(value.ChangeReason))
            throw new InvalidOperationException("Change reason is required.");
        if (entry.State == EntityState.Added)
        {
            value.CreatedBy = Actor;
            value.CreatedDate = DecisionTime;
        }
        else
        {
            if (entry.Property(x => x.CreatedBy).IsModified || entry.Property(x => x.CreatedDate).IsModified)
                throw new InvalidOperationException("Original creation attribution is immutable.");
        }
        value.ModifiedBy = Actor;
        value.ModifiedDate = DecisionTime;
        value.ConcurrencyToken = Guid.NewGuid();
        if (value is AutoFeatureRule versioned)
            versioned.RuleVersion = entry.State == EntityState.Added ? 1 : entry.OriginalValues.GetValue<int>(nameof(AutoFeatureRule.RuleVersion)) + 1;

        if (!Database.IsSqlServer())
        {
            var after = JsonSerializer.Serialize(value, value.GetType(), ClaimsPortal.Services.ClaimsRules.ClaimsRulesService.JsonOptions);
            RuleHistoryRecord history = value switch
            {
                CoverageProgram p => new CoverageProgramHistory { Program = p },
                AutoFeatureRule r => new AutoFeatureRuleHistory { Rule = r },
                _ => throw new InvalidOperationException("Unsupported rules record.")
            };
            history.Action = Action;
            history.OperationId = OperationId;
            history.RequestHash = RequestHash;
            history.CreatedBy = Actor;
            history.CreatedDate = DecisionTime;
            history.ChangeReason = value.ChangeReason;
            history.BeforeJson = before;
            history.AfterJson = after;
            Add(history);
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        await Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await Database.ExecuteSqlInterpolatedAsync(
                $"EXEC sys.sp_set_session_context @key=N'ClaimsRulesActor', @value={Actor}; EXEC sys.sp_set_session_context @key=N'ClaimsRulesAction', @value={Action}; EXEC sys.sp_set_session_context @key=N'ClaimsRulesOperation', @value={OperationId.ToString()}; EXEC sys.sp_set_session_context @key=N'ClaimsRulesHash', @value={RequestHash};", cancellationToken);
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        finally
        {
            try
            {
                await Database.ExecuteSqlRawAsync(
                    "EXEC sys.sp_set_session_context @key=N'ClaimsRulesActor', @value=NULL; EXEC sys.sp_set_session_context @key=N'ClaimsRulesAction', @value=NULL; EXEC sys.sp_set_session_context @key=N'ClaimsRulesOperation', @value=NULL; EXEC sys.sp_set_session_context @key=N'ClaimsRulesHash', @value=NULL;", CancellationToken.None);
            }
            finally { await Database.CloseConnectionAsync(); }
        }
    }
}
