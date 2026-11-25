using ClaimsPortal.Components;
using ClaimsPortal.Services;
using Microsoft.EntityFrameworkCore;
using ClaimsPortal.Data;
using System.IO;
using ClaimsPortal.Models;
using ClaimsPortal.Models.Dto;
using ClaimsPortal.Utils;
using ClaimsPortal.Services.ClaimsRules;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Components.Authorization;

var builder = WebApplication.CreateBuilder(args);

// Ensure legacy code page encodings (e.g. windows-1252) are available when reading legacy Word-exported templates
System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
builder.Services.AddCascadingAuthenticationState();
builder.Services.Configure<ClaimsRulesAccessOptions>(builder.Configuration.GetSection("ClaimsRulesAccess"));
var rulesAccess = builder.Configuration.GetSection("ClaimsRulesAccess").Get<ClaimsRulesAccessOptions>() ?? new();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(ClaimsRulesPolicies.View, policy =>
        policy.RequireAssertion(context => ClaimsRulesPolicies.CanAccess(context.User, rulesAccess, false)));
    options.AddPolicy(ClaimsRulesPolicies.Administer, policy =>
        policy.RequireAssertion(context => ClaimsRulesPolicies.CanAccess(context.User, rulesAccess, true)));
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ClaimsRulesAccess>();
builder.Services.AddScoped<ClaimsRulesService>();
builder.Services.AddScoped<RuleResolutionService>();
builder.Services.AddDbContextFactory<ClaimsRulesDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("ClaimsConnection"),
        sql => sql.MigrationsHistoryTable("__ClaimsRulesMigrationsHistory")));

// Show detailed Blazor circuit errors in development to aid debugging
if (builder.Environment.IsDevelopment())
{
    builder.Services.Configure<Microsoft.AspNetCore.Components.Server.CircuitOptions>(opts =>
    {
        opts.DetailedErrors = true;
    });
}

// Register a DbContext factory for SQL Server (preferred for per-call contexts)
builder.Services.AddDbContextFactory<ClaimsPortalDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("ClaimsConnection")));

// Provide a scoped ClaimsPortalDbContext resolved from the factory so existing scoped
// constructor injections continue to work without creating a direct scoped options dependency
builder.Services.AddScoped(sp => sp.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<ClaimsPortalDbContext>>().CreateDbContext());

// Register Database Services (Real implementations)
builder.Services.AddScoped<DatabaseLookupService>();
builder.Services.AddScoped<IDatabasePolicyService, DatabasePolicyService>();
builder.Services.AddScoped<IDatabaseEntityService, DatabaseEntityService>();
builder.Services.AddScoped<IDatabaseClaimService, DatabaseClaimService>();
builder.Services.AddScoped<IPaymentWorkflowService, PaymentWorkflowService>();

// Register Vendor Services - Database Connected Implementations
builder.Services.AddScoped<IVendorService, DatabaseVendorService>();
builder.Services.AddScoped<IVendorSearchService, VendorSearchService>();

// Register Mock Services (for features not yet using database)
builder.Services.AddScoped<IPolicyService, MockPolicyService>();
builder.Services.AddScoped<IClaimService, MockClaimService>();
builder.Services.AddScoped<IAdjusterService, MockAdjusterService>();
builder.Services.AddScoped<ILookupService, MockLookupService>();

// Workflow service (rules engine)
builder.Services.AddScoped<WorkflowService>();

// Register Letter config store so components can read/write configured letter rules
builder.Services.AddSingleton<LetterConfigStore>();

// Register HttpClientFactory for components that need to make HTTP calls
builder.Services.AddHttpClient();

// Provide a default HttpClient for components with a BaseAddress set to the app's
// current base URI so components can call relative API endpoints like "/api/...".
builder.Services.AddScoped(sp =>
{
    var nav = sp.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
    return new System.Net.Http.HttpClient { BaseAddress = new Uri(nav.BaseUri) };
});

// Register letter service (used for generating PDFs and rendering templates)
builder.Services.AddScoped<LetterService>();

// Register background worker to process letter generation queue
// Temporarily disabled to avoid PlatformNotSupportedException noise during local debugging.
// To re-enable, restore the following line:
// builder.Services.AddHostedService<LetterGenerationWorker>();

// Letter generation services removed: PDF generation and inline editing disabled per request
// (LetterService, PdfFormService, ITextPdfFormService, LetterGenerationWorker unregistered)

// Register Address Service (using Mock for development, switch to GeocodioAddressService for production)
builder.Services.AddScoped<IAddressService, MockAddressService>();
// For production with Geocodio API:
// builder.Services.AddHttpClient<IAddressService, GeocodioAddressService>();

// Coordinator for shared hospital search modal callbacks
builder.Services.AddSingleton<HospitalSearchCoordinator>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Serve generated files folder for quick access in the UI
var generatedDir = Path.Combine(app.Environment.ContentRootPath, "GeneratedLetters");
Directory.CreateDirectory(generatedDir);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(generatedDir),
    RequestPath = "/generated"
});

// Minimal endpoint to receive client-side logs from the browser for debugging
app.MapPost("/api/clientlogs", async (HttpRequest req) =>
{
    try
    {
        using var reader = new StreamReader(req.Body);
        var body = await reader.ReadToEndAsync();
        var logsDir = Path.Combine(app.Environment.ContentRootPath, "logs");
        Directory.CreateDirectory(logsDir);
        var filePath = Path.Combine(logsDir, "clientlogs.txt");
        var entry = DateTime.UtcNow.ToString("o") + " " + body + Environment.NewLine;

        // Append robustly using FileStream with FileShare.ReadWrite to avoid crashes
        // when another process has the file open. Retry once on IOException.
        try
        {
            await using var fs = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var sw = new StreamWriter(fs) { AutoFlush = true };
            await sw.WriteAsync(entry);
        }
        catch (IOException)
        {
            // Retry once after small delay
            await Task.Delay(100);
            try
            {
                await using var fs2 = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var sw2 = new StreamWriter(fs2) { AutoFlush = true };
                await sw2.WriteAsync(entry);
            }
            catch (Exception ex2)
            {
                app.Logger.LogWarning(ex2, "Failed to write client log after retry");
            }
        }

        return Results.Ok();
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "ClientLogs error");
        return Results.StatusCode(500);
    }
});

// API: admin endpoints for letter generation queue
app.MapGet("/api/letterqueue", async (ClaimsPortalDbContext db) =>
{
    var items = await db.LetterGenQueue
        .OrderByDescending(q => q.CreatedAt)
        .Select(q => new {
            q.QueueId,
            q.ClaimNumber,
            q.SelectedRuleIds,
            q.Status,
            q.Tries,
            q.CreatedAt,
            q.LastAttemptAt,
            q.LastError
        }).ToListAsync();
    return Results.Ok(items);
});

app.MapPost("/api/letterqueue/{id:int}/requeue", async (int id, ClaimsPortalDbContext db) =>
{
    var q = await db.LetterGenQueue.FirstOrDefaultAsync(x => x.QueueId == id);
    if (q == null) return Results.NotFound();
    q.Status = "Pending";
    q.Tries = 0;
    q.LastError = null;
    q.LastAttemptAt = null;
    q.CreatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok();
});

