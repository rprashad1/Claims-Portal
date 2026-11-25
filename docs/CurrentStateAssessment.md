# Claims Portal - Current-State Assessment

## Assessment scope

This assessment describes the repository as it exists today. The application code and database mappings are treated as the primary evidence; existing design and feature documents provide context but are not taken as proof that a feature is operational. This is a code and documentation review, not a deployment, database, or runtime verification.

## 1. Purpose of the system

Claims Portal is an ASP.NET Core web application for recording and reviewing automobile insurance claims. Its central business process is First Notice of Loss (FNOL): collect incident, policy, insured, driver, injury, vehicle, claimant, and property-damage information; save an incomplete report as a draft; and convert a completed report into a numbered claim.

The application also contains claim-feature (sub-claim) administration, vendor/entity records, reserve and payment operations, a configurable workflow area, user administration data, and letter-generation screens and services. The stated product purpose in [SYSTEM_OVERVIEW.md](../SYSTEM_OVERVIEW.md) and [CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md](../CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md) broadly matches the application structure, but some of those documents describe capabilities more extensively than the current implementation.

## 2. Major modules

| Module | Current implementation |
|---|---|
| FNOL intake and search | Five-step interactive Blazor Server flow for loss details, policy/insured, driver/injury, third parties, and review/save. Draft and claim searches are backed by `IDatabaseClaimService`. See [FnolNew.razor](../Components/Pages/Fnol/FnolNew.razor), [FnolSearch.razor](../Components/Pages/Fnol/FnolSearch.razor), and [DatabaseClaimService.cs](../Services/DatabaseClaimService.cs). |
| Claim inquiry | Claim detail page with sub-claim, loss, insured/vehicle, driver/passenger, third-party, financial, log, communication, letters, and workflow sections. See [ClaimDetail.razor](../Components/Pages/Claim/ClaimDetail.razor). |
| Claim features and lifecycle | Feature creation, feature summary, close/reopen dialogs, status fields, reserves and recovery-related values. See [SubClaimsSummaryGrid.razor](../Components/Shared/SubClaimsSummaryGrid.razor), [CloseReopenFeatureModal.razor](../Components/Modals/CloseReopenFeatureModal.razor), and [DatabaseClaimService.cs](../Services/DatabaseClaimService.cs). |
| Vendor and party data | Database-backed Vendor Master and vendor search for parties such as hospitals, attorneys, authorities, repair shops, and other providers. A separate legacy `EntityMaster` and address model also remain. See [VendorMaster.razor](../Components/Pages/VendorMaster.razor), [DatabaseVendorService.cs](../Services/DatabaseVendorService.cs), and [VendorSearchService.cs](../Services/VendorSearchService.cs). |
| Financial operations | Payment entry and administration screens, reserve adjustment, payment reason/breakdown maintenance, and payment issue endpoint. See [PaymentModal.razor](../Components/Modals/PaymentModal.razor), [PaymentsAdmin.razor](../Components/Pages/Admin/PaymentsAdmin.razor), and [Program.cs](../Program.cs). |
| Workflow | Workflow template/version/step data, instances, step state, coverage decisions, a dashboard, and a rules service. The UI is under [Workflow/](../Components/Pages/Workflow/); its endpoints and service are in [Program.cs](../Program.cs) and [WorkflowService.cs](../Services/WorkflowService.cs). |
| Letters | Rule maintenance, queue and generated-file screens, PDF/form-related services and endpoints. Background queue processing is implemented in [LetterGenerationWorker.cs](../Services/LetterGenerationWorker.cs), but is not registered at startup in [Program.cs](../Program.cs). |
| User administration | User, role, assignment-group, supervisor, and authority-limit data plus user maintenance screens and endpoints. See [Users.razor](../Components/Pages/Admin/Users.razor), [User.cs](../Models/User.cs), and [Program.cs](../Program.cs). |

The root dashboard is not a database-backed claims dashboard: [Dashboard.razor](../Components/Pages/Dashboard.razor) injects `IClaimService` and `IAdjusterService`, which [Program.cs](../Program.cs) registers to mock implementations. By contrast, FNOL search and claim detail use database services.

## 3. Major workflows

### FNOL creation and conversion

