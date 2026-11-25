using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using ClaimsPortal.Data;
using ClaimsPortal.Models.ClaimsRules;
using ClaimsPortal.Services.ClaimsRules;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClaimsPortal.Tests;

public sealed class ClaimsRulesResolutionTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 25, 15, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(PartyType.InsuredDriver, FeatureType.PIP)]
    [InlineData(PartyType.InsuredPassenger, FeatureType.PIP, FeatureType.BI)]
    [InlineData(PartyType.Pedestrian, FeatureType.PIP, FeatureType.BI)]
    [InlineData(PartyType.Bicyclist, FeatureType.PIP, FeatureType.BI)]
    [InlineData(PartyType.ThirdPartyDriver, FeatureType.BI)]
    [InlineData(PartyType.ThirdPartyPassenger, FeatureType.BI)]
    [InlineData(PartyType.PedestrianProperty, FeatureType.PD)]
    [InlineData(PartyType.BicyclistProperty, FeatureType.PD)]
    [InlineData(PartyType.OtherProperty, FeatureType.PD)]
    [InlineData(PartyType.ThirdPartyVehicle, FeatureType.PD)]
    public void Matrix_ProducesExactAdditiveOutputs(PartyType party, params FeatureType[] outputs)
    {
        var program = Program();
        var rules = outputs.Select((feature, index) => Rule(party, feature, index)).ToList();
        var result = RuleResolutionService.Resolve(program, rules, new(1, At, party, true, true, true));
        Assert.Equal(outputs, result.ExpectedFeatures);
        Assert.False(result.ReviewRequired);
        Assert.Equal(outputs.Length, result.Matches.Count);
    }

    [Theory]
    [InlineData("NY_STANDARD_AUTO")]
    [InlineData("NY_TLC")]
    [InlineData("UBER_TNC")]
    [InlineData("BLACKCAR")]
    [InlineData("LIVERY")]
    [InlineData("NEMT")]
    public void ProgramIsolationAndDeduplication_PreserveAllMatchingVersions(string code)
    {
        var program = Program(); program.ProgramCode = code;
        var a = Rule(PartyType.InsuredPassenger, FeatureType.PIP, 0);
        var b = Rule(PartyType.InsuredPassenger, FeatureType.PIP, 1);
        var bi = Rule(PartyType.InsuredPassenger, FeatureType.BI, 2);
        var foreign = Rule(PartyType.InsuredPassenger, FeatureType.PD, 3); foreign.CoverageProgramId = 2;
        var result = RuleResolutionService.Resolve(program, [a, b, bi, foreign], new(1, At, PartyType.InsuredPassenger, true, null, null));
        Assert.Equal(new[] { FeatureType.PIP, FeatureType.BI }, result.ExpectedFeatures);
        Assert.Equal(3, result.Matches.Count);
        Assert.All(result.Matches, match => Assert.Equal(1, match.RuleVersion));
    }

    [Fact]
    public void UnknownAndNo_AreNotInterchangeable()
    {
        var rule = Rule(PartyType.Pedestrian, FeatureType.PIP, 0);
        var unknown = RuleResolutionService.Resolve(Program(), [rule], new(1, At, PartyType.Pedestrian, null, null, null));
        Assert.True(unknown.ReviewRequired); Assert.Empty(unknown.ExpectedFeatures);
        var no = RuleResolutionService.Resolve(Program(), [rule], new(1, At, PartyType.Pedestrian, false, null, null));
        Assert.False(no.ReviewRequired); Assert.Empty(no.ExpectedFeatures);
    }

    [Fact]
    public void EffectiveWindowsAndDisabledRules_AreExcluded()
    {
        var expired = Rule(PartyType.InsuredPassenger, FeatureType.PIP, 0); expired.ExpirationDate = At;
        var disabled = Rule(PartyType.InsuredPassenger, FeatureType.BI, 1); disabled.IsActive = false;
        var future = Rule(PartyType.InsuredPassenger, FeatureType.PIP, 2); future.EffectiveDate = At.AddSeconds(1);
        var active = Rule(PartyType.InsuredPassenger, FeatureType.BI, 3); active.EffectiveDate = At;
        var result = RuleResolutionService.Resolve(Program(), [expired, disabled, future, active], new(1, At, PartyType.InsuredPassenger, true, null, null));
        Assert.Equal(new[] { FeatureType.BI }, result.ExpectedFeatures);
        var program = Program(); program.ExpirationDate = At;
        Assert.True(RuleResolutionService.Resolve(program, [active], new(1, At, PartyType.InsuredPassenger, true, null, null)).ReviewRequired);
    }

    [Fact]
    public void PhysicalDamage_RequiresConfirmedCauseAndSyntheticPresence()
    {
        var collision = Rule(PartyType.InsuredVehicle, FeatureType.Collision, 0); collision.Cause = PhysicalDamageCause.Collision;
        var fire = Rule(PartyType.InsuredVehicle, FeatureType.Comprehensive, 1); fire.Cause = PhysicalDamageCause.Fire;
        var result = RuleResolutionService.Resolve(Program(), [collision, fire], new(1, At, PartyType.InsuredVehicle, null, null, true, PhysicalDamageCause.Fire, true, true));
        Assert.Equal(new[] { FeatureType.Comprehensive }, result.ExpectedFeatures);
        Assert.Empty(RuleResolutionService.Resolve(Program(), [collision], new(1, At, PartyType.InsuredVehicle, null, null, true, PhysicalDamageCause.Collision, false)).ExpectedFeatures);
        Assert.True(RuleResolutionService.Resolve(Program(), [collision], new(1, At, PartyType.InsuredVehicle, null, null, true)).ReviewRequired);
        Assert.True(RuleResolutionService.Resolve(Program(), [fire], new(1, At, PartyType.InsuredVehicle, null, null, true, PhysicalDamageCause.Fire)).ReviewRequired);
    }

    [Fact]
    public void WindowsGroupPolicies_RequireAuthenticatedMembership()
    {
        var options = new ClaimsRulesAccessOptions { AdministratorGroups = ["DOMAIN\\RuleAdmins"], ViewerGroups = ["DOMAIN\\RuleViewers"] };
        var member = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "DOMAIN\\member"), new Claim(ClaimTypes.Role, "DOMAIN\\RuleAdmins")], "Windows"));
        Assert.True(ClaimsRulesPolicies.CanAccess(member, options, true));
        Assert.True(ClaimsRulesPolicies.CanAccess(member, options, false));
        var viewer = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "DOMAIN\\viewer"), new Claim(ClaimTypes.Role, "DOMAIN\\RuleViewers")], "Windows"));
        Assert.True(ClaimsRulesPolicies.CanAccess(viewer, options, false));
        Assert.False(ClaimsRulesPolicies.CanAccess(viewer, options, true));
        Assert.False(ClaimsRulesPolicies.CanAccess(new ClaimsPrincipal(new ClaimsIdentity()), options, false));
    }

    internal static CoverageProgram Program() => new()
    {
        CoverageProgramId = 1, ProgramCode = "NY_STANDARD_AUTO", EffectiveDate = At.AddDays(-1), SupportsNyPip = true
    };

    internal static AutoFeatureRule Rule(PartyType party, FeatureType feature, int index)
    {
        var person = party is PartyType.InsuredDriver or PartyType.InsuredPassenger or PartyType.Pedestrian or PartyType.Bicyclist or PartyType.ThirdPartyDriver or PartyType.ThirdPartyPassenger;
        var vehicle = party is PartyType.InsuredVehicle or PartyType.ThirdPartyVehicle;
        return new() { AutoFeatureRuleId = index + 1, CoverageProgramId = 1, RuleCode = $"RULE_{index}", PartyType = party,
            FeatureType = feature, Priority = index, RuleVersion = 1, EffectiveDate = At.AddDays(-1),
            InjuryFlag = person ? true : null, VehicleDamageFlag = vehicle ? true : null, PropertyDamageFlag = !person && !vehicle ? true : null };
    }
}