// List generated letters (files in GeneratedLetters folder)
app.MapGet("/api/generated", (IWebHostEnvironment env) =>
{
    try
    {
        var dir = Path.Combine(env.ContentRootPath, "GeneratedLetters");
        if (!Directory.Exists(dir)) return Results.Ok(Array.Empty<object>());

        var files = Directory.GetFiles(dir)
            .Select(f => new {
                Name = Path.GetFileName(f),
                Url = "/generated/" + System.Net.WebUtility.UrlEncode(Path.GetFileName(f)),
                Size = new FileInfo(f).Length,
                Modified = File.GetLastWriteTimeUtc(f)
            })
            .OrderByDescending(f => f.Modified)
            .ToList();

        return Results.Ok(files);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Failed to list generated letters");
        return Results.StatusCode(500);
    }
});

// Payment module: lookups and create (basic reserve check)
app.MapGet("/api/payments/reasons", async (ClaimsPortalDbContext db) =>
{
    var reasons = await db.PaymentReasons
        .Where(r => r.IsActive)
        .Select(r => new { r.ReasonId, r.ReasonCode, r.ReasonName, r.CategoryId })
        .ToListAsync();
    return Results.Ok(reasons);
});

app.MapGet("/api/payments/breakdowns", async (int? reasonId, ClaimsPortalDbContext db) =>
{
    var q = db.PaymentBreakdowns.AsQueryable().Where(b => b.IsActive);
    if (reasonId.HasValue && reasonId.Value > 0) q = q.Where(b => b.ReasonId == reasonId.Value);
    var list = await q.Select(b => new { b.BreakdownId, b.ReasonId, b.BreakdownCode, b.BreakdownName }).ToListAsync();
    return Results.Ok(list);
});

app.MapGet("/api/payments/reserves", async (string claimNumber, long? subClaimId, int? categoryId, ClaimsPortalDbContext db) =>
{
    var q = db.Reserves.AsQueryable().Where(r => r.IsActive);
    if (!string.IsNullOrWhiteSpace(claimNumber)) q = q.Where(r => r.ClaimNumber == claimNumber);
    if (subClaimId.HasValue) q = q.Where(r => r.SubClaimId == subClaimId.Value);
    if (categoryId.HasValue) q = q.Where(r => r.CategoryId == categoryId.Value);

    var list = await q.Select(r => new { r.ReserveId, r.ClaimNumber, r.SubClaimId, r.CategoryId, r.Amount, r.Available }).ToListAsync();
    return Results.Ok(list);
});

// Reserve setup/adjustment: positive values increase, negative values decrease.
// Every adjustment creates a ReserveHistory transaction. No authority-limit validation (deferred).
app.MapPost("/api/reserves/adjust", async (ClaimsPortal.Models.Dto.ReserveAdjustDto dto, ClaimsPortalDbContext db) =>
{
    if (dto == null) return Results.BadRequest("Invalid payload");
    if (string.IsNullOrWhiteSpace(dto.Reason)) return Results.BadRequest("Reason is required");
    if (dto.AdjustmentAmount == 0) return Results.BadRequest("Adjustment amount cannot be zero");
    if (dto.CategoryId <= 0) return Results.BadRequest("Reserve category is required");

    await using var tx = await db.Database.BeginTransactionAsync();

    // Find or create the active reserve for this claim/feature/category
    var reserve = await db.Reserves
        .Where(r => r.IsActive && r.CategoryId == dto.CategoryId && r.ClaimNumber == dto.ClaimNumber && r.SubClaimId == dto.SubClaimId)
        .OrderByDescending(r => r.ReserveId)
        .FirstOrDefaultAsync();

    var isNew = reserve == null;
    if (isNew)
    {
        reserve = new ClaimsPortal.Data.Reserve
        {
            ClaimNumber = dto.ClaimNumber,
            SubClaimId = dto.SubClaimId,
            CategoryId = dto.CategoryId,
            Amount = 0,
            Available = 0,
            IsActive = true,
            CreatedBy = dto.CreatedBy,
            CreatedOn = DateTimeOffset.UtcNow
        };
        db.Reserves.Add(reserve);
    }

    var newAmount = reserve.Amount + dto.AdjustmentAmount;
    var newAvailable = reserve.Available + dto.AdjustmentAmount;
    if (newAmount < 0 || newAvailable < 0)
        return Results.BadRequest("Resulting reserve cannot be negative");

    reserve.Amount = newAmount;
    reserve.Available = newAvailable;

    await db.SaveChangesAsync(); // ensure ReserveId exists for history

    db.ReserveHistory.Add(new ClaimsPortal.Data.ReserveHistory
    {
        ReserveId = reserve.ReserveId,
        ChangeType = isNew ? "Setup" : (dto.AdjustmentAmount > 0 ? "Increase" : "Decrease"),
        Amount = dto.AdjustmentAmount,
        BalanceAfter = newAmount,
        Notes = dto.Reason,
        CreatedBy = dto.CreatedBy,
        CreatedOn = DateTimeOffset.UtcNow
    });

    // Keep SubClaim Expense/Indemnity reserve display fields in sync
    if (dto.SubClaimId.HasValue)
    {
        var sub = await db.SubClaims.FirstOrDefaultAsync(s => s.SubClaimId == dto.SubClaimId.Value);
        if (sub != null)
        {
            var category = await db.PaymentCategories.FirstOrDefaultAsync(c => c.CategoryId == dto.CategoryId);
            var isIndemnity = string.Equals(category?.CategoryCode, "INDEMNITY", StringComparison.OrdinalIgnoreCase);
            if (isIndemnity) sub.IndemnityReserve = newAmount;
            else sub.ExpenseReserve = newAmount;
        }
    }

    await db.SaveChangesAsync();
    await tx.CommitAsync();

    return Results.Ok(new { reserve.ReserveId, reserve.Amount, reserve.Available });
});

