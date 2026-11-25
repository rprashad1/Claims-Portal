using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClaimsPortal.Data;
using ClaimsPortal.Models;
using ClaimsPortal.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ClaimsPortal.Tests
{
    public class DatabaseClaimServiceTests
    {
        private ClaimsPortalDbContext CreateInMemoryContext(string dbName)
        {
            return new ClaimsPortalDbContext(CreateInMemoryOptions(dbName));
        }

        private static DbContextOptions<ClaimsPortalDbContext> CreateInMemoryOptions(string dbName)
        {
            return new DbContextOptionsBuilder<ClaimsPortalDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;
        }

        [Fact]
        public async Task SaveDraft_PolicyExpiry_IsPersisted()
        {
            var dbName = Guid.NewGuid().ToString();
            await using var ctx = CreateInMemoryContext(dbName);
            var svc = CreateService(ctx);

            var expiry = new DateTime(2026, 12, 31);

            var claim = new Claim
            {
                PolicyInfo = new ClaimsPortal.Models.Policy { PolicyNumber = "P123", ExpiryDate = expiry }
            };

            var request = new FnolSaveRequest { ClaimData = claim, CreatedBy = "test" };

            var saved = await svc.SaveFnolDraftWithDetailsAsync(request);

            var fnol = ctx.FNOLs.FirstOrDefault(f => f.FnolId == saved.FnolId);
            Assert.NotNull(fnol);
            Assert.Equal(expiry.Date, fnol.PolicyExpirationDate?.Date);
        }

        [Fact]
        public async Task SaveDraft_ReportedByOther_CreatesEntityAndAddress()
        {
            var dbName = Guid.NewGuid().ToString();
            var options = CreateInMemoryOptions(dbName);
            await using var ctx = new ClaimsPortalDbContext(options);
            var svc = CreateService(ctx, new TestDbContextFactory(options));

            var claim = new Claim
            {
                LossDetails = new ClaimLossDetails
                {
                    ReportedBy = "Other",
                    ReportedByName = "Jane Reporter",
                    ReportedByPhone = "555-0100",
                    ReportedByEmail = "jane@example.com",
                    ReportedByAddress = new Address
                    {
                        StreetAddress = "123 Main St",
                        City = "Townsville",
                        State = "TS",
                        ZipCode = "12345"
                    }
                }
            };

            var request = new FnolSaveRequest { ClaimData = claim, CreatedBy = "test" };

            var saved = await svc.SaveFnolDraftWithDetailsAsync(request);

            var fnol = await ctx.FNOLs.FirstOrDefaultAsync(f => f.FnolId == saved.FnolId);
            Assert.NotNull(fnol);
            Assert.True(fnol.ReportedByEntityId.HasValue);

            var entity = await ctx.EntityMasters.FindAsync(fnol.ReportedByEntityId.Value);
            Assert.NotNull(entity);
            Assert.Equal("Jane Reporter", entity.EntityName);

            var addr = ctx.Addresses.FirstOrDefault(a => a.EntityId == entity.EntityId);
            Assert.NotNull(addr);
            Assert.Equal("123 Main St", addr.StreetAddress);
            Assert.Equal("Townsville", addr.City);
        }

        [Fact]
        public async Task SaveDraft_UpdatesExistingSubClaimAndPreservesFinancialReferences()
        {
            var dbName = Guid.NewGuid().ToString();
            await using var ctx = CreateInMemoryContext(dbName);
            var svc = CreateService(ctx);
            var request = CreateSubClaimSaveRequest();

            var saved = await svc.SaveFnolDraftWithDetailsAsync(request);
            request.FnolNumber = saved.FnolNumber;
            var subClaimId = request.ClaimData.SubClaims.Single().SubClaimId;
            var reserveId = await AddFinancialReferencesAsync(ctx, saved.ClaimNumber, subClaimId);

            request.ClaimData.SubClaims[0].Id = 70001;
            request.ClaimData.SubClaims[0].Coverage = "PD";
            request.ClaimData.SubClaims[0].ExpenseReserve = 999;
            request.ClaimData.SubClaims[0].IndemnityReserve = 999;
            request.ClaimData.SubClaims.Add(new ClaimsPortal.Models.SubClaim
            {
                FeatureNumber = 2,
                ClaimantName = "New Claimant",
                Coverage = "BI"
            });
            await svc.SaveFnolDraftWithDetailsAsync(request);

            var subClaims = await ctx.SubClaims.Where(s => s.FnolId == saved.FnolId).OrderBy(s => s.FeatureNumber).ToListAsync();
            Assert.Equal(2, subClaims.Count);
            Assert.Equal(subClaimId, subClaims[0].SubClaimId);
            Assert.Equal("PD", subClaims[0].Coverage);
            Assert.Equal(70001, request.ClaimData.SubClaims[0].Id);
            Assert.Equal(0m, subClaims[0].ExpenseReserve);
            Assert.Equal(0m, subClaims[0].IndemnityReserve);
            Assert.NotEqual(subClaimId, subClaims[1].SubClaimId);
            Assert.Equal(subClaimId, (await ctx.Payments.SingleAsync()).SubClaimId);
            Assert.Equal(subClaimId, (await ctx.Reserves.SingleAsync()).SubClaimId);
            Assert.Equal(reserveId, (await ctx.ReserveHistory.SingleAsync()).ReserveId);
            Assert.Equal(100m, (await ctx.Reserves.SingleAsync()).Amount);
            Assert.Equal(25m, (await ctx.Payments.SingleAsync()).Amount);
        }

        [Theory]
        [InlineData(1, "InsuredDriver", false)]
        [InlineData(58217, "ThirdPartyDriver", false)]
        [InlineData(1, "InsuredDriver", true)]
        [InlineData(58217, "ThirdPartyDriver", true)]
        public async Task Save_NewFeatureUsesOnlySubClaimId(int localId, string claimType, bool complete)
        {
            await using var ctx = CreateInMemoryContext(Guid.NewGuid().ToString());
            var svc = CreateService(ctx);
            var header = await svc.SaveFnolDraftWithDetailsAsync(new FnolSaveRequest());
            var request = CreateSubClaimSaveRequest();
            request.FnolNumber = header.FnolNumber;
            var feature = request.ClaimData.SubClaims.Single();
            feature.Id = localId;
            feature.ClaimType = claimType;

            var saved = complete
                ? await svc.SaveCompleteFnolAsync(request)
                : await svc.SaveFnolDraftWithDetailsAsync(request);

            var entity = await ctx.SubClaims.SingleAsync();
            Assert.Equal(header.FnolId, saved.FnolId);
            Assert.Equal(saved.FnolId, entity.FnolId);
            Assert.True(feature.SubClaimId > 0);
            Assert.Equal(entity.SubClaimId, feature.SubClaimId);
            Assert.Equal(localId, feature.Id);
            Assert.Equal(claimType, entity.ClaimantType);
        }

        [Fact]
        public async Task SaveDraft_LocalIdCollisionDoesNotUpdateExistingFeature()
        {
            await using var ctx = CreateInMemoryContext(Guid.NewGuid().ToString());
            var svc = CreateService(ctx);
            var request = CreateSubClaimSaveRequest();
            var saved = await svc.SaveFnolDraftWithDetailsAsync(request);
            request.FnolNumber = saved.FnolNumber;
            var existing = request.ClaimData.SubClaims.Single();
            var existingId = existing.SubClaimId;
            var added = new ClaimsPortal.Models.SubClaim
            {
                Id = checked((int)existingId),
                FeatureNumber = 2,
                ClaimantName = "New Claimant",
                Coverage = "PD"
            };
            request.ClaimData.SubClaims.Add(added);

            await svc.SaveFnolDraftWithDetailsAsync(request);

            Assert.Equal(2, await ctx.SubClaims.CountAsync());
            Assert.NotEqual(existingId, added.SubClaimId);
            Assert.Equal("BI", (await ctx.SubClaims.SingleAsync(s => s.SubClaimId == existingId)).Coverage);
            Assert.Equal(checked((int)existingId), added.Id);
        }

        [Theory]
        [InlineData("foreign", false)]
        [InlineData("missing", false)]
        [InlineData("negative", false)]
        [InlineData("duplicate", false)]
        [InlineData("foreign", true)]
        [InlineData("missing", true)]
        [InlineData("negative", true)]
        [InlineData("duplicate", true)]
        public async Task Save_RejectsInvalidPersistedIdentitiesBeforeWriting(string invalidKind, bool complete)
        {
            await using var ctx = CreateInMemoryContext(Guid.NewGuid().ToString());
            var svc = CreateService(ctx);
            var request = CreateSubClaimSaveRequest();
            var saved = await svc.SaveFnolDraftWithDetailsAsync(request);
            request.FnolNumber = saved.FnolNumber;
            var originalDescription = saved.LossDescription;
            var foreignRequest = CreateSubClaimSaveRequest();
            await svc.SaveFnolDraftWithDetailsAsync(foreignRequest);
            var feature = request.ClaimData.SubClaims.Single();

            switch (invalidKind)
            {
                case "foreign":
                    feature.SubClaimId = foreignRequest.ClaimData.SubClaims.Single().SubClaimId;
                    break;
                case "missing":
                    feature.SubClaimId = long.MaxValue;
                    break;
                case "negative":
                    feature.SubClaimId = -1;
                    break;
                case "duplicate":
                    request.ClaimData.SubClaims.Add(new ClaimsPortal.Models.SubClaim
                    {
                        Id = 90002,
                        SubClaimId = feature.SubClaimId
                    });
                    break;
            }
            request.ClaimData.LossDetails.LossDescription = "Must not be persisted";
            feature.Coverage = "PD";

            var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                if (complete)
                    await svc.SaveCompleteFnolAsync(request);
                else
                    await svc.SaveFnolDraftWithDetailsAsync(request);
            });

            var expectedMessage = invalidKind switch
            {
                "negative" => "Invalid SubClaim identity",
                "duplicate" => "was supplied more than once",
                _ => "does not belong to FNOL"
            };
            Assert.Contains(expectedMessage, error.Message);
            Assert.Equal(originalDescription, (await ctx.FNOLs.SingleAsync(f => f.FnolId == saved.FnolId)).LossDescription);
            Assert.All(await ctx.SubClaims.ToListAsync(), s => Assert.Equal("BI", s.Coverage));
            Assert.Equal(2, await ctx.SubClaims.CountAsync());
            Assert.Equal(2, await ctx.FNOLs.CountAsync());
            Assert.Empty(ctx.ChangeTracker.Entries().Where(e => e.State != EntityState.Unchanged));
        }

        [Fact]
        public async Task LoadAndSave_PreservesLongSubClaimIdAndLocalSelectionKey()
        {
            var options = CreateInMemoryOptions(Guid.NewGuid().ToString());
            await using var ctx = new ClaimsPortalDbContext(options);
            var svc = CreateService(ctx, new TestDbContextFactory(options));
            var header = await svc.SaveFnolDraftWithDetailsAsync(new FnolSaveRequest());
            var entity = new ClaimsPortal.Data.SubClaim
            {
                SubClaimId = (long)int.MaxValue + 100,
                FnolId = header.FnolId,
                FeatureNumber = 1,
                Coverage = "BI"
            };
            ctx.SubClaims.Add(entity);
            await ctx.SaveChangesAsync();

            var claim = await svc.GetClaimWithDetailsAsync(header.FnolNumber);
            Assert.NotNull(claim);
            var feature = Assert.Single(claim.SubClaims);
            Assert.Equal(entity.SubClaimId, feature.SubClaimId);
            Assert.Equal(1, feature.Id);
            feature.Coverage = "PD";
            await svc.SaveFnolDraftWithDetailsAsync(new FnolSaveRequest
            {
                FnolNumber = header.FnolNumber,
                ClaimData = claim
            });

            Assert.Equal(entity.SubClaimId, feature.SubClaimId);
            Assert.Equal(1, feature.Id);
            Assert.Equal("PD", (await ctx.SubClaims.SingleAsync()).Coverage);
        }

        [Fact]
        public async Task SaveCompleteFnol_PreservesDraftSubClaimIdentityAndFinancialReferences()
        {
            var dbName = Guid.NewGuid().ToString();
            await using var ctx = CreateInMemoryContext(dbName);
            var svc = CreateService(ctx);
            var request = CreateSubClaimSaveRequest();

            var draft = await svc.SaveFnolDraftWithDetailsAsync(request);
            request.FnolNumber = draft.FnolNumber;
            var subClaimId = request.ClaimData.SubClaims.Single().SubClaimId;
            var reserveId = await AddFinancialReferencesAsync(ctx, draft.ClaimNumber, subClaimId);

            var completed = await svc.SaveCompleteFnolAsync(request);

            Assert.Equal(draft.FnolId, completed.FnolId);
            Assert.Equal(subClaimId, (await ctx.SubClaims.SingleAsync()).SubClaimId);
            Assert.Equal(subClaimId, (await ctx.Payments.SingleAsync()).SubClaimId);
            Assert.Equal(subClaimId, (await ctx.Reserves.SingleAsync()).SubClaimId);
            Assert.Equal(reserveId, (await ctx.ReserveHistory.SingleAsync()).ReserveId);
        }

        [Fact]
        public async Task SaveCompleteFnol_RepeatedCompletedSavePreservesSubClaimIdentityAndFinancialReferences()
        {
            var dbName = Guid.NewGuid().ToString();
            await using var ctx = CreateInMemoryContext(dbName);
            var svc = CreateService(ctx);
            var request = CreateSubClaimSaveRequest();

            var completed = await svc.SaveCompleteFnolAsync(request);
            request.FnolNumber = completed.FnolNumber;
            var subClaimId = request.ClaimData.SubClaims.Single().SubClaimId;
            var reserveId = await AddFinancialReferencesAsync(ctx, completed.ClaimNumber, subClaimId);

            await svc.SaveCompleteFnolAsync(request);

            Assert.Equal(1, await ctx.SubClaims.CountAsync());
            Assert.Equal(subClaimId, (await ctx.SubClaims.SingleAsync()).SubClaimId);
            Assert.Equal(subClaimId, (await ctx.Payments.SingleAsync()).SubClaimId);
            Assert.Equal(subClaimId, (await ctx.Reserves.SingleAsync()).SubClaimId);
            Assert.Equal(reserveId, (await ctx.ReserveHistory.SingleAsync()).ReserveId);
        }

        private static FnolSaveRequest CreateSubClaimSaveRequest()
        {
            return new FnolSaveRequest
            {
                CreatedBy = "identity-test",
                ClaimData = new Claim
                {
                    SubClaims = new List<ClaimsPortal.Models.SubClaim>
                    {
                        new()
                        {
                            FeatureNumber = 1,
                            ClaimantName = "Existing Claimant",
                            Coverage = "BI"
                        }
                    }
                }
            };
        }

        private static async Task<long> AddFinancialReferencesAsync(
            ClaimsPortalDbContext context,
            string claimNumber,
            long subClaimId)
        {
            var reserve = new Reserve
            {
                ClaimNumber = claimNumber,
                SubClaimId = subClaimId,
                CategoryId = 1,
                Amount = 100,
                Available = 100
            };
            context.Reserves.Add(reserve);
            context.Payments.Add(new Payment
            {
                ClaimNumber = claimNumber,
                SubClaimId = subClaimId,
                CategoryId = 1,
                Amount = 25,
                Status = "Pending"
            });
            await context.SaveChangesAsync();

            var history = new ReserveHistory
            {
                ReserveId = reserve.ReserveId,
                ChangeType = "Setup",
                Amount = 100,
                BalanceAfter = 100
            };
            context.ReserveHistory.Add(history);
            await context.SaveChangesAsync();
            return reserve.ReserveId;
        }

        private static DatabaseClaimService CreateService(ClaimsPortalDbContext context)
        {
            return CreateService(context, null);
        }

        private static DatabaseClaimService CreateService(
            ClaimsPortalDbContext context,
            IDbContextFactory<ClaimsPortalDbContext> contextFactory)
        {
            var serviceProvider = new ServiceCollection().BuildServiceProvider();
            return new DatabaseClaimService(
                context,
                serviceProvider.GetRequiredService<IServiceScopeFactory>(),
                NullLogger<DatabaseClaimService>.Instance,
                contextFactory);
        }

        private sealed class TestDbContextFactory(DbContextOptions<ClaimsPortalDbContext> options)
            : IDbContextFactory<ClaimsPortalDbContext>
        {
            public ClaimsPortalDbContext CreateDbContext() => new(options);
        }
    }
}