1. A new FNOL number is allocated and an initial draft row is created.
2. The user completes the five wizard sections. Navigation is limited to previously visited steps, and the wizard saves drafts while progressing and when the user requests a save.
3. Draft data is mapped to the `FNOL` record and related rows for vehicles, claimants, witnesses, authorities, property damage, and sub-claims.
4. Review validates the submitted data and `SaveCompleteFnolAsync` assigns a claim number if one is not already present, changes the persisted FNOL status to open, and saves related data.
5. The user can open the created claim in the claim detail view.

These behaviors are implemented in [FnolNew.razor](../Components/Pages/Fnol/FnolNew.razor) and [DatabaseClaimService.cs](../Services/DatabaseClaimService.cs). A draft update clears and recreates its related child rows before saving them again; the operation is not presented as a change-by-change child-record history.

### Claim and feature handling

Users can search FNOLs and claims, view an individual claim, and manage its features. A feature records coverage, claimant, adjuster, limits and financial fields. The close/reopen UI captures a reason and remarks and supports reserve values when reopening. The source-level business-rule reference is [CLAIM_STATUS_BUSINESS_RULES.md](../CLAIM_STATUS_BUSINESS_RULES.md); differences between that description and the actual status handling are listed under technical debt and risks.

### Workflow handling

Workflow templates, versions and ordered steps can be maintained through the workflow editor and minimal JSON endpoints. An instance can be started for a claim and optional sub-claim; step states and coverage decisions can be updated, with the rules service recalculating statuses. Workflow instances are a separate process from the FNOL wizard: the code does not establish that every newly created claim automatically receives a workflow instance.

## 4. Financial capabilities

The data model separates Expense and Indemnity categories and includes feature-level reserve and paid fields, recovery and reimbursement values, deductible/offset, salvage reserve, and subrogation reserve. Payment persistence includes categories, reasons, breakdowns, payee snapshots, payment details, audit rows, reserve balances, and reserve history. Decimal financial fields are configured at precision 18,2 in [ClaimsPortalDbContext.cs](../Data/ClaimsPortalDbContext.cs).

Implemented payment-related behavior includes:

- Reserve adjustment by claim, feature, and category. The endpoint requires a nonzero adjustment and reason, does not permit a negative resulting reserve/available balance, records a `ReserveHistory` row, and updates the feature's Expense or Indemnity reserve display field when a feature is supplied.
- Payment creation with claim/feature, category, reason, service dates, invoice, payment method, check/bank information, payee and optional second-payee snapshots, 1099 flag, and optional detail lines.
- Server-side checks for payment method, field-check number, remarks, required body-shop parts/labor values, payee, and available reserve. A coverage-denied workflow decision blocks payment creation.
- A separate payment issue endpoint that changes a payment status to `Issued` and records reserve history and payment audit entries.
- Body-shop-specific parts, labor, and service amounts, plus payment reason and breakdown maintenance.

The current financial view is incomplete: [FinancialsPanel.razor](../Components/Shared/FinancialsPanel.razor) displays zero for per-feature paid amounts and defines total paid as a constant zero. Payment and reserve data exist in the database model, but that panel does not calculate its displayed paid totals from them. The feature grid's Loss Reserve, Expense Reserve, and Payment actions open dialogs; its Salvage, Subrogation, Litigation, Arbitration, and Negotiation actions remain placeholders in [SubClaimsSummaryGrid.razor](../Components/Shared/SubClaimsSummaryGrid.razor).

Payment voids, recovery transactions, and salvage transactions are not exposed as operational endpoints in [Program.cs](../Program.cs). Some related fields and statuses exist in the model and scripts, but those data structures alone do not establish end-to-end processing capability.

## 5. Claim lifecycle capabilities

- FNOL records support Draft (`D`), Open (`O`), and Closed (`C`) status values in the application flow. Draft creation and editing are supported; conversion assigns a claim number and marks the FNOL open.
- Sub-claims/features are created with open status, may be closed (`C`) or reopened (`O`) through the current database service methods, and carry close/reopen reason, actor, date, and reserve fields.
- Claim search, FNOL search, and claim detail are implemented.
- Workflow can track a separate set of textual states, coverage decisions, step completion, due dates, and a simple claim-health indicator.
- The legacy `Claim` domain model also contains `CIQ` and other textual status concepts, while persisted FNOL status is a character. The conversion and detail mapping do not retain all of those domain statuses.

