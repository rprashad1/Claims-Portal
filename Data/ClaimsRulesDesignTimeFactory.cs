using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ClaimsPortal.Data;

public sealed class ClaimsRulesDesignTimeFactory : IDesignTimeDbContextFactory<ClaimsRulesDbContext>
{
    public ClaimsRulesDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<ClaimsRulesDbContext>()
            .UseSqlServer(sql => sql.MigrationsHistoryTable("__ClaimsRulesMigrationsHistory"))
            .Options);
}