app.MapPost("/api/payments", async (
    ClaimsPortal.Models.Dto.CreatePaymentDto dto,
    ClaimsPortalDbContext db,
    IPaymentWorkflowService paymentWorkflow,
    CancellationToken cancellationToken) =>
{
    if (dto == null) return Results.BadRequest("Invalid payload");

    // Ensure ClaimNumber — derive from the selected feature when not supplied
    if (string.IsNullOrWhiteSpace(dto.ClaimNumber) && dto.SubClaimId.HasValue)
    {
        dto.ClaimNumber = await db.SubClaims
            .Where(s => s.SubClaimId == dto.SubClaimId.Value)
            .Select(s => s.ClaimNumber)
            .FirstOrDefaultAsync(cancellationToken);
    }
    if (string.IsNullOrWhiteSpace(dto.ClaimNumber))
        return Results.BadRequest("Claim number is required");

    // Validate payment method rules
    var method = dto.PaymentMethod?.Trim();
    if (string.IsNullOrWhiteSpace(method) || (method != "FieldCheck" && method != "Check" && method != "ACH"))
        return Results.BadRequest("Payment method is required (FieldCheck, Check, or ACH)");
    if (method == "FieldCheck" && string.IsNullOrWhiteSpace(dto.CheckNumber))
        return Results.BadRequest("Check number is required for field/manual check payments");
    if (string.IsNullOrWhiteSpace(dto.CheckDetails))
        return Results.BadRequest("Remarks are required");

    // Body shop requires separate Part and Labor amounts (NYDFS)
    if (dto.IsBodyShopPayment && (dto.PartsAmount == null || dto.LaborAmount == null))
        return Results.BadRequest("Body shop payments require both Part and Labor amounts");

    // Payee is always required; if a second payee is present a payee address is required
    if (string.IsNullOrWhiteSpace(dto.PayeeName))
        return Results.BadRequest("Payee is required");
    if (!string.IsNullOrWhiteSpace(dto.Payee2Name) && string.IsNullOrWhiteSpace(dto.PayeeAddress))
        return Results.BadRequest("Payee address is required when a second payee is specified");

    // Business rule: coverage approval must be completed before payment issuance (BR-002/BR-003)
    if (dto.SubClaimId.HasValue)
    {
        // find workflow instances for this subclaim with a denial
        var denied = await db.WorkflowInstances
            .Where(i => i.SubClaimId == dto.SubClaimId)
            .Join(db.CoverageDecisions, i => i.InstanceId, c => c.InstanceId, (i, c) => c)
            .Where(c => c.Decision == "Denied")
            .AnyAsync(cancellationToken);

        if (denied) return Results.BadRequest("Coverage denied for this subclaim - payment not allowed");
    }

    var result = await paymentWorkflow.CreateAsync(dto, method, cancellationToken);
    return result.Code switch
    {
        PaymentWorkflowResultCode.Success =>
            Results.Created($"/api/payments/{result.PaymentId}", new { result.PaymentId }),
        PaymentWorkflowResultCode.InvalidAmount => Results.BadRequest("Payment amount must be positive and match the check amount"),
        PaymentWorkflowResultCode.NoReserve => Results.Conflict("No reserve found for claim/feature/category"),
        PaymentWorkflowResultCode.InsufficientReserve => Results.Conflict("Insufficient reserve available"),
        _ => Results.Conflict("Payment could not be created")
    };
})
    .WithName("CreatePayment")
    .WithSummary("Create a pending payment without posting financial activity")
    .Produces(StatusCodes.Status201Created)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status409Conflict);

app.MapPost("/api/payments/{id:long}/approve", async (
    long id,
    ClaimsPortal.Models.Dto.PaymentTransitionDto dto,
    IPaymentWorkflowService paymentWorkflow,
    CancellationToken cancellationToken) =>
{
    var result = await paymentWorkflow.ApproveAsync(id, dto.CreatedBy, cancellationToken);
    return result.Code switch
    {
        PaymentWorkflowResultCode.Success => Results.Ok(new { result.PaymentId, Status = "Approved" }),
        PaymentWorkflowResultCode.NotFound => Results.NotFound(),
        _ => Results.Conflict("Only pending payments can be approved")
    };
})
    .WithName("ApprovePayment")
    .WithSummary("Approve a pending payment without financial impact")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status404NotFound)
    .Produces(StatusCodes.Status409Conflict);

// Get payment categories (for UI payment type selector)
app.MapGet("/api/payments/categories", async (ClaimsPortalDbContext db) =>
{
    // Exclude reimbursement which is not treated as a payment type in the UI
    var cats = await db.PaymentCategories
        .Where(c => c.CategoryCode != "REIMBURSE")
        .Select(c => new { c.CategoryId, c.CategoryCode, c.CategoryName })
        .ToListAsync();
    return Results.Ok(cats);
});

