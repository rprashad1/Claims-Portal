using System;
using System.Linq;
using System.Threading.Tasks;
using ClaimsPortal.Models.ClaimsRules;
using ClaimsPortal.Services.ClaimsRules;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ClaimsPortal.Tests;

public sealed class ClaimsRulesSqlServerTests
{
    [SqlServerRulesFact]
    public async Task MigrationAndAuditedWriter_EnforceDatabaseControlsAndReplay()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("CLAIMSRULES_TEST_SQLSERVER"))
        {
            InitialCatalog = "ClaimsRulesTests_" + Guid.NewGuid().ToString("N")
        };
        await using var host = RulesTestHost.SqlServer(connection.ConnectionString);
        try
        {
            await using (var migrate = host.Factory.CreateDbContext()) await migrate.Database.MigrateAsync();
            var input = RulesTestHost.ProgramInput();
            var operation = Guid.NewGuid();
            var program = await host.Service.SaveProgramAsync(input, operation);
            var replay = await host.Service.SaveProgramAsync(input, operation);
            Assert.Equal(program.CoverageProgramId, replay.CoverageProgramId);
            Assert.Equal(program.ConcurrencyToken, replay.ConcurrencyToken);
            Assert.Equal(1, (await host.Service.ProgramHistoryAsync(program.CoverageProgramId)).Total);
            await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(input, Guid.NewGuid()));
            Assert.Equal(1, (await host.Service.ProgramHistoryAsync(program.CoverageProgramId)).Total);
            input.Name = "Updated SQL program";
            var edited = await host.Service.SaveProgramAsync(input, Guid.NewGuid(), program.CoverageProgramId, program.ConcurrencyToken);
            Assert.Equal(2, (await host.Service.ProgramHistoryAsync(program.CoverageProgramId)).Total);
            await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.PIP), Guid.NewGuid());
            await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.BI), Guid.NewGuid());
            var beforeRules = await host.Service.RulesAsync();
            var resolution = await host.Resolver.PreviewAsync(new(program.CoverageProgramId, host.Clock.GetUtcNow(), PartyType.InsuredPassenger, true, null, null));
            Assert.Equal(new[] { FeatureType.BI, FeatureType.PIP }, resolution.ExpectedFeatures);
            Assert.Equal(2, (await host.Service.RulesAsync()).Total);
            Assert.Equal(beforeRules.Items.Select(r => r.ConcurrencyToken), (await host.Service.RulesAsync()).Items.Select(r => r.ConcurrencyToken));

            await using var direct = host.Factory.CreateDbContext();
            await Assert.ThrowsAsync<SqlException>(() => direct.Database.ExecuteSqlRawAsync("UPDATE CoverageProgram SET Name='Unaudited';"));
            await Assert.ThrowsAsync<SqlException>(() => direct.Database.ExecuteSqlRawAsync("DELETE FROM CoverageProgram;"));
            await Assert.ThrowsAsync<SqlException>(() => direct.Database.ExecuteSqlRawAsync("UPDATE CoverageProgramHistory SET ChangeReason='Overwrite';"));
            await Assert.ThrowsAsync<SqlException>(() => direct.Database.ExecuteSqlRawAsync("DELETE FROM AutoFeatureRuleHistory;"));
            await Assert.ThrowsAsync<SqlException>(() => direct.Database.ExecuteSqlRawAsync("""
                INSERT INTO CoverageProgramHistory(CoverageProgramId,Action,OperationId,RequestHash,CreatedBy,CreatedDate,ChangeReason,AfterJson)
                SELECT TOP(1) CoverageProgramId,'Edit',NEWID(),REPLICATE('A',64),'spoofed',SYSDATETIMEOFFSET(),'fake','[]' FROM CoverageProgram;
                """));
            var pip = (await host.Service.RulesAsync()).Items.Single(r => r.FeatureType == FeatureType.PIP);
            var ruleInput = RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.PIP); ruleInput.Priority = 3;
            var ruleEdited = await host.Service.SaveRuleAsync(ruleInput, Guid.NewGuid(), pip.AutoFeatureRuleId, pip.ConcurrencyToken);
            Assert.Equal(2, ruleEdited.RuleVersion);
            Assert.Equal(2, (await host.Service.RuleHistoryAsync(pip.AutoFeatureRuleId)).Total);
            await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveRuleAsync(ruleInput, Guid.NewGuid(), pip.AutoFeatureRuleId, pip.ConcurrencyToken));
            Assert.Equal(edited.Name, (await host.Service.ProgramAsync(program.CoverageProgramId)).Name);
        }
        finally
        {
            // Only this test's freshly generated database is eligible for cleanup.
            await using var cleanup = host.Factory.CreateDbContext();
            await cleanup.Database.EnsureDeletedAsync();
        }
    }
}

public sealed class SqlServerRulesFactAttribute : FactAttribute
{
    public SqlServerRulesFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("CLAIMSRULES_TEST_SQLSERVER")))
            Skip = "Set CLAIMSRULES_TEST_SQLSERVER only for an explicitly authorized disposable SQL Server test instance.";
    }
}
