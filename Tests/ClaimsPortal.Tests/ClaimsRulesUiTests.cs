using System;
using System.Linq;
using System.Threading.Tasks;
using Bunit;
using ClaimsPortal.Components.Pages.Admin.ClaimsRules;
using ClaimsPortal.Services.ClaimsRules;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClaimsPortal.Tests;

public sealed class ClaimsRulesUiTests
{
    [Fact]
    public async Task ProgramPage_RendersProgramsAndCreatesAuditedProgramThroughForm()
    {
        await using var host = await RulesTestHost.Create();
        await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        using var context = Context(host, true);
        var page = context.Render<CoveragePrograms>();
        page.WaitForAssertion(() => Assert.Contains("NY_STANDARD_AUTO", page.Markup));
        page.FindAll("button").Single(b => b.TextContent == "Create Program").Click();
        page.Find("input[list='program-examples']").Change("NEMT");
        page.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Name")).QuerySelector("input").Change("NEMT test");
        page.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Vehicle Use")).QuerySelector("input").Change("NEMT");
        string[] capabilities = ["true", "false", "true", "false", "false"];
        for (var i = 0; i < capabilities.Length; i++)
            page.Find("form").QuerySelectorAll("select")[i].Change(capabilities[i]);
        page.Find("form textarea[name='Form.ChangeReason']").Change("UI approved creation");
        page.Find("form").Submit();
        page.WaitForAssertion(() => Assert.Contains("NEMT test", page.Markup));
        var program = (await host.Service.ProgramsAsync("NEMT")).Items.Single();
        Assert.Equal("DOMAIN\\rules-admin", program.CreatedBy);
        Assert.Equal(1, (await host.Service.ProgramHistoryAsync(program.CoverageProgramId)).Total);
    }

    [Fact]
    public async Task RulePage_RendersCurrentVersionsWithoutFeatureCreation()
    {
        await using var host = await RulesTestHost.Create();
        var program = await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, Models.ClaimsRules.FeatureType.PIP), Guid.NewGuid());
        using var context = Context(host, true);
        var page = context.Render<AutoFeatureRules>();
        page.WaitForAssertion(() => Assert.Contains("PASSENGER_PIP", page.Markup));
        Assert.Contains("Rule Preview", page.Markup);
        Assert.Contains("Create Rule", page.Markup);
        Assert.DoesNotContain("Unable to complete", page.Markup);
    }

    [Fact]
    public async Task ViewerPage_HidesMutationActions()
    {
        await using var host = await RulesTestHost.Create("DOMAIN\\rules-viewer");
        using var context = Context(host, false);
        var page = context.Render<CoveragePrograms>();
        page.WaitForAssertion(() => Assert.Contains("No programs match", page.Markup));
        Assert.DoesNotContain("Create Program", page.Markup);
    }

    [Fact]
    public async Task RuleTestPage_ShowsExactPassengerPipAndBiPreview()
    {
        await using var host = await RulesTestHost.Create();
        var program = await host.Service.SaveProgramAsync(RulesTestHost.ProgramInput(), Guid.NewGuid());
        await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, Models.ClaimsRules.FeatureType.PIP), Guid.NewGuid());
        await host.Service.SaveRuleAsync(RulesTestHost.RuleInput(program.CoverageProgramId, Models.ClaimsRules.FeatureType.BI), Guid.NewGuid());
        using var context = Context(host, true);
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/claims-rules/rule-test");
        var page = context.Render<RulePreview>();
        page.WaitForAssertion(() => Assert.Contains("NY_STANDARD_AUTO", page.Markup));
        page.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Coverage Program")).QuerySelector("select").Change(program.CoverageProgramId);
        page.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Injury")).QuerySelector("select").Change("true");
        page.FindAll("button").Single(b => b.TextContent == "Run Rule Test").Click();
        page.WaitForAssertion(() => Assert.True(page.Markup.Contains("PASS: exact output set matches."), page.Markup));
        Assert.Contains("PASSENGER_PIP", page.Markup);
        Assert.Contains("PASSENGER_BI", page.Markup);
        Assert.Equal(2, (await host.Service.RulesAsync()).Total);
        page.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Injury")).QuerySelector("select").Change("false");
        page.FindAll("button").Single(b => b.TextContent == "Run Rule Test").Click();
        page.WaitForAssertion(() => Assert.Contains("No matching expected features.", page.Markup));
        Assert.DoesNotContain("required injury/damage fact is Unknown", page.Markup);
        page.FindAll("label").Single(l => l.TextContent.Trim().StartsWith("Injury")).QuerySelector("select").Change("");
        page.FindAll("button").Single(b => b.TextContent == "Run Rule Test").Click();
        page.WaitForAssertion(() => Assert.Contains("required injury/damage fact is Unknown", page.Markup));
    }

    private static BunitContext Context(RulesTestHost host, bool admin)
    {
        var context = new BunitContext();
        context.Services.AddSingleton(host.Service);
        context.Services.AddSingleton(host.Resolver);
        var authorization = context.AddAuthorization();
        authorization.SetAuthorized(admin ? "DOMAIN\\rules-admin" : "DOMAIN\\rules-viewer");
        authorization.SetPolicies(admin ? [ClaimsRulesPolicies.View, ClaimsRulesPolicies.Administer] : [ClaimsRulesPolicies.View]);
        return context;
    }
}