The database contains `AuditLog` and `SubClaimAudits` structures, and workflow changes can create workflow audit rows. However, the current close/reopen service methods update feature fields without inserting a close/reopen row into `SubClaimAudits`. The documented close/reopen flow describes a fuller audit and parent-claim update than these methods currently perform.

## 6. Security model

The application configures interactive server-rendered Razor components, SQL Server access, antiforgery middleware, and production HTTPS redirection/HSTS. Development mode enables detailed Blazor circuit errors. No application authentication scheme, sign-in flow, authorization policy, route-level authorization attribute, or authorization middleware is configured in the inspected application code.

There is a user/role/group data model and a `PasswordHasher` that stores PBKDF2-derived hashes. User creation and password updates call the hasher, but no sign-in path or password verification call is present in the application. Role, group, supervisor, and per-user monetary limit values are stored as data; the payment and reserve endpoints do not use them to authorize callers or enforce those limits.

The minimal API endpoints, including user administration, payment, reserve, workflow, generated-letter listing, and queue operations, have no endpoint-level authorization requirement in [Program.cs](../Program.cs). Several operations also accept actor names such as `CreatedBy` or `PerformedBy` from request data or use fixed values such as `system_user`; these are not tied to an authenticated identity. Claim records can contain sensitive personal identifiers, dates of birth, addresses, contact details, and payment information. The code review did not establish field-level encryption or a deployed infrastructure security configuration.

## 7. Data architecture

The solution targets .NET 10 and uses ASP.NET Core with Blazor interactive server components, Entity Framework Core 10, and SQL Server. Startup configures `ClaimsPortalDbContext` from the `ClaimsConnection` connection-string name in [Program.cs](../Program.cs). EF Core mappings and many persistence entity classes reside together in [ClaimsPortalDbContext.cs](../Data/ClaimsPortalDbContext.cs).

The data model is FNOL-centered. `FNOL` stores incident and policy snapshot data; related tables include vehicles, sub-claims, claimants, witnesses, authorities, and property damage. `EntityMaster` and `AddressMaster` provide a reusable party/address pattern. Vendor Master and Vendor Address are separate tables and use distinct model classes. `LookupCodes` supplies several reference-data categories.

Additional persistence groups cover users/roles/assignment groups; payment categories, reasons, reserves, reserve history, payments and details/audit; workflow templates, instances and decisions/audit; and letter rules, form data, generated-document metadata and queue records. The UI/domain types in `Models/` and persistence types in `Data/ClaimsPortalDbContext.cs` are separate in several areas and require explicit mapping in services such as [PolicyMapper.cs](../Services/PolicyMapper.cs) and [DatabaseClaimService.cs](../Services/DatabaseClaimService.cs).

Database evolution is primarily represented by manually applied SQL files: numbered scripts in [Database/](../Database/), letter-related scripts in [sql/](../sql/), and workflow setup in [scripts/Workflow_AddTables.sql](../scripts/Workflow_AddTables.sql). The repository has one EF migration, [20260206_AddUserModule.cs](../Migrations/20260206_AddUserModule.cs), whose `Up` and `Down` methods are intentionally empty. Consequently, the EF migration history does not describe the complete schema evolution.

## 8. Existing testing framework

The test project is [ClaimsPortal.Tests.csproj](../Tests/ClaimsPortal.Tests/ClaimsPortal.Tests.csproj), targeting .NET 10 and referencing the web application. It includes xUnit, MSTest, EF Core InMemory, and Coverlet packages. The existing test methods use xUnit `[Fact]`; no MSTest test methods were found.

The repository has four xUnit facts across three test files:

- Draft policy-expiration persistence and creation of a reporter entity/address.
- Saving a vehicle and associating a claimant to a vehicle VIN.
- A third-party passenger-to-vehicle VIN hierarchy.

The file named `DatabaseClaimServiceIntegrationTests.cs` uses EF Core InMemory rather than a SQL Server instance. The current checked-in tests therefore exercise selected mapping and service behaviors, not a full database deployment, browser workflow, authorization behavior, or payment lifecycle.

## 9. Strengths of the application

