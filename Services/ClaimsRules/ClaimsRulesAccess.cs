using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace ClaimsPortal.Services.ClaimsRules;

public sealed class ClaimsRulesAccessOptions
{
    public string[] AdministratorAccounts { get; set; } = [];
    public string[] AdministratorGroups { get; set; } = [];
    public string[] ViewerAccounts { get; set; } = [];
    public string[] ViewerGroups { get; set; } = [];
}

public static class ClaimsRulesPolicies
{
    public const string View = "ClaimsRules.View";
    public const string Administer = "ClaimsRules.Administer";

    public static bool CanAccess(ClaimsPrincipal user, ClaimsRulesAccessOptions options, bool administer)
    {
        if (user.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(user.Identity.Name))
            return false;
        bool Listed(string[] accounts, string[] groups) =>
            accounts.Any(a => string.Equals(a, user.Identity.Name, StringComparison.OrdinalIgnoreCase))
            || groups.Any(user.IsInRole);
        return Listed(options.AdministratorAccounts, options.AdministratorGroups)
            || (!administer && Listed(options.ViewerAccounts, options.ViewerGroups));
    }
}

public sealed class ClaimsRulesAccess(
    AuthenticationStateProvider authentication,
    IAuthorizationService authorization)
{
    public async Task<string> RequireAsync(bool administer)
    {
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        var result = await authorization.AuthorizeAsync(user, administer ? ClaimsRulesPolicies.Administer : ClaimsRulesPolicies.View);
        if (!result.Succeeded)
            throw new UnauthorizedAccessException("Windows identity is not authorized for this Claims Rules operation.");
        return user.Identity!.Name!;
    }
}

public sealed class ClaimsRulesException(string message, Exception? innerException = null) : Exception(message, innerException);