public sealed class ClaimsRulesIntegrationTests
{
    [Fact]
    public async Task ProgramLifecycle_AuditsReplaysConcurrencyAndCodeReservation()
    {
        await using var host = await RulesTestHost.Create();
        var input = RulesTestHost.ProgramInput();
        var operation = Guid.NewGuid();
        var program = await host.Service.SaveProgramAsync(input, operation);
        var replay = await host.Service.SaveProgramAsync(input, operation);
        Assert.Equal(program.CoverageProgramId, replay.CoverageProgramId);
        Assert.Equal(program.ConcurrencyToken, replay.ConcurrencyToken);
        Assert.Equal("DOMAIN\\rules-admin", program.CreatedBy);
        Assert.Equal(program.CreatedDate, program.ModifiedDate);
        Assert.Equal(1, (await host.Service.ProgramHistoryAsync(program.CoverageProgramId)).Total);
        input.Name = "Updated";
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(input, operation));
        var edited = await host.Service.SaveProgramAsync(input, Guid.NewGuid(), program.CoverageProgramId, program.ConcurrencyToken);
        Assert.Equal(program.CreatedDate, edited.CreatedDate);
        Assert.NotEqual(program.ConcurrencyToken, edited.ConcurrencyToken);
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(input, Guid.NewGuid(), program.CoverageProgramId, program.ConcurrencyToken));
        var expired = await host.Service.ExpireProgramAsync(edited.CoverageProgramId, edited.ConcurrencyToken, Guid.NewGuid(), null, "Retired");
        Assert.Equal(RuleStatus.Expired, ClaimsRulesService.Status(expired, host.Clock.GetUtcNow()));
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(input, Guid.NewGuid(), expired.CoverageProgramId, expired.ConcurrencyToken));
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(input, Guid.NewGuid()));
        var history = await host.Service.ProgramHistoryAsync(program.CoverageProgramId);
        Assert.Equal(3, history.Total);
        Assert.Contains("\"Name\":\"Updated\"", history.Items[0].BeforeJson);
        Assert.NotEmpty(history.Items[0].AfterJson);
    }

    [Fact]
    public async Task RuleLifecycle_VersionsAndPurePreview_PersistOnlyFourConfigurationTables()
    {
        await using var host = await RulesTestHost.Create();
        var program = await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        var pipInput = RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.PIP);
        var pip = await host.Service.SaveRuleAsync(pipInput, Guid.NewGuid());
        await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.BI), Guid.NewGuid());
        pipInput.Priority = 5;
        var edited = await host.Service.SaveRuleAsync(pipInput, Guid.NewGuid(), pip.AutoFeatureRuleId, pip.ConcurrencyToken);
        Assert.Equal(2, edited.RuleVersion);
        var preview = await host.Resolver.PreviewAsync(new(program.CoverageProgramId, host.Clock.GetUtcNow(), PartyType.InsuredPassenger, true, null, null));
        Assert.Equal(new[] { FeatureType.BI, FeatureType.PIP }, preview.ExpectedFeatures);
        Assert.Equal(new[] { 1, 2 }, preview.Matches.Select(m => m.RuleVersion));
        Assert.Equal(2, (await host.Service.RuleHistoryAsync(pip.AutoFeatureRuleId)).Total);
        var expired = await host.Service.ExpireRuleAsync(edited.AutoFeatureRuleId, edited.ConcurrencyToken, Guid.NewGuid(), null, "Stop rule");
        Assert.Equal(3, expired.RuleVersion);
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveRuleAsync(pipInput, Guid.NewGuid(), pip.AutoFeatureRuleId, expired.ConcurrencyToken));
        await using var db = host.Factory.CreateDbContext();
        Assert.Equal(new[] { "AutoFeatureRule", "AutoFeatureRuleHistory", "CoverageProgram", "CoverageProgramHistory" },
            db.Model.GetEntityTypes().Select(e => e.GetTableName()).OrderBy(x => x));
        Assert.Equal(2, await db.AutoFeatureRules.CountAsync());
        Assert.Equal(4, await db.AutoFeatureRuleHistory.CountAsync());
    }

    [Fact]
    public async Task HistoryFailure_RollsBackConfigurationInsert()
    {
        await using var host = await RulesTestHost.Create();
        await using (var db = host.Factory.CreateDbContext())
            await db.Database.ExecuteSqlRawAsync("CREATE TRIGGER FailHistory BEFORE INSERT ON CoverageProgramHistory BEGIN SELECT RAISE(ABORT, 'history unavailable'); END;");
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid()));
        await using var check = host.Factory.CreateDbContext();
        Assert.Equal(0, await check.CoveragePrograms.CountAsync());
        Assert.Equal(0, await check.CoverageProgramHistory.CountAsync());
    }

    [Fact]
    public async Task HistoryAndPrograms_RejectDirectEfDeletionAndUnauditedWrites()
    {
        await using var host = await RulesTestHost.Create();
        var program = await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        await using var db = host.Factory.CreateDbContext();
        var history = await db.CoverageProgramHistory.SingleAsync();
        history.ChangeReason = "Overwrite";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Remove(await db.CoveragePrograms.SingleAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        (await db.CoveragePrograms.SingleAsync()).Name = "Unaudited";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        Assert.Equal(program.Name, (await host.Service.ProgramAsync(program.CoverageProgramId)).Name);
    }

    [Fact]
    public async Task ViewerAndUnauthenticatedAccess_AreDeniedForMutations()
    {
        await using var host = await RulesTestHost.Create("DOMAIN\\rules-viewer");
        Assert.Empty((await host.Service.ProgramsAsync()).Items);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid()));
        host.Authentication.User = new ClaimsPrincipal(new ClaimsIdentity());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Service.ProgramsAsync());
    }

    [Fact]
    public async Task PaginationStatusAndCapabilities_AreValidated()
    {
        await using var host = await RulesTestHost.Create();
        var invalid = RulesTestHost.ProgramInput(); invalid.SupportsNyPip = null;
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(invalid, Guid.NewGuid()));
        invalid = RulesTestHost.ProgramInput(); invalid.SupportsTlcApip = true;
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(invalid, Guid.NewGuid()));
        invalid = RulesTestHost.ProgramInput(); invalid.ProgramCode = "\u0131NVALID";
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(invalid, Guid.NewGuid()));
        foreach (var code in ClaimsRulesService.ExampleProgramCodes)
        {
            var input = RulesTestHost.ProgramInput(); input.ProgramCode = code; input.Name = code;
            await host.Service.SaveProgramAsync(input, Guid.NewGuid());
        }
        var page = await host.Service.ProgramsAsync("", RuleStatus.Active, 2, 2);
        Assert.Equal(6, page.Total); Assert.Equal(2, page.Items.Count);
        Assert.Equal(1, (await host.Service.ProgramsAsync("NY_TLC")).Total);
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.ProgramsAsync(pageSize: 101));
        var program = (await host.Service.ProgramsAsync()).Items[0];
        var rule = RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.PIP); rule.InjuryFlag = null;
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveRuleAsync(rule, Guid.NewGuid()));
    }

    [Theory]
    [InlineData(PartyType.InsuredPassenger, FeatureType.PIP, FeatureType.BI)]
    [InlineData(PartyType.Pedestrian, FeatureType.PIP, FeatureType.BI)]
    [InlineData(PartyType.ThirdPartyVehicle, FeatureType.PD)]
    public async Task StoredRules_ResolveRequestedExamples(PartyType party, params FeatureType[] features)
    {
        await using var host = await RulesTestHost.Create();
        var program = await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        foreach (var feature in features)
        {
            var input = RulesTestHost.RuleInput(program.CoverageProgramId, feature);
            input.PartyType = party;
            input.InjuryFlag = party == PartyType.ThirdPartyVehicle ? null : true;
            input.VehicleDamageFlag = party == PartyType.ThirdPartyVehicle ? true : null;
            await host.Service.SaveRuleAsync(input, Guid.NewGuid());
        }
        var result = await host.Resolver.PreviewAsync(new(program.CoverageProgramId, host.Clock.GetUtcNow(), party, true, null, true));
        Assert.True(features.ToHashSet().SetEquals(result.ExpectedFeatures));
        Assert.False(result.ReviewRequired);
    }

    [Fact]
    public async Task CapabilityEdits_CannotInvalidateEnabledPipRules()
    {
        await using var host = await RulesTestHost.Create();
        var input = RulesTestHost.ProgramInput();
        var program = await host.Service.SaveProgramAsync(input, Guid.NewGuid());
        await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.PIP), Guid.NewGuid());
        input.SupportsNyPip = false; input.SupportsObel = false;
        await Assert.ThrowsAsync<ClaimsRulesException>(() => host.Service.SaveProgramAsync(input, Guid.NewGuid(), program.CoverageProgramId, program.ConcurrencyToken));
        Assert.True((await host.Service.ProgramAsync(program.CoverageProgramId)).SupportsNyPip);
    }

    [Fact]
    public async Task ExistingRule_CanScheduleExpirationWithoutRewritingItsPastStart()
    {
        await using var host = await RulesTestHost.Create();
        var program = await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        var input = RulesTestHost.RuleInput(program.CoverageProgramId, FeatureType.PIP);
        var rule = await host.Service.SaveRuleAsync(input, Guid.NewGuid());
        host.Clock.Now = host.Clock.Now.AddDays(1);
        input.ExpirationDate = host.Clock.Now.AddDays(2).UtcDateTime;
        var edited = await host.Service.SaveRuleAsync(input, Guid.NewGuid(), rule.AutoFeatureRuleId, rule.ConcurrencyToken);
        Assert.Equal(rule.EffectiveDate, edited.EffectiveDate);
        Assert.Equal(2, edited.RuleVersion);
        Assert.Equal(ClaimsRulesService.Utc(input.ExpirationDate.Value), edited.ExpirationDate);
    }
}