- The FNOL workflow is explicit and supports draft persistence, review, conversion, search, and detailed claim inquiry.
- The domain captures a broad set of claims data, including multiple parties, vehicles, injuries, attorneys, witnesses, authorities, and property damage.
- The main persistence path is separated into services and uses asynchronous EF Core access; a DbContext factory is available for service calls requiring independently scoped contexts.
- Reusable party/address and vendor-search abstractions reduce duplication across intake screens.
- Financial and workflow concepts have distinct persistence records and audit/history data structures rather than being represented only in UI state.
- The UI is divided into pages, reusable sections, and purpose-specific modals. The solution also includes focused tests for several persistence mappings.
- The repository has extensive Markdown material covering the business vocabulary, wizard, data model, database scripts, and feature areas.

## 10. Technical debt and risks

1. **Authentication and authorization are not operational in the application code.** User and role records exist, but the absence of an authentication pipeline and endpoint authorization means those records do not currently form an access-control boundary. Administrative and financial endpoints are exposed without authorization checks.
2. **The service layer mixes database and mock implementations.** The home dashboard reads mock claim and adjuster services while core FNOL/claim screens use database services. This can make dashboard totals and claim activity differ from persisted database state.
3. **Payment reserve accounting has a duplicate-decrement risk.** Payment creation in [Program.cs](../Program.cs) reduces `Reserve.Available` by `dto.Amount` and records a payment history entry. The separate issue endpoint later reduces available reserve again by `CheckAmount` (or `Amount`). For the UI, `PaymentModal.razor` assigns `Amount` from `CheckAmount`, so the same payment amount can be applied at both stages. Payment creation also saves the payment, reserve, history, audit, and optional details across multiple saves without one explicit encompassing transaction.
4. **Reserve authority and transaction safeguards are partial.** Reserve adjustment explicitly has no authority-limit validation. User limit fields are not applied by the endpoint, and the visible payment logic does not provide the approval, policy-limit, concurrency, or pending-request controls described in [ClaimsPayment.md](../ClaimsPayment.md).
5. **Financial reporting is not wired to financial transactions.** The claim financial panel hardcodes paid values to zero, while the data model contains payment and reserve records. There is no operational payment void, recovery, or salvage workflow, despite related model/script fields and UI action labels.
6. **Lifecycle audit and status behavior diverge from the documentation.** Close/reopen service methods change sub-claim values but do not add `SubClaimAudits` records or recalculate the parent FNOL status. Separately, `WorkflowService` maps textual statuses to the first character of a `char` field: several distinct states such as `CoverageApproved` and `CoverageDenied` both become `C`, which is also the persisted closed code. The wizard's `CIQ` status is not represented by the persisted FNOL status mapping.
7. **Schema evolution is split across manual scripts and EF.** Numbered SQL scripts include repeated sequence prefixes (including 008, 010, 011, and 018), with additional schema scripts in two other locations. The sole EF migration is empty. Schema setup and the deployed database's actual state cannot be inferred reliably from the migration history alone.
8. **Letter processing is only partly connected at startup.** The complete-claim path enqueues a letter job and the worker implementation exists, but startup leaves `AddHostedService<LetterGenerationWorker>()` commented out. Some form-generation or upload endpoints are explicitly disabled, so the presence of letter screens, services, tables, and queue records does not mean all letter workflows run.
9. **Some data and audit identity fields are placeholders or caller-supplied.** Several flows use fixed usernames or caller-provided actor values, and `DatabaseVendorService` uses `"System"` as its current user. This weakens the attribution represented by the audit columns.
10. **Test coverage is narrow and provider-limited.** The four tests target a few persistence mappings with EF InMemory. They do not exercise SQL Server-specific behavior or the end-to-end financial, workflow, authorization, and letter paths.
11. **The Markdown set is large and overlapping.** The worktree contains more than 200 Markdown files, including output/dependency copies; the project-level documents include many feature completion certificates, quick references, and implementation summaries. Documents such as [SYSTEM_OVERVIEW.md](../SYSTEM_OVERVIEW.md), [DATABASE_SCHEMA_REVIEW.md](../Database/DATABASE_SCHEMA_REVIEW.md), [CLOSE_REOPEN_CLAIMS_MODULE.md](../CLOSE_REOPEN_CLAIMS_MODULE.md), and [CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md](../CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md) include completion, production-readiness, or security claims that are not established by the current code. Their content also differs from current persisted status and payment behavior, so they should be read as historical or intended design context rather than a definitive inventory of running capabilities.
