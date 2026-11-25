# Claims Rules Administration: Sprint 2A + 2B Implementation

## Delivered scope

Implemented November 25, 2026:

- Coverage Programs: Create, Edit, Expire, History, Search and Filter.
- Auto Feature Rules: Create, Edit, Expire, History, Search and Filter.
- Rule Test and Expected Features Preview using current versioned definitions.
- Windows/IIS identity, configured administrator/viewer access, transactional audit and concurrency protection.
- An additive SQL Server EF migration and unit, relational, SQL Server and interactive Blazor tests.

**No automatic feature creation is connected to FNOL.** No reserve templates, coverage amounts/enforcement, payment validation, month end or Voice AI are implemented. Existing claim/financial persistence is not modified by this delivery.

The implementation follows the explicitly approved refinement: four named business tables, immutable history, versioned current rules and evaluation only. It does **not** implement the earlier Sprint 2B plan's approved releases, durable claim exposures, policy verification, claim bindings or automatic save/apply. Those requirements remain future work, not completed backlog items.

## Schema and audit

[ClaimsRulesDbContext](../Data/ClaimsRulesDbContext.cs) owns only:

| Table | Purpose |
|---|---|
| CoverageProgram | Stable bigint identity/code, name/description, jurisdiction/use/TLC classification, five declared capabilities, effective interval, full audit and GUID concurrency token |
| CoverageProgramHistory | Immutable actor/time/reason, action, operation key/request hash and complete before/after snapshots |
| AutoFeatureRule | Stable bigint identity/code/program FK, party type, nullable injury/property/vehicle predicates, optional physical cause, feature type, priority, RuleVersion, IsActive, effective interval and full audit |
| AutoFeatureRuleHistory | Immutable mutation evidence and complete version snapshots |

Entity/input definitions are in [RulesModels.cs](../Models/ClaimsRules/RulesModels.cs). Separate EF migration history uses `__ClaimsRulesMigrationsHistory`; the existing claims context and its migration baseline are not repurposed.

SQL Server triggers generate the single history stream within each configuration write. EF generates equivalent transactional evidence only for non-SQL Server test contexts. SQL guards reject unaudited main writes, history insertion outside the audited writer, history overwrite and physical deletion. Code uniqueness reserves expired codes; FKs are restrictive.

Created attribution is immutable. Modified attribution uses the trusted Windows principal and server UTC clock. Every mutation needs a fresh reason, stable operation ID and, for existing rows, the loaded concurrency token. Identical request replay returns its original result without another history/version change; changed request/key reuse and stale writes fail explicitly.

RuleVersion starts at 1 and increments on Edit/Expire. Priority orders explanations; it never suppresses additive matching outputs. Programme identity/classification/start are immutable; metadata/capabilities are editable. Existing expiry cannot be cleared/extended or expired rows reactivated. Scheduled expiration changes status through time comparison, not a fabricated audit event.

Dates and date-entry labels are explicitly **UTC**, with inclusive start/exclusive expiration. Programme-local/DST date entry and historical approved loss-date releases are not implemented.

## Services and UI

[ClaimsRulesService](../Services/ClaimsRules/ClaimsRulesService.cs) supplies server validation, bounded queries/history, transactional mutations, replay and concurrency. Search pages default to 25 rows and cap at 100; programme selection is also searchable/paged.

The [read-only resolver](../Services/ClaimsRules/RuleResolutionService.cs) loads a consistent programme/rule view and evaluates one synthetic person/item context. It supports all required party/coverage combinations, including:

- Insured passenger / pedestrian / bicyclist injured: PIP + BI.
- Third-party driver or passenger injured: BI.
- Confirmed third-party vehicle or property-item damage: PD.
- Insured vehicle damage: Collision or Comprehensive, based on explicit cause and hypothetical applicable coverage presence.

No programme is inferred from a name/brand, and no unknown programme falls back to NY_STANDARD_AUTO. Unknown required facts produce review explanations; confirmed No does not. Duplicate outputs are deduplicated while preserving all matched rule IDs/versions. Physical damage cannot produce both expected coverages for one context.

`NY_STANDARD_AUTO`, `NY_TLC`, `UBER_TNC`, `BLACKCAR`, `LIVERY` and `NEMT` are available as create-form examples, **not automatically installed seeds or coverage grants**. Administrators create approved definitions explicitly. Programme capabilities support split/CSL, NY PIP, TLC APIP and OBEL declarations without monetary defaults. PIP compatibility and valid role/output/positive-flag combinations are enforced; unsupported output families remain unavailable.

Navigation: Administration -> Claims Rules:

| Route | Component |
|---|---|
| `/admin/claims-rules/coverage-programs` | [Coverage Programs](../Components/Pages/Admin/ClaimsRules/CoveragePrograms.razor) |
| `/admin/claims-rules/auto-feature-rules` | [Auto Feature Rules](../Components/Pages/Admin/ClaimsRules/AutoFeatureRules.razor) |
| `/admin/claims-rules/rule-test` | [Rule Test](../Components/Pages/Admin/ClaimsRules/RulePreview.razor), including exact expected-set comparison |
| `/admin/claims-rules/rule-preview` | Same component in preview mode |

These interactive-server pages call the authorized service directly; new REST endpoints and client-asserted audit actors are not introduced. Loading, empty, error, stale and review states are distinct. Every page labels its authenticated Windows actor; legacy mock user/header data is not its authorization source.

## Access and deployment configuration

[ClaimsRulesAccess](../Services/ClaimsRules/ClaimsRulesAccess.cs) enforces viewer/administrator policies on service operations, not just buttons. Administrators can view and mutate; viewers can read/history/test only. Empty allowlists deny access. Existing Users/Role records do not grant Claims Rules permissions.

Configure the following through approved application configuration (names below are placeholders, not installed accounts):

```json
{
  "ClaimsRulesAccess": {
    "AdministratorAccounts": [],
    "AdministratorGroups": ["DOMAIN\\ClaimsRulesAdministrators"],
    "ViewerAccounts": [],
    "ViewerGroups": ["DOMAIN\\ClaimsRulesViewers"]
  }
}
```

Use authenticated Windows accounts/security groups. Restart the application after allowlist changes and verify current group membership with fresh sessions. No sign-in form/password store or anonymous development bypass is provided.

For IIS deployment, enable Windows Authentication and install the appropriate .NET hosting support. Verify protected-route Negotiate challenges and authorized access with the configured accounts/groups. If anonymous access is retained for legacy routes, it must not grant access to Claims Rules; site-wide authentication changes require separate rollout approval. Kestrel/proxy SSO also requires the host's supported Negotiate configuration and connection handling.

The runtime SQL principal must not be a schema owner/db_owner or have ALTER/CONTROL rights that can disable audit guards. Grant SELECT on module tables, INSERT/UPDATE on the two current tables and no direct history DML or physical DELETE; trigger ownership chaining performs the history insert. Privileged DBA schema changes remain a deployment/governance boundary, not something application triggers can prevent.

## Migration and rollback

Migration: [20261125162237_AddClaimsRulesAdministration](../Migrations/ClaimsRules/20261125162237_AddClaimsRulesAdministration.cs), with [snapshot](../Migrations/ClaimsRules/ClaimsRulesDbContextModelSnapshot.cs).

Before deployment, inventory the approved target for existing name/schema conflicts and validate the application principal and backup plan. Runtime reuses `ConnectionStrings:ClaimsConnection`; the explicit deployment connection must target that approved database. The new context does not migrate at startup. No shared/existing database was migrated during this task.

The [design-time factory](../Data/ClaimsRulesDesignTimeFactory.cs) selects the provider/history contract **without a default database connection**. Offline scaffold/script/model-check operations do not need a database. Deployment requires an explicit approved connection; never accidentally run a migration against a design placeholder:

```powershell
dotnet ef migrations script --context ClaimsRulesDbContext --idempotent
dotnet ef database update --context ClaimsRulesDbContext --connection "$env:CLAIMSRULES_DEPLOY_CONNECTION"
```

Supply the deployment connection securely; do not commit credentials. All schema changes are confined to module tables, their constraints/audit guards and the separate EF history table. No automatic seed/import is run.

Rollback disables module access/mutations while retaining configuration/history. This migration deliberately rejects a destructive Down operation. Disposable test databases are separately created and removed by tests, not treated as production rollback.

## Validation results

**Final targeted run: 63 passed, 0 failed, 0 skipped.** Breakdown: 36 new module cases and 27 existing FNOL/wizard/identity regression cases.

- [Unit and SQLite relational tests](../Tests/ClaimsPortal.Tests/ClaimsRulesTests.cs): exact matrix outputs, all six programmes, additive deduplication, date/disabled/unknown behavior, physical cause/presence, account/group access, validation, replay, stale edits, immutable creation attribution, retained codes, versioning and rollback when history fails.
- [SQL Server test](../Tests/ClaimsPortal.Tests/ClaimsRulesSqlServerTests.cs): applies the actual migration in a fresh disposable LocalDB database; verifies audit/replay, duplicate rejection, current versions, unchanged preview data, stale writes and direct SQL no-delete/no-unaudited-write/no-history-overwrite/no-forged-history controls.
- [Interactive bUnit tests](../Tests/ClaimsPortal.Tests/ClaimsRulesUiTests.cs): loaded administration pages, audited programme creation through the form, viewer-only UI and exact passenger PIP + BI preview with Yes/No/Unknown transitions.
- Full web/test compilation passed as part of the run. EF reports no pending model changes; an offline idempotent migration script was generated.

The project uses VSTest with xUnit/MSTest packages. Reproduce module tests without SQL Server:

```powershell
dotnet test .\Tests\ClaimsPortal.Tests\ClaimsPortal.Tests.csproj --filter "FullyQualifiedName~ClaimsRules"
```

SQL Server tests are opt-in via `CLAIMSRULES_TEST_SQLSERVER` pointing only to an explicitly authorized disposable test instance. They create a fresh GUID-named database and clean up only that database. The final run used a newly created LocalDB instance; all task-created instances/databases and the temporary UI server were removed afterward.

Because an existing running application locked the ordinary build executable, validation used session-local `--artifacts-path` output and did not stop that application.

Live startup and the anonymous protected-route HTTP 401 challenge were verified. The integrated browser could not complete Windows SSO, so live authenticated browser click-through is **not claimed**; interactive component tests passed instead. IIS/real-account SSO acceptance remains a rollout gate.

Pre-existing nullable/async compiler warnings, test adapter package-resolution warnings and the existing EF/SqlClient `System.Security.Cryptography.Pkcs` advisory remain. Newly added authentication and SQLite dependencies were moved off the versions that initially reported advisories. Unrelated package/schema/source issues were not changed.

## Remaining scope

Automatic FNOL feature creation, durable exposure/claimant linkage, verified real-policy presence, immutable approved releases/bindings, reserve templates, monetary limits, payment validation and financial posting remain deferred. The original [Sprint 2B plan](AutoFeatureRulesImplementationPlan.md) and [tasks](../specs/002-claims-rules-administration/auto-feature-rules-tasks.md) describe that larger future delivery; this administration/test slice does not satisfy or enable those runtime gates.