internal sealed class RulesTestHost : IAsyncDisposable
{
    private readonly SqliteConnection connection;
    private readonly ServiceProvider services;
    internal ClaimsRulesService Service => services.GetRequiredService<ClaimsRulesService>();
    internal RuleResolutionService Resolver => services.GetRequiredService<RuleResolutionService>();
    internal IDbContextFactory<ClaimsRulesDbContext> Factory => services.GetRequiredService<IDbContextFactory<ClaimsRulesDbContext>>();
    internal FixedAuthentication Authentication { get; }
    internal FixedClock Clock { get; } = new();

    private RulesTestHost(SqliteConnection connection, string user, string sqlConnection = null)
    {
        this.connection = connection;
        Authentication = new() { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, user)], "test-windows")) };
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddSingleton<AuthenticationStateProvider>(Authentication);
        collection.AddSingleton<TimeProvider>(Clock);
        collection.AddAuthorization(options =>
        {
            var access = new ClaimsRulesAccessOptions { AdministratorAccounts = ["DOMAIN\\rules-admin"], ViewerAccounts = ["DOMAIN\\rules-viewer"] };
            options.AddPolicy(ClaimsRulesPolicies.View, p => p.RequireAssertion(c => ClaimsRulesPolicies.CanAccess(c.User, access, false)));
            options.AddPolicy(ClaimsRulesPolicies.Administer, p => p.RequireAssertion(c => ClaimsRulesPolicies.CanAccess(c.User, access, true)));
        });
        collection.AddDbContextFactory<ClaimsRulesDbContext>(options =>
        {
            if (sqlConnection == null) options.UseSqlite(connection);
            else options.UseSqlServer(sqlConnection, sql => sql.MigrationsHistoryTable("__ClaimsRulesMigrationsHistory"));
        });
        collection.AddScoped<ClaimsRulesAccess>();
        collection.AddScoped<ClaimsRulesService>();
        collection.AddScoped<RuleResolutionService>();
        services = collection.BuildServiceProvider();
    }

    internal static async Task<RulesTestHost> Create(string user = "DOMAIN\\rules-admin")
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var host = new RulesTestHost(connection, user);
        await using var db = host.Factory.CreateDbContext();
        await db.Database.EnsureCreatedAsync();
        return host;
    }
    internal static ProgramInput ProgramInput() => new()
    {
        ProgramCode = "NY_STANDARD_AUTO", Name = "NY Standard", VehicleUse = "PrivatePassenger",
        SupportsSplitLimits = true, SupportsCombinedSingleLimits = true, SupportsNyPip = true,
        SupportsTlcApip = false, SupportsObel = true, EffectiveDate = new DateTime(2026, 11, 25), ChangeReason = "Approved catalogue entry"
    };
    internal static FeatureRuleInput RuleInput(long programId, FeatureType feature) => new()
    {
        CoverageProgramId = programId, RuleCode = $"PASSENGER_{feature.ToString().ToUpperInvariant()}", PartyType = PartyType.InsuredPassenger,
        InjuryFlag = true, FeatureType = feature, EffectiveDate = new DateTime(2026, 11, 25), ChangeReason = "Approved feature test"
    };
    internal static RulesTestHost SqlServer(string connectionString) => new(null, "DOMAIN\\rules-admin", connectionString);
    public async ValueTask DisposeAsync() { await services.DisposeAsync(); if (connection != null) await connection.DisposeAsync(); }
    internal sealed class FixedClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 11, 25, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    internal sealed class FixedAuthentication : AuthenticationStateProvider
    {
        internal ClaimsPrincipal User { get; set; }
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(User));
    }
}
