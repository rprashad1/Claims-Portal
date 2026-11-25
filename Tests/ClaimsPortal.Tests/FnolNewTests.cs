using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ClaimsPortal.Components.Pages.Fnol;
using ClaimsPortal.Components.Shared;
using ClaimsPortal.Data;
using ClaimsPortal.Models;
using ClaimsPortal.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using SubClaim = ClaimsPortal.Models.SubClaim;

namespace ClaimsPortal.Tests;

public class FnolNewTests
{
    [Theory]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public async Task NextStep_AdvancesOnlyWhenDraftSaveSucceeds(int step, bool failSave)
    {
        await using var context = new ClaimsPortalDbContext(
            new DbContextOptionsBuilder<ClaimsPortalDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        using var services = new ServiceCollection().BuildServiceProvider();
        var service = new DatabaseClaimService(context,
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DatabaseClaimService>.Instance);
        var feature = new SubClaim
        {
            Id = 58217,
            SubClaimId = failSave ? -1 : 0,
            FeatureNumber = 1,
            ClaimType = step == 3 ? "InsuredDriver" : "ThirdPartyDriver",
            Coverage = "BI"
        };
        var wizard = new FnolNew();
        SetProperty(wizard, "DatabaseClaimService", service);
        SetField(wizard, "CurrentFnolNumber", "FNOL-wizard-test");
        SetField(wizard, "CurrentStep", step);
        SetField(wizard, "MaxVisitedStep", step);
        if (step == 3)
        {
            var driverStep = new FnolStep3_DriverAndInjury();
            SetField(driverStep, "DriverSaved", true);
            SetField(driverStep, "DriverSubClaims", new List<SubClaim> { feature });
            SetField(wizard, "step3Component", driverStep);
        }
        else
        {
            var thirdPartyStep = new FnolStep4_ThirdParties();
            SetField(thirdPartyStep, "ThirdPartySubClaims", new List<SubClaim> { feature });
            SetField(wizard, "step4Component", thirdPartyStep);
        }

        await InvokeAsync(wizard, step == 3 ? "GoToStep4" : "GoToStep5");

        Assert.Equal(failSave ? step : step + 1, GetField<int>(wizard, "CurrentStep"));
        Assert.Equal(failSave ? step : step + 1, GetField<int>(wizard, "MaxVisitedStep"));
        Assert.Same(feature, Assert.Single(GetField<Claim>(wizard, "CurrentClaim").SubClaims));
        Assert.Equal(58217, feature.Id);
        Assert.False(GetField<bool>(wizard, "IsSaving"));
        if (failSave)
        {
            Assert.Equal("Error saving progress. Please try again.", GetField<string>(wizard, "ErrorMessage"));
            Assert.Empty(await context.SubClaims.ToListAsync());
        }
        else
        {
            Assert.Equal((await context.SubClaims.SingleAsync()).SubClaimId, feature.SubClaimId);

            // Saving the same page again must not append the same features twice.
            SetField(wizard, "CurrentStep", step);
            await InvokeAsync(wizard, "SaveCurrentPageDraft");
            Assert.Single(await context.SubClaims.ToListAsync());
            Assert.Single(GetField<Claim>(wizard, "CurrentClaim").SubClaims);
        }
    }

    [Fact]
    public async Task VisitedForwardStep_DoesNotAdvanceWhenSaveFails()
    {
        await using var context = new ClaimsPortalDbContext(
            new DbContextOptionsBuilder<ClaimsPortalDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        using var services = new ServiceCollection().BuildServiceProvider();
        var service = new DatabaseClaimService(context,
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DatabaseClaimService>.Instance);
        var wizard = new FnolNew();
        SetProperty(wizard, "DatabaseClaimService", service);
        SetField(wizard, "CurrentStep", 3);
        SetField(wizard, "MaxVisitedStep", 4);
        GetField<Claim>(wizard, "CurrentClaim").SubClaims.Add(new SubClaim { SubClaimId = -1 });

        await InvokeAsync(wizard, "NavigateToStep", 4);

        Assert.Equal(3, GetField<int>(wizard, "CurrentStep"));
        Assert.Equal(4, GetField<int>(wizard, "MaxVisitedStep"));
        Assert.Equal("Error saving progress. Please try again.", GetField<string>(wizard, "ErrorMessage"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecreatedStep_RetainsExistingFeatureIdentity(bool driver)
    {
        var feature = new SubClaim { Id = 7, SubClaimId = 90001, FeatureNumber = 3 };
        object step = driver ? new FnolStep3_DriverAndInjury() : new FnolStep4_ThirdParties();
        SetProperty(step, "LookupService", new MockLookupService());
        SetProperty(step, "InitialSubClaims", new List<SubClaim> { feature });
        SetProperty(step, "StartingFeatureNumber", 4);

        await InvokeAsync(step, "OnInitializedAsync");

        var features = driver
            ? ((FnolStep3_DriverAndInjury)step).GetDriverSubClaims()
            : ((FnolStep4_ThirdParties)step).GetThirdPartySubClaims();
        Assert.Same(feature, Assert.Single(features));
        if (driver)
        {
            Invoke(step, "OnFeatureCreated", new SubClaim());
            Assert.Equal(8, features[1].Id);
            Assert.Equal(0, features[1].SubClaimId);
            Assert.Equal(4, features[1].FeatureNumber);
        }
        else
        {
            features.Add(new SubClaim { Id = 58217, FeatureNumber = 4 });
            Invoke(step, "RenumberFeatures");
        }
        Assert.Equal(7, feature.Id);
        Assert.Equal(90001, feature.SubClaimId);
        Assert.Equal(3, feature.FeatureNumber);
    }

    [Fact]
    public void FinancialActions_SendPersistedIdentityInsteadOfLocalSelectionKey()
    {
        var feature = new SubClaim { Id = 1, SubClaimId = (long)int.MaxValue + 100 };
        var panel = new FinancialsPanel();
        Invoke(panel, "OpenPaymentModal", feature);
        Assert.Equal(feature.SubClaimId, GetProperty<long?>(panel, "SelectedSubClaimId"));

        var grid = new SubClaimsSummaryGrid();
        SetProperty(grid, "SubClaims", new List<SubClaim> { feature });
        SetField(grid, "SelectedSubClaims", new List<int> { feature.Id });
        Invoke(grid, "PerformAction", "Payment");
        Assert.Equal(feature.SubClaimId, GetProperty<long?>(grid, "PaymentModalSubClaimId"));
        Invoke(grid, "PerformAction", "LossReserve");
        Assert.Equal(feature.SubClaimId, GetProperty<long?>(grid, "ReserveModalSubClaimId"));
    }

    private static void SetProperty(object component, string name, object value) =>
        component.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(component, value);

    private static T GetProperty<T>(object component, string name) =>
        (T)component.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(component)!;

    private static void SetField(object component, string name, object value) =>
        component.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, value);

    private static T GetField<T>(object component, string name) =>
        (T)component.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(component)!;

    private static object Invoke(object component, string name, params object[] arguments) =>
        component.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, arguments);

    private static Task InvokeAsync(object component, string name, params object[] arguments) =>
        (Task)Invoke(component, name, arguments);
}