// List candidate parties for a claim (Insured, Claimants) for Payee/MailTo selection
app.MapGet("/api/claims/{claimNumber}/parties", async (string claimNumber, ClaimsPortalDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(claimNumber)) return Results.BadRequest();

    var parties = new List<object>();

    var fnol = await db.FNOLs.FirstOrDefaultAsync(f => f.ClaimNumber == claimNumber);
    if (fnol != null)
    {
        // Resolve insured's EntityMaster id via the policy (keeps row keys non-null for selection logic)
        var insuredEntityId = await db.Policies
            .Where(p => p.PolicyNumber == fnol.PolicyNumber && p.InsuredEntityId != null)
            .Select(p => p.InsuredEntityId)
            .FirstOrDefaultAsync();
        parties.Add(new {
            Type = "Insured",
            Name = fnol.InsuredName,
            Address = fnol.InsuredAddress,
            EntityId = insuredEntityId ?? (long?)null
        });
    }

    var claimants = await db.Claimants.Where(c => c.ClaimNumber == claimNumber).ToListAsync();
    var claimantEntityIds = claimants.Where(c => c.ClaimantEntityId.HasValue).Select(c => c.ClaimantEntityId!.Value).Distinct().ToList();
    var claimantEntities = await db.EntityMasters
        .Where(e => claimantEntityIds.Contains(e.EntityId))
        .Select(e => new { e.EntityId, Addresses = e.Addresses.Where(a => a.AddressType == 'M').Select(a => new { a.StreetAddress, a.Apt, a.City, a.State, a.ZipCode }).ToList() })
        .ToListAsync();
    foreach (var c in claimants)
    {
        var addr = claimantEntities.FirstOrDefault(e => e.EntityId == c.ClaimantEntityId)?.Addresses.FirstOrDefault();
        var addrStr = addr == null ? (string?)null : string.Join(", ", new[] { addr.StreetAddress, addr.Apt, addr.City, addr.State, addr.ZipCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
        parties.Add(new { Type = c.ClaimantType ?? "Claimant", Name = c.ClaimantName, Address = addrStr, EntityId = c.ClaimantEntityId });
    }

    // Include claimant attorneys (EntityMaster) when present
    var attorneyIds = claimants.Where(c => c.AttorneyEntityId.HasValue).Select(c => c.AttorneyEntityId!.Value).Distinct().ToList();
    if (attorneyIds.Any())
    {
        var attorneys = await db.EntityMasters
            .Where(e => attorneyIds.Contains(e.EntityId))
            .Select(e => new { e.EntityId, e.EntityName, Addresses = e.Addresses.Where(a => a.AddressType == 'M').Select(a => new { a.StreetAddress, a.Apt, a.City, a.State, a.ZipCode }).ToList() })
            .ToListAsync();
        foreach (var a in attorneys)
        {
            var addr = a.Addresses.FirstOrDefault();
            var addrStr = addr == null ? (string?)null : string.Join(", ", new[] { addr.StreetAddress, addr.Apt, addr.City, addr.State, addr.ZipCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
            parties.Add(new { Type = "Attorney", Name = a.EntityName, Address = addrStr, EntityId = (long?)a.EntityId });
        }
    }

    return Results.Ok(parties);
});

// List candidate parties for a sub-claim (fallback when UI only has SubClaimId)
app.MapGet("/api/subclaims/{id:long}/parties", async (long id, ClaimsPortalDbContext db) =>
{
    var sub = await db.SubClaims.FirstOrDefaultAsync(s => s.SubClaimId == id);
    if (sub == null) return Results.NotFound();
    var claimNumber = sub.ClaimNumber;
    if (string.IsNullOrWhiteSpace(claimNumber)) return Results.BadRequest();

    var parties = new List<object>();

    var fnol = await db.FNOLs.FirstOrDefaultAsync(f => f.ClaimNumber == claimNumber);
    if (fnol != null)
    {
        // Resolve insured's EntityMaster id via the policy (keeps row keys non-null for selection logic)
        var insuredEntityId = await db.Policies
            .Where(p => p.PolicyNumber == fnol.PolicyNumber && p.InsuredEntityId != null)
            .Select(p => p.InsuredEntityId)
            .FirstOrDefaultAsync();
        parties.Add(new {
            Type = "Insured",
            Name = fnol.InsuredName,
            Address = fnol.InsuredAddress,
            EntityId = insuredEntityId ?? (long?)null
        });
    }

    var claimants = await db.Claimants.Where(c => c.ClaimNumber == claimNumber).ToListAsync();
    var claimantEntityIds = claimants.Where(c => c.ClaimantEntityId.HasValue).Select(c => c.ClaimantEntityId!.Value).Distinct().ToList();
    var claimantEntities = await db.EntityMasters
        .Where(e => claimantEntityIds.Contains(e.EntityId))
        .Select(e => new { e.EntityId, Addresses = e.Addresses.Where(a => a.AddressType == 'M').Select(a => new { a.StreetAddress, a.Apt, a.City, a.State, a.ZipCode }).ToList() })
        .ToListAsync();
    foreach (var c in claimants)
    {
        var addr = claimantEntities.FirstOrDefault(e => e.EntityId == c.ClaimantEntityId)?.Addresses.FirstOrDefault();
        var addrStr = addr == null ? (string?)null : string.Join(", ", new[] { addr.StreetAddress, addr.Apt, addr.City, addr.State, addr.ZipCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
        parties.Add(new { Type = c.ClaimantType ?? "Claimant", Name = c.ClaimantName, Address = addrStr, EntityId = c.ClaimantEntityId });
    }

    // Include property owners from FNOL property damage if present
    var owners = await db.FnolPropertyDamages.Where(p => p.ClaimNumber == claimNumber && !string.IsNullOrEmpty(p.OwnerName)).ToListAsync();
    foreach (var o in owners)
    {
        parties.Add(new { Type = "PropertyOwner", Name = o.OwnerName, Address = o.OwnerAddress, EntityId = o.OwnerEntityId });
    }

    // Include claimant attorneys (EntityMaster) when present
    var attorneyIds2 = claimants.Where(c => c.AttorneyEntityId.HasValue).Select(c => c.AttorneyEntityId!.Value).Distinct().ToList();
    if (attorneyIds2.Any())
    {
        var attorneys2 = await db.EntityMasters
            .Where(e => attorneyIds2.Contains(e.EntityId))
            .Select(e => new { e.EntityId, e.EntityName, Addresses = e.Addresses.Where(a => a.AddressType == 'M').Select(a => new { a.StreetAddress, a.Apt, a.City, a.State, a.ZipCode }).ToList() })
            .ToListAsync();
        foreach (var a in attorneys2)
        {
            var addr = a.Addresses.FirstOrDefault();
            var addrStr = addr == null ? (string?)null : string.Join(", ", new[] { addr.StreetAddress, addr.Apt, addr.City, addr.State, addr.ZipCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
            parties.Add(new { Type = "Attorney", Name = a.EntityName, Address = addrStr, EntityId = (long?)a.EntityId });
        }
    }

    return Results.Ok(parties);
});

// Workflow engine: templates and instances (basic minimal endpoints)
app.MapGet("/api/workflow/templates", async (ClaimsPortalDbContext db) =>
{
    var list = await db.WorkflowTemplates
        .OrderBy(w => w.Name)
        .Select(w => new { w.TemplateId, w.Name, w.ClaimType, w.IsActive })
        .ToListAsync();
    return Results.Ok(list);
});

app.MapPost("/api/workflow/templates", async (WorkflowTemplate tpl, ClaimsPortalDbContext db) =>
{
    if (tpl == null) return Results.BadRequest();
    tpl.CreatedAt = DateTime.UtcNow;
    db.WorkflowTemplates.Add(tpl);
    await db.SaveChangesAsync();
    return Results.Created($"/api/workflow/templates/{tpl.TemplateId}", tpl);
});

app.MapPost("/api/workflow/versions", async (WorkflowVersion version, ClaimsPortalDbContext db) =>
{
    if (version == null) return Results.BadRequest();
    db.WorkflowVersions.Add(version);
    await db.SaveChangesAsync();
    return Results.Created($"/api/workflow/versions/{version.VersionId}", version);
});

app.MapPost("/api/workflow/steps", async (WorkflowStep step, ClaimsPortalDbContext db) =>
{
    if (step == null) return Results.BadRequest();
    db.WorkflowSteps.Add(step);
    await db.SaveChangesAsync();
    return Results.Created($"/api/workflow/steps/{step.StepId}", step);
});

// Coverage decision endpoint
app.MapPost("/api/workflow/coverage", async (long instanceId, string decision, string? reason, string performedBy, ClaimsPortalDbContext db, WorkflowService wf) =>
{
    if (string.IsNullOrWhiteSpace(decision)) return Results.BadRequest("decision required");
    var cd = new CoverageDecision { InstanceId = instanceId, Decision = decision, Reason = reason, PerformedBy = performedBy, PerformedAt = DateTime.UtcNow };
    db.CoverageDecisions.Add(cd);
    db.WorkflowAudits.Add(new WorkflowAudit { UserId = performedBy, Action = "CoverageDecision", Timestamp = DateTime.UtcNow, OldValue = null, NewValue = decision, Reason = reason });
    await db.SaveChangesAsync();

    // Recalculate subclaim status and parent claim
    var inst = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.InstanceId == instanceId);
    if (inst != null && inst.SubClaimId.HasValue)
    {
        await wf.RecalculateSubClaimStatus(inst.SubClaimId.Value);
        if (!string.IsNullOrEmpty(inst.ClaimNumber)) await wf.RecalculateClaimStatus(inst.ClaimNumber);
    }

    return Results.Ok(cd);
});

// Start a workflow instance for a claim/subclaim
// Accept a JSON body so the client can POST { versionId, claimNumber, subClaimId }
app.MapPost("/api/workflow/instances/start", async (HttpRequest req, ClaimsPortalDbContext db) =>
{
    var payload = await req.ReadFromJsonAsync<StartWorkflowRequest>();
    if (payload == null || string.IsNullOrWhiteSpace(payload.ClaimNumber)) return Results.BadRequest("claimNumber required");

    var inst = new WorkflowInstance { VersionId = payload.VersionId, ClaimNumber = payload.ClaimNumber, SubClaimId = payload.SubClaimId, Status = "InProgress", StartedAt = DateTime.UtcNow };
    db.WorkflowInstances.Add(inst);
    await db.SaveChangesAsync();

    // Create step instances for steps in the version
    var steps = await db.WorkflowSteps.Where(s => s.VersionId == payload.VersionId).OrderBy(s => s.StepOrder).ToListAsync();
    foreach (var s in steps)
    {
        db.WorkflowStepInstances.Add(new WorkflowStepInstance { InstanceId = inst.InstanceId, StepId = s.StepId, State = s.Required ? "NotStarted" : "NotStarted", DueAt = s.SlaDays.HasValue ? (DateTime?)DateTime.UtcNow.AddDays(s.SlaDays.Value) : null });
    }
    await db.SaveChangesAsync();

    return Results.Ok(new { inst.InstanceId });
});

// DTO for start request
// StartWorkflowRequest moved to Models/Dto/StartWorkflowRequest.cs

// Get workflow instances for a claim
app.MapGet("/api/workflow/instances/{claimNumber}", async (string claimNumber, ClaimsPortalDbContext db) =>
{
    var list = await db.WorkflowInstances.Where(i => i.ClaimNumber == claimNumber)
        .Select(i => new { i.InstanceId, i.VersionId, i.ClaimNumber, i.SubClaimId, i.Status, i.StartedAt, i.CompletedAt })
        .ToListAsync();
    return Results.Ok(list);
});

// Get step instances for a workflow instance (includes step metadata)
app.MapGet("/api/workflow/instances/{instanceId:long}/steps", async (long instanceId, ClaimsPortalDbContext db) =>
{
    var list = await db.WorkflowStepInstances
        .Where(si => si.InstanceId == instanceId)
        .Join(db.WorkflowSteps, si => si.StepId, s => s.StepId, (si, s) => new
        {
            si.StepInstanceId,
            si.InstanceId,
            si.StepId,
            s.Name,
            s.ResponsibleRole,
            s.Required,
            s.AutoComplete,
            si.State,
            si.AssignedTo,
            si.StartedAt,
            si.CompletedAt,
            si.DueAt
        })
        .OrderBy(x => x.StepId)
        .ToListAsync();

    return Results.Ok(list);
});

// Add a note to a step instance (stored as a WorkflowAudit record)
app.MapPost("/api/workflow/instances/{instanceId:long}/steps/{stepInstanceId:long}/notes", async (long instanceId, long stepInstanceId, NoteDto note, ClaimsPortalDbContext db) =>
{
    if (note == null || string.IsNullOrWhiteSpace(note.Text)) return Results.BadRequest("note required");
    var audit = new WorkflowAudit { UserId = note.PerformedBy ?? "user", Action = "StepNote", Timestamp = DateTime.UtcNow, OldValue = null, NewValue = note.Text, Reason = null };
    db.WorkflowAudits.Add(audit);
    await db.SaveChangesAsync();
    return Results.Ok(audit);
});

// NoteDto moved to Models/Dto/NoteDto.cs

// Update a step instance state
app.MapPost("/api/workflow/instances/{instanceId:long}/steps/{stepInstanceId:long}/update", async (long instanceId, long stepInstanceId, string newState, string? performedBy, ClaimsPortalDbContext db) =>
{
    var si = await db.WorkflowStepInstances.FirstOrDefaultAsync(s => s.StepInstanceId == stepInstanceId && s.InstanceId == instanceId);
    if (si == null) return Results.NotFound();
    var old = si.State;
    si.State = newState;
    if (newState == "InProgress") si.StartedAt = DateTime.UtcNow;
    if (newState == "Completed") si.CompletedAt = DateTime.UtcNow;
    db.WorkflowAudits.Add(new WorkflowAudit { UserId = performedBy ?? "system", Action = "UpdateStep", Timestamp = DateTime.UtcNow, OldValue = old, NewValue = newState, Reason = null });
    await db.SaveChangesAsync();

    // trigger rules engine to recalc subclaim/claim status
    var inst = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.InstanceId == instanceId);
    if (inst != null && inst.SubClaimId.HasValue)
    {
        var wf = app.Services.GetService<WorkflowService>();
        if (wf != null)
        {
            await wf.RecalculateSubClaimStatus(inst.SubClaimId.Value);
            if (!string.IsNullOrEmpty(inst.ClaimNumber)) await wf.RecalculateClaimStatus(inst.ClaimNumber);
        }
    }

    return Results.Ok(si);
});

// TEMP: Delete a workflow instance and its dependent records (used for maintenance/testing)
app.MapDelete("/api/workflow/instances/{instanceId:long}", async (long instanceId, ClaimsPortalDbContext db) =>
{
    var inst = await db.WorkflowInstances.FirstOrDefaultAsync(i => i.InstanceId == instanceId);
    if (inst == null) return Results.NotFound();

    // delete dependent rows explicitly in correct order using raw SQL to avoid EF change-tracking ordering issues
    using var tx = await db.Database.BeginTransactionAsync();
    await db.Database.ExecuteSqlRawAsync("DELETE FROM WorkflowStepInstances WHERE InstanceId = {0}", instanceId);
    await db.Database.ExecuteSqlRawAsync("DELETE FROM CoverageDecisions WHERE InstanceId = {0}", instanceId);
    await db.Database.ExecuteSqlRawAsync("DELETE FROM WorkflowInstances WHERE InstanceId = {0}", instanceId);
    await tx.CommitAsync();

    return Results.Ok(new { deletedInstanceId = instanceId });
});

// Dashboard summary: basic operational metrics
app.MapGet("/api/workflow/dashboard", async (ClaimsPortalDbContext db) =>
{
    var byStatus = await db.WorkflowInstances.GroupBy(i => i.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync();
    var awaitingCoverage = await db.WorkflowStepInstances
        .Where(si => si.State == "NotStarted" || si.State == "Waiting")
        .Join(db.WorkflowSteps, si => si.StepId, s => s.StepId, (si, s) => new { si.StepInstanceId, s.Name, s.ResponsibleRole })
        .Where(x => x.Name.Contains("Coverage", StringComparison.OrdinalIgnoreCase))
        .ToListAsync();

    return Results.Ok(new { byStatus, awaitingCoverageCount = awaitingCoverage.Count });
});

// Temporary debug endpoint: list sub-claims for a claim (used to create per-subclaim workflows)
app.MapGet("/api/claims/{claimNumber}/subclaims", async (string claimNumber, ClaimsPortalDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(claimNumber)) return Results.BadRequest("claimNumber required");
    var subs = await db.SubClaims
        .Where(s => s.ClaimNumber == claimNumber)
        .Select(s => new { s.SubClaimId, s.FeatureNumber, s.ClaimNumber, SubClaimType = s.ClaimantType })
        .ToListAsync();
    return Results.Ok(subs);
});

// Temporary debug endpoint: list workflow versions with template info
app.MapGet("/api/workflow/versions", async (ClaimsPortalDbContext db) =>
{
    var list = await (from v in db.WorkflowVersions
                      join t in db.WorkflowTemplates on v.TemplateId equals t.TemplateId
                      select new { v.VersionId, v.VersionNumber, v.TemplateId, TemplateName = t.Name, ClaimType = t.ClaimType })
                     .ToListAsync();
    return Results.Ok(list);
});

// Vendor search endpoints (query Vendor Master via IVendorSearchService)
app.MapGet("/api/vendors/search", async (string? term, string? vendorType, IVendorSearchService vendorSearch) =>
{
    var list = await vendorSearch.SearchVendorsAsync(term ?? string.Empty, vendorType);
    return Results.Ok(list);
});

app.MapGet("/api/vendors/{id:long}", async (long id, IVendorSearchService vendorSearch) =>
{
    var v = await vendorSearch.GetVendorByIdAsync(id);
    if (v == null) return Results.NotFound();
    return Results.Ok(v);
});

// Issue an approved payment and post its single financial event atomically.
app.MapPost("/api/payments/{id:long}/issue", async (
    long id,
    ClaimsPortal.Models.Dto.PaymentTransitionDto dto,
    IPaymentWorkflowService paymentWorkflow,
    CancellationToken cancellationToken) =>
{
    var result = await paymentWorkflow.IssueAsync(id, dto.CreatedBy, cancellationToken);
    return result.Code switch
    {
        PaymentWorkflowResultCode.Success => Results.Ok(new { result.PaymentId, Status = "Issued" }),
        PaymentWorkflowResultCode.NotFound => Results.NotFound(),
        PaymentWorkflowResultCode.InvalidAmount => Results.BadRequest("Payment amount must be positive and match the check amount"),
        PaymentWorkflowResultCode.NoReserve => Results.Conflict("No reserve found for claim/feature/category"),
        PaymentWorkflowResultCode.InsufficientReserve => Results.Conflict("Insufficient outstanding reserve to issue payment"),
        PaymentWorkflowResultCode.DuplicatePosting => Results.Conflict("Payment issuance has already been posted"),
        _ => Results.Conflict("Only approved payments can be issued")
    };
})
    .WithName("IssuePayment")
    .WithSummary("Issue an approved payment and post one auditable financial event")
    .Produces(StatusCodes.Status200OK)
    .Produces(StatusCodes.Status400BadRequest)
    .Produces(StatusCodes.Status404NotFound)
    .Produces(StatusCodes.Status409Conflict);

// Admin CRUD for Payment Reasons
app.MapPost("/api/payments/reasons", async (ClaimsPortal.Models.Dto.PaymentReasonDto dto, ClaimsPortalDbContext db) =>
{
    if (dto == null) return Results.BadRequest();
    var entity = new ClaimsPortal.Data.PaymentReason
    {
        CategoryId = dto.CategoryId,
        ReasonCode = dto.ReasonCode,
        ReasonName = dto.ReasonName,
        CreatedOn = DateTimeOffset.UtcNow,
        IsActive = true
    };
    db.PaymentReasons.Add(entity);
    await db.SaveChangesAsync();
    return Results.Created($"/api/payments/reasons/{entity.ReasonId}", entity);
});

app.MapPut("/api/payments/reasons/{id:long}", async (long id, ClaimsPortal.Models.Dto.PaymentReasonDto dto, ClaimsPortalDbContext db) =>
{
    var r = await db.PaymentReasons.FirstOrDefaultAsync(x => x.ReasonId == id);
    if (r == null) return Results.NotFound();
    r.ReasonCode = dto.ReasonCode;
    r.ReasonName = dto.ReasonName;
    r.CategoryId = dto.CategoryId;
    r.CreatedOn = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(r);
});

app.MapDelete("/api/payments/reasons/{id:long}", async (long id, ClaimsPortalDbContext db) =>
{
    var r = await db.PaymentReasons.FirstOrDefaultAsync(x => x.ReasonId == id);
    if (r == null) return Results.NotFound();
    // Soft delete
    r.IsActive = false;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Admin CRUD for Payment Breakdowns
app.MapPost("/api/payments/breakdowns", async (ClaimsPortal.Models.Dto.PaymentBreakdownDto dto, ClaimsPortalDbContext db) =>
{
    if (dto == null) return Results.BadRequest();
    var entity = new ClaimsPortal.Data.PaymentBreakdown
    {
        ReasonId = dto.ReasonId,
        BreakdownCode = dto.BreakdownCode,
        BreakdownName = dto.BreakdownName,
        CreatedOn = DateTimeOffset.UtcNow,
        IsActive = true
    };
    db.PaymentBreakdowns.Add(entity);
    await db.SaveChangesAsync();
    return Results.Created($"/api/payments/breakdowns/{entity.BreakdownId}", entity);
});

app.MapPut("/api/payments/breakdowns/{id:long}", async (long id, ClaimsPortal.Models.Dto.PaymentBreakdownDto dto, ClaimsPortalDbContext db) =>
{
    var b = await db.PaymentBreakdowns.FirstOrDefaultAsync(x => x.BreakdownId == id);
    if (b == null) return Results.NotFound();
    b.BreakdownCode = dto.BreakdownCode;
    b.BreakdownName = dto.BreakdownName;
    b.ReasonId = dto.ReasonId;
    b.CreatedOn = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(b);
});

app.MapDelete("/api/payments/breakdowns/{id:long}", async (long id, ClaimsPortalDbContext db) =>
{
    var b = await db.PaymentBreakdowns.FirstOrDefaultAsync(x => x.BreakdownId == id);
    if (b == null) return Results.NotFound();
    b.IsActive = false;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// --- Letter form endpoints: extract fields, save/load form-data, flatten to final PDF ---

app.MapPost("/api/letters/fields", async (HttpRequest req, ClaimsPortal.Data.ClaimsPortalDbContext db, IWebHostEnvironment env) =>
{
    // Fields extraction disabled
    return Results.NotFound("Template field extraction has been disabled.");
});

app.MapPost("/api/letters/form/save", async (HttpRequest req, ClaimsPortal.Data.ClaimsPortalDbContext db) =>
{
    // Saving form data disabled
    return Results.NotFound("Form saving has been disabled.");
});

app.MapGet("/api/letters/form/load/{claimNumber}/{documentNumber}", async (string claimNumber, string documentNumber, ClaimsPortal.Data.ClaimsPortalDbContext db) =>
{
    // Loading saved form data disabled
    return Results.NotFound("Form load has been disabled.");
});

app.MapPost("/api/letters/form/flatten", async (HttpRequest req, ClaimsPortal.Data.ClaimsPortalDbContext db, IWebHostEnvironment env) =>
{
    // Editing/flattening disabled
    return Results.NotFound("Editing and PDF flattening functionality has been disabled.");
});

// Preview: render current placeholders to a temporary PDF for in-browser preview
app.MapPost("/api/letters/form/preview", async (HttpRequest req, IWebHostEnvironment env) =>
{
    // Preview generation disabled
    return Results.NotFound("Preview functionality has been disabled.");
});

// Render template output as HTML (substitute placeholders) for in-browser editing
app.MapPost("/api/letters/form/render", async (HttpRequest req, ClaimsPortal.Data.ClaimsPortalDbContext db, IWebHostEnvironment env) =>
{
    try
    {
        using var doc = await System.Text.Json.JsonDocument.ParseAsync(req.Body);
        var root = doc.RootElement;
        var templateName = root.TryGetProperty("templateName", out var t) ? t.GetString() ?? string.Empty : (root.TryGetProperty("TemplateName", out var t2) ? t2.GetString() ?? string.Empty : string.Empty);

        // Load template file
        var templatesDir = Path.Combine(env.ContentRootPath, "wwwroot", "templates");
        var templatePath = Path.Combine(templatesDir, templateName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(templateName) || !System.IO.File.Exists(templatePath))
        {
            return Results.BadRequest("Template not found");
        }

        var html = await System.IO.File.ReadAllTextAsync(templatePath, System.Text.Encoding.GetEncoding(1252));

        // Build placeholder dictionary: support explicit 'fields' object or fall back to small set from claimNumber
        var placeholders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("fields", out var fieldsEl) && fieldsEl.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (var p in fieldsEl.EnumerateObject())
            {
                placeholders[p.Name] = p.Value.GetString() ?? string.Empty;
            }
        }
        else if (root.TryGetProperty("claimNumber", out var claimEl))
        {
            var claimNumber = claimEl.GetString() ?? string.Empty;
            placeholders["ClaimNumber"] = claimNumber;
            // No DB lookup here - keep placeholder population minimal to avoid coupling to specific DbSet names.
        }

        // perform simple replacements (support formats used in templates)
        foreach (var kv in placeholders)
        {
            var val = kv.Value ?? string.Empty;
            html = html.Replace("{{" + kv.Key + "}}", val);
            html = html.Replace("{{ " + kv.Key + " }}", val);
            html = html.Replace("{" + kv.Key + "}", val);
            html = html.Replace("{ " + kv.Key + " }", val);
        }

        return Results.Content(html, "text/html");
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Render endpoint error");
        return Results.StatusCode(500);
    }
});

// GET helper for render removed: serving template HTML for inline edit disabled
app.MapGet("/api/letters/form/render/{*templateName}", () => Results.NotFound("GET render route disabled."));

// Save edited HTML for a claim/document (used as source for final flatten)
app.MapPost("/api/letters/form/saveHtml", async (HttpRequest req, ClaimsPortal.Data.ClaimsPortalDbContext db, IWebHostEnvironment env) =>
{
    try
    {
        using var reader = new StreamReader(req.Body);
        var bodyStr = await reader.ReadToEndAsync();
        app.Logger.LogInformation("saveHtml called. body length={len}", bodyStr?.Length ?? 0);
        using var doc = System.Text.Json.JsonDocument.Parse(bodyStr ?? "{}");
        var root = doc.RootElement;
        var claimNumber = root.TryGetProperty("claimNumber", out var c) ? c.GetString() ?? string.Empty : string.Empty;
        var documentNumber = root.TryGetProperty("documentNumber", out var d) ? d.GetString() ?? string.Empty : string.Empty;
        var templateName = root.TryGetProperty("templateName", out var t) ? t.GetString() ?? string.Empty : string.Empty;
        var html = root.TryGetProperty("html", out var h) ? h.GetString() ?? string.Empty : string.Empty;
        var ruleIdStr = root.TryGetProperty("ruleId", out var r) ? r.GetString() ?? string.Empty : string.Empty;

        // Find rule if provided
        long? ruleId = null;
        ClaimsPortal.Data.LetterGenAdminRule? rule = null;
        try
        {
            if (!string.IsNullOrEmpty(ruleIdStr) && long.TryParse(ruleIdStr, out var rid))
            {
                ruleId = rid;
                rule = await db.LetterGenAdminRules.FirstOrDefaultAsync(x => x.Id == rid);
            }
            else if (!string.IsNullOrEmpty(templateName))
            {
                rule = await db.LetterGenAdminRules.FirstOrDefaultAsync(x => x.TemplateFile == templateName || (x.DocumentName != null && (x.DocumentName + ".html") == templateName));
                if (rule != null) ruleId = rule.Id;
            }
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "Failed to lookup rule for saveHtml (ruleIdStr={ruleIdStr}, template={templateName})", ruleIdStr, templateName);
        }

        app.Logger.LogInformation("saveHtml payload: claim={claim}, document={docNum}, template={template}, ruleId={ruleId}, htmlLength={htmlLen}", claimNumber, documentNumber, templateName, ruleId, html?.Length ?? 0);

        var outDir = Path.Combine(env.ContentRootPath, "GeneratedLetters");
        if (rule != null && !string.IsNullOrWhiteSpace(rule.Location))
        {
            try { outDir = rule.Location; System.IO.Directory.CreateDirectory(outDir); } catch { outDir = Path.Combine(env.ContentRootPath, "GeneratedLetters"); }
        }
        else
        {
            System.IO.Directory.CreateDirectory(outDir);
        }

        var safeDocName = "ManualLetter";
        if (rule != null && !string.IsNullOrWhiteSpace(rule.DocumentName))
            safeDocName = string.Join("_", rule.DocumentName.Split(System.IO.Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Replace(' ', '_');
        else if (!string.IsNullOrWhiteSpace(templateName))
            safeDocName = System.IO.Path.GetFileNameWithoutExtension(templateName);

        // derive feature number from documentNumber if present (expecting format Claim_feature)
        var featureSuffix = "";
        int featureNumber = 0;
        if (!string.IsNullOrEmpty(documentNumber) && documentNumber.Contains("_"))
        {
            var parts = documentNumber.Split('_');
            if (int.TryParse(parts.Last(), out var fn))
            {
                featureNumber = fn;
                featureSuffix = $"_F{fn}";
            }
        }

        var filename = $"{safeDocName}_{claimNumber}{featureSuffix}_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf";
        var outPath = Path.Combine(outDir, filename);

        // Generate PDF from HTML
        var letterService = req.HttpContext.RequestServices.GetRequiredService<ClaimsPortal.Services.LetterService>();
        try
        {
            app.Logger.LogInformation("Generating PDF to {outPath}", outPath);
            await letterService.GeneratePdfFromHtmlAsync(html ?? string.Empty, outPath);
            app.Logger.LogInformation("PDF generation completed: {outPath}", outPath);
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "PDF generation failed for claim={claim}, outPath={outPath}", claimNumber, outPath);
            return Results.Problem(detail: "PDF generation failed: " + ex.Message, statusCode: 500);
        }

        // Persist metadata
        try
        {
            var fi = new System.IO.FileInfo(outPath);
            // compute sha256
            string? shaHex = null;
            try
            {
                using var stream = System.IO.File.OpenRead(outPath);
                using var sha256 = System.Security.Cryptography.SHA256.Create();
                var hash = sha256.ComputeHash(stream);
                shaHex = BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
            catch (Exception ex2)
            {
                app.Logger.LogWarning(ex2, "Failed to compute sha256 for file {outPath}", outPath);
            }

            // try to resolve SubClaimId by ClaimNumber + feature number if available
            long? resolvedSubClaimId = null;
            try
            {
                if (featureNumber > 0)
                {
                    var sub = await db.SubClaims.FirstOrDefaultAsync(s => s.ClaimNumber == claimNumber && s.FeatureNumber == featureNumber);
                    if (sub != null) resolvedSubClaimId = sub.SubClaimId;
                }
            }
            catch (Exception ex3)
            {
                app.Logger.LogWarning(ex3, "Failed to lookup SubClaim for claim={claim} feature={feature}", claimNumber, featureNumber);
            }

            var docRec = new ClaimsPortal.Data.LetterGenGeneratedDocument
            {
                Id = Guid.NewGuid(),
                RuleId = ruleId,
                ClaimNumber = claimNumber,
                SubClaimId = resolvedSubClaimId,
                SubClaimFeatureNumber = featureNumber == 0 ? null : (int?)featureNumber,
                DocumentNumber = documentNumber,
                FileName = filename,
                StorageProvider = "filesystem",
                StoragePath = outPath,
                Content = null,
                ContentType = "application/pdf",
                FileSize = fi.Exists ? fi.Length : (long?)null,
                Sha256Hash = shaHex,
                MailTo = rule?.MailTo,
                CreatedBy = null,
                CreatedAt = DateTimeOffset.UtcNow,
                GenerationType = "manual"
            };
            db.LetterGenGeneratedDocuments.Add(docRec);
            await db.SaveChangesAsync();
            app.Logger.LogInformation("Saved LetterGenGeneratedDocument id={id} file={file}", docRec.Id, docRec.StoragePath);
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "Failed to save letter metadata for claim={claim}, file={file}", claimNumber, outPath);
        }

        // copy to generated folder served by UI
        try
        {
            var generatedDir = Path.Combine(env.ContentRootPath, "GeneratedLetters");
            System.IO.Directory.CreateDirectory(generatedDir);
            var copyTo = Path.Combine(generatedDir, filename);
            try { System.IO.File.Copy(outPath, copyTo, overwrite: true); } catch { }
        }
        catch { }

        var webUrl = $"/generated/{Uri.EscapeDataString(filename)}";
        return Results.Json(new Dictionary<string, string> { ["url"] = webUrl });
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "saveHtml error");
        return Results.StatusCode(500);
    }
});

// Upload filled PDF: extract AcroForm values and persist them to LetterGen_FormData
app.MapPost("/api/letters/form/upload", async (HttpRequest req, ClaimsPortal.Data.ClaimsPortalDbContext db, IWebHostEnvironment env) =>
{
    // Upload/extract functionality disabled
    return Results.NotFound("Upload and field extraction has been disabled.");
});

// --- Admin: User management endpoints (create user, list roles/groups) ---
app.MapGet("/api/admin/roles", async (ClaimsPortalDbContext db) =>
{
    var roles = await db.UserRoles
        .Select(r => new { r.RoleId, r.RoleName, r.Description })
        .ToListAsync();
    return Results.Ok(roles);
});

app.MapGet("/api/admin/groups", async (ClaimsPortalDbContext db) =>
{
    var groups = await db.AssignmentGroups
        .Select(g => new { g.GroupId, g.GroupCode, g.GroupName, g.Description })
        .ToListAsync();
    return Results.Ok(groups);
});

app.MapPost("/api/admin/users", async (ClaimsPortal.Models.Dto.CreateUserDto dto, ClaimsPortalDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(dto.Username) || string.IsNullOrWhiteSpace(dto.Password))
        return Results.BadRequest("Username and password are required.");

    // check uniqueness
    var exists = await db.Users.AnyAsync(u => u.Username == dto.Username);
    if (exists) return Results.Conflict("Username already exists");

    var hash = PasswordHasher.Hash(dto.Password);

    var user = new ClaimsPortal.Models.User
    {
        Username = dto.Username,
        PasswordHash = hash,
        FullName = dto.FullName,
        Email = dto.Email,
        Telephone = dto.Telephone,
        Extension = dto.Extension,
        Status = dto.Status ?? "Active",
        StartDate = dto.StartDate,
        EndDate = dto.EndDate,
        AssignmentGroupId = dto.AssignmentGroupId,
        RoleId = dto.RoleId,
        SupervisorUserId = dto.SupervisorUserId,
        ExpenseReserve = dto.ExpenseReserve,
        IndemnityReserve = dto.IndemnityReserve,
        ExpensePayment = dto.ExpensePayment,
        IndemnityPayment = dto.IndemnityPayment,
        CreatedBy = dto.CreatedBy,
        CreatedOn = DateTime.UtcNow
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    return Results.Created($"/api/admin/users/{user.UserId}", new { user.UserId, user.Username });
});

// List users with optional search/status
app.MapGet("/api/admin/users", async (string? search, string? status, ClaimsPortalDbContext db) =>
{
    var q = db.Users.AsQueryable();
    if (!string.IsNullOrWhiteSpace(search))
    {
        q = q.Where(u => u.Username.Contains(search) || (u.FullName != null && u.FullName.Contains(search)) || (u.Email != null && u.Email.Contains(search)));
    }
    if (!string.IsNullOrWhiteSpace(status))
    {
        q = q.Where(u => u.Status == status);
    }

    var list = await q.OrderBy(u => u.Username)
        .Select(u => new {
            u.UserId,
            u.Username,
            u.FullName,
            u.Email,
            u.Telephone,
            u.Extension,
            u.Status,
            u.StartDate,
            u.EndDate,
            AssignmentGroup = u.AssignmentGroup != null ? new { u.AssignmentGroup.GroupId, u.AssignmentGroup.GroupName } : null,
            Role = u.Role != null ? new { u.Role.RoleId, u.Role.RoleName } : null,
            u.SupervisorUserId,
            u.ExpenseReserve,
            u.IndemnityReserve,
            u.ExpensePayment,
            u.IndemnityPayment
        }).ToListAsync();

    return Results.Ok(list);
});

// Get single user
app.MapGet("/api/admin/users/{id:long}", async (long id, ClaimsPortalDbContext db) =>
{
    var u = await db.Users
        .Include(x => x.AssignmentGroup)
        .Include(x => x.Role)
        .FirstOrDefaultAsync(x => x.UserId == id);
    if (u == null) return Results.NotFound();

    return Results.Ok(new {
        u.UserId,
        u.Username,
        u.FullName,
        u.Email,
        u.Telephone,
        u.Extension,
        u.Status,
        u.StartDate,
        u.EndDate,
        AssignmentGroup = u.AssignmentGroup != null ? new { u.AssignmentGroup.GroupId, u.AssignmentGroup.GroupName } : null,
        Role = u.Role != null ? new { u.Role.RoleId, u.Role.RoleName } : null,
        u.SupervisorUserId,
        u.ExpenseReserve,
        u.IndemnityReserve,
        u.ExpensePayment,
        u.IndemnityPayment,
        u.CreatedBy,
        u.CreatedOn
    });
});

// Update user
app.MapPut("/api/admin/users/{id:long}", async (long id, ClaimsPortal.Models.Dto.UpdateUserDto dto, ClaimsPortalDbContext db) =>
{
    var u = await db.Users.FirstOrDefaultAsync(x => x.UserId == id);
    if (u == null) return Results.NotFound();

    if (!string.IsNullOrWhiteSpace(dto.Password))
    {
        u.PasswordHash = PasswordHasher.Hash(dto.Password);
    }
    if (dto.FullName != null) u.FullName = dto.FullName;
    if (dto.Email != null) u.Email = dto.Email;
    if (dto.Telephone != null) u.Telephone = dto.Telephone;
    if (dto.Extension != null) u.Extension = dto.Extension;
    if (dto.Status != null) u.Status = dto.Status;
    if (dto.StartDate.HasValue) u.StartDate = dto.StartDate.Value;
    if (dto.EndDate.HasValue) u.EndDate = dto.EndDate;
    if (dto.AssignmentGroupId.HasValue) u.AssignmentGroupId = dto.AssignmentGroupId;
    if (dto.RoleId.HasValue) u.RoleId = dto.RoleId;
    if (dto.SupervisorUserId.HasValue) u.SupervisorUserId = dto.SupervisorUserId;
    if (dto.ExpenseReserve.HasValue) u.ExpenseReserve = dto.ExpenseReserve;
    if (dto.IndemnityReserve.HasValue) u.IndemnityReserve = dto.IndemnityReserve;
    if (dto.ExpensePayment.HasValue) u.ExpensePayment = dto.ExpensePayment;
    if (dto.IndemnityPayment.HasValue) u.IndemnityPayment = dto.IndemnityPayment;

    await db.SaveChangesAsync();
    return Results.Ok();
});

app.Run();