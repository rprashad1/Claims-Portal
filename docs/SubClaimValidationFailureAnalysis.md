# SubClaim Validation Failure Analysis

## Implementation status

The investigation below records the **pre-fix** working tree; its line references and read-only statements describe that investigation, not the subsequent implementation.

The fix now uses `Models.SubClaim.SubClaimId` exclusively for persistence: zero inserts, positive IDs must belong to the FNOL and be unique in the request, and negative IDs are rejected. `Id` is a UI-local selection/removal key and is neither interpreted nor overwritten as a database ID. Both validation and reconciliation follow this contract.

Existing SubClaims continue to update in place. Financial rows/references and existing feature identifiers are not recreated or remapped. Payment, reserve, close/reopen, workflow, and letter actions now pass explicit persisted IDs (including IDs above `int.MaxValue`) instead of UI-local keys.

The wizard collects feature models during Save Progress, restores them when steps are recreated, and replaces only the current step's feature group without duplicating the passenger subset or discarding the other group. Failed draft saves retain the current and maximum visited steps and show the existing error notification. Back navigation collects the current step without invoking a stale forward-validation handler.

Regression tests cover local counter/random IDs, local/database ID collisions, valid persisted edits, foreign/missing/negative/duplicate persisted IDs, long-ID reload/save, retained step identities, financial action payloads, and real component navigation handlers using an in-memory database. Existing identity/financial-reference tests remain in place. No database migration or live data repair is required by this fix.

### Implementation verification

The application and test project built successfully, and the targeted run passed **36 tests, with 0 failures and 0 skips**:

```powershell
dotnet test Tests\ClaimsPortal.Tests\ClaimsPortal.Tests.csproj --no-restore --filter "FullyQualifiedName~DatabaseClaimServiceTests|FullyQualifiedName~DatabaseClaimServiceIntegrationTests|FullyQualifiedName~FnolNewTests|FullyQualifiedName~PaymentWorkflowServiceTests" --nologo --verbosity minimal
```

Existing compiler, package-resolution, and package-vulnerability warnings remain outside this fix. The component tests exercise the real handlers without a browser renderer; database coverage uses EF Core InMemory, not a live SQL Server.

## Scope and evidence

Read-only source investigation of the current working tree, including existing uncommitted identity-preservation changes. No application code, tests, configuration, schema, or database data was changed. This report is the only file created.

The reported error is:

```text
SubClaim 1 does not belong to FNOL 306
```

Findings below are verified against source and the local identity-preservation diff. The application was not run and the database was not queried; the reported FNOL's actual rows and deployed binary were not independently inspected. Source links refer to the investigated working-tree line numbers.

## Root cause

**A UI-local feature identifier is being interpreted as a persisted database identity.**

The shared UI/domain model has two distinct properties: `int Id` and `long SubClaimId`, both defaulting to zero ([Claim.cs:251](../Models/Claim.cs#L251)). Existing UI creation code populates `Id` with a counter or random number. The identity-preservation service now treats a positive `Id` as a database ID whenever `SubClaimId` is not positive:

```csharp
var requestedId = subClaim.SubClaimId > 0 ? subClaim.SubClaimId : subClaim.Id;
```

This occurs in pre-save validation ([DatabaseClaimService.cs:522](../Services/DatabaseClaimService.cs#L522)) and again in persistence reconciliation ([DatabaseClaimService.cs:1545](../Services/DatabaseClaimService.cs#L1545)).

For the first newly created Driver & Injury feature, the actual state is:

| Point | `SubClaimId` | `Id` | `FeatureNumber` |
|---|---:|---:|---:|
| Modal constructs the new model | 0 | 0 | 0 |
| Modal prepares its creation callback | 0 | Random value from 10000 through 99998 | 0 |
| Driver page receives the callback | 0 | **1** | 1 |
| Service derives `requestedId` | Still 0 | Still 1 | 1 |

**The model's `SubClaimId` need not ever become 1.** The exception prints the derived `requestedId`, not `subClaim.SubClaimId` ([DatabaseClaimService.cs:532](../Services/DatabaseClaimService.cs#L532)). Therefore, the reported message does not establish that the request explicitly supplied `SubClaimId = 1`.

The service queries SubClaims belonging to FNOL 306 and cannot find derived identity 1 among them. This means either that ID does not exist or that it belongs elsewhere; the message alone cannot distinguish those cases. The new-feature insertion branch is never reached.

### Why this surfaced after identity preservation

The local diff adds `Models.SubClaim.SubClaimId`, pre-save identity validation, and ID-based reconciliation, replacing SubClaim deletion/recreation. The UI's pre-existing counter/random `Id` assignments remain unchanged.

Previously, creating a database SubClaim for each submitted model did not require interpreting its UI `Id`. The new fallback gives the old UI-local values a new, incompatible database meaning. The ownership check is necessary; the **identity supplied to that check** is wrong.

The earlier [identity-preservation design](./SubClaimIdentityPreservation.md) describes the prior delete/recreate implementation and a proposed design. It is not an exact description of the current modified service.

## Driver & Injury -> Save Draft -> DatabaseClaimService

1. **Open FNOL.** The parent initializes `CurrentClaim = new()`, whose SubClaims list is empty ([FnolNew.razor:150](../Components/Pages/Fnol/FnolNew.razor#L150), [Claim.cs:294](../Models/Claim.cs#L294)). `SaveInitialDraft` calls the header-only `SaveFnolAsDraftAsync`; no feature identity is validated in that call ([FnolNew.razor:187](../Components/Pages/Fnol/FnolNew.razor#L187)). Early detail saves also succeed while the feature collection is empty.
2. **Enter driver and injury data.** `SaveDriverAndCreateFeature` opens the feature modal with claimant name and claim type, not a persisted feature ID ([FnolStep3_DriverAndInjury.razor:800](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L800)). The modal's new model has `SubClaimId = 0` ([FeatureCreationModal.razor:238](../Components/Modals/FeatureCreationModal.razor#L238)).
3. **Create feature locally.** The modal gives `Id` a random positive value and invokes `OnFeatureCreated` with the same model ([FeatureCreationModal.razor:271](../Components/Modals/FeatureCreationModal.razor#L271), [FeatureCreationModal.razor:289](../Components/Modals/FeatureCreationModal.razor#L289)).
4. **Driver callback overwrites `Id`.** `FeatureCounter` starts at zero ([FnolStep3_DriverAndInjury.razor:635](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L635)). The callback executes:

   ```csharp
   feature.Id = ++FeatureCounter;
   feature.FeatureNumber = FeatureCounter;
   DriverSubClaims.Add(feature);
   ```

   Thus the first feature has `Id = 1`, independently of any database allocation ([FnolStep3_DriverAndInjury.razor:836](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L836)).
5. **Navigate to Third Parties.** `GoToStep4` collects driver data, clears the aggregate's SubClaims list, and adds the child component's driver/passenger features. These are the existing model references, not ID-normalized copies ([FnolNew.razor:351](../Components/Pages/Fnol/FnolNew.razor#L351)).
6. **Save draft.** `SaveCurrentPageDraft` creates `FnolSaveRequest` with `ClaimData = CurrentClaim` and the FNOL number, then directly invokes `SaveFnolDraftWithDetailsAsync` ([FnolNew.razor:389](../Components/Pages/Fnol/FnolNew.razor#L389)). There is no HTTP serialization or intermediate mapper in this path.
7. **Validate.** The service resolves the FNOL and calls `ValidateSubClaimIdentityInputAsync` before mapping/saving the header or clearing related rows ([DatabaseClaimService.cs:258](../Services/DatabaseClaimService.cs#L258), [DatabaseClaimService.cs:275](../Services/DatabaseClaimService.cs#L275)). With `(SubClaimId, Id) = (0, 1)`, it derives `requestedId = 1`, enters the existing-entity branch, and throws if 1 is absent from that FNOL's persisted IDs ([DatabaseClaimService.cs:503](../Services/DatabaseClaimService.cs#L503)).
8. **Display generic error.** The parent catches the exception, writes its message to the console, and sets `"Error saving progress. Please try again."` ([FnolNew.razor:412](../Components/Pages/Fnol/FnolNew.razor#L412)). `GoToStep4` nevertheless advances to step 4 after the caught failure ([FnolNew.razor:368](../Components/Pages/Fnol/FnolNew.razor#L368)). This explains an error appearing while navigating to Third Parties; its originating feature is from Driver & Injury.

For this specific pre-validation failure, the failing detail-save call has not yet written its header or related entities. Earlier successful draft writes remain.

## Which layer supplies the identity?

| Layer | Actual type/location | Responsibility in the failure |
|---|---|---|
| UI model | `Models.SubClaim` ([Claim.cs:251](../Models/Claim.cs#L251)) | Carries both `Id` and `SubClaimId`. New model defaults are zero, not null or 1. |
| UI state / effective ViewModel | `DriverSubClaims`, `FeatureCounter`, and `OnFeatureCreated` in [FnolStep3_DriverAndInjury.razor:633](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L633) | Assigns local `Id = 1` for the first feature. No separate SubClaim ViewModel participates in this path. |
| Aggregate | `Claim.SubClaims` and `CurrentClaim` ([Claim.cs:294](../Models/Claim.cs#L294), [FnolNew.razor:362](../Components/Pages/Fnol/FnolNew.razor#L362)) | Receives the child models without translating identity. |
| Save DTO / request | `FnolSaveRequest.ClaimData` ([DatabaseClaimService.cs:18](../Services/DatabaseClaimService.cs#L18)) | Contains the same `Claim` object; there is no separate per-feature draft DTO. |
| Input interpretation | [DatabaseClaimService.cs:522](../Services/DatabaseClaimService.cs#L522) | Promotes local `Id` into `requestedId` when explicit `SubClaimId` is zero. This supplies the erroneous database identity. |
| Persistence mapping | [DatabaseClaimService.cs:1545](../Services/DatabaseClaimService.cs#L1545) | Repeats that interpretation to choose update versus insertion. |
| Database entity | `Data.SubClaim` ([ClaimsPortalDbContext.cs:546](../Data/ClaimsPortalDbContext.cs#L546)) | Has a `long SubClaimId` primary key; this entity is not constructed on the failing path. |
| Load mapping | [DatabaseClaimService.cs:2253](../Services/DatabaseClaimService.cs#L2253) | For existing rows, copies the database ID into both model properties. This is legitimate persisted identity, unlike local feature counters. |

## Inventory: every SubClaim model construction

The following inventory covers explicit and target-typed constructions found in application/test C# and Razor source. EF query materialization loads existing rows rather than defining another application initializer.

| Construction site | Initial identity and subsequent behavior |
|---|---|
| [FeatureCreationModal.razor:172](../Components/Modals/FeatureCreationModal.razor#L172), [FeatureCreationModal.razor:173](../Components/Modals/FeatureCreationModal.razor#L173) | Target-typed initial current/confirmation models: `Id = 0`, `SubClaimId = 0`. |
| [FeatureCreationModal.razor:232](../Components/Modals/FeatureCreationModal.razor#L232) | New blank confirmation model on open: both zero. |
| [FeatureCreationModal.razor:238](../Components/Modals/FeatureCreationModal.razor#L238) | New editable feature on open: both zero; modal later assigns a random `Id`. |
| [FeatureCreationModal.razor:275](../Components/Modals/FeatureCreationModal.razor#L275) | Confirmation-only copy: copies `Id`; does **not** copy `SubClaimId`, so it remains zero. Not the model submitted in the creation callback. |
| [FeatureCreationModal.razor:330](../Components/Modals/FeatureCreationModal.razor#L330) | Add-another/reset creates a fresh feature: both zero until the modal assigns random `Id`. |
| [SubClaimModal.razor:116](../Components/Modals/SubClaimModal.razor#L116) | Target-typed initial current model: both zero. |
| [SubClaimModal.razor:153](../Components/Modals/SubClaimModal.razor#L153) | Edit copy copies `Id` but omits `SubClaimId`; explicit persisted identity is lost. |
| [SubClaimModal.razor:171](../Components/Modals/SubClaimModal.razor#L171) | New feature: both zero; `OnSave` later assigns a random positive `Id`. |
| [ClaimService.cs:95](../Services/ClaimService.cs#L95) | Mock BI feature: explicit `Id = 1`, `SubClaimId = 0`. |
| [ClaimService.cs:114](../Services/ClaimService.cs#L114) | Mock PIP feature: explicit `Id = 2`, `SubClaimId = 0`. |
| [ClaimService.cs:132](../Services/ClaimService.cs#L132) | Mock PD feature: explicit `Id = 3`, `SubClaimId = 0`. |
| [ClaimService.cs:149](../Services/ClaimService.cs#L149) | Mock UM feature: explicit `Id = 4`, `SubClaimId = 0`. These mock initializers are not called by the traced FNOL draft flow. |
| [DatabaseClaimService.cs:1586](../Services/DatabaseClaimService.cs#L1586) | New **Data** entity: `SubClaimId` omitted, therefore initially zero; EF/database assigns its identity when saved. Only reached when the derived requested ID is nonpositive. |
| [DatabaseClaimService.cs:2253](../Services/DatabaseClaimService.cs#L2253) | Existing-row UI projection: `SubClaimId = s.SubClaimId`, `Id = (int)s.SubClaimId`; both copied from persisted identity, with narrowing for `Id`. |
| [DatabaseClaimServiceTests.cs:110](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L110) | New additional UI model: both identities omitted/zero. |
| [DatabaseClaimServiceTests.cs:181](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L181) | Target-typed model in save-request fixture: both identities omitted/zero. |
| [PaymentWorkflowServiceTests.cs:213](../Tests/ClaimsPortal.Tests/PaymentWorkflowServiceTests.cs#L213) | Data entity fixture: explicitly sets `SubClaimId = 12`. Test-only persisted reference, not a new FNOL UI feature. |

Neither SubClaim identity property is nullable. No new-feature constructor above initializes `SubClaimId` to null or 1. **The observed 1 is assigned to `Id` by a callback, not by a SubClaim constructor.**

## Inventory: identity assignments and generation

### SubClaim entity/model identity

| Site | Assignment or generation |
|---|---|
| [Claim.cs:253](../Models/Claim.cs#L253), [ClaimsPortalDbContext.cs:548](../Data/ClaimsPortalDbContext.cs#L548) | Model/entity auto-properties have no explicit initializer; default zero. |
| [FeatureCreationModal.razor:272](../Components/Modals/FeatureCreationModal.razor#L272) | Assigns random UI `Id` when zero. |
| [FeatureCreationModal.razor:277](../Components/Modals/FeatureCreationModal.razor#L277) | Copies UI `Id` to the confirmation model. |
| [SubClaimModal.razor:155](../Components/Modals/SubClaimModal.razor#L155) | Copies `Id` during edit, but omits explicit persisted `SubClaimId`. |
| [SubClaimModal.razor:216](../Components/Modals/SubClaimModal.razor#L216) | Assigns random UI `Id` when zero. |
| [FnolStep3_DriverAndInjury.razor:838](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L838) | Overwrites `Id` with incrementing counter: **direct source of 1**. |
| [ClaimService.cs:97](../Services/ClaimService.cs#L97), [ClaimService.cs:116](../Services/ClaimService.cs#L116), [ClaimService.cs:134](../Services/ClaimService.cs#L134), [ClaimService.cs:151](../Services/ClaimService.cs#L151) | Mock `Id = 1, 2, 3, 4`; explicit `SubClaimId` remains zero. |
| [DatabaseClaimService.cs:1656](../Services/DatabaseClaimService.cs#L1656) | After persistence, copies entity `SubClaimId` back to the submitted UI model. |
| [DatabaseClaimService.cs:1657](../Services/DatabaseClaimService.cs#L1657) | Sets model `Id` to the database identity if it fits `int`; otherwise zero. |
| [DatabaseClaimService.cs:2255](../Services/DatabaseClaimService.cs#L2255), [DatabaseClaimService.cs:2256](../Services/DatabaseClaimService.cs#L2256) | On load, casts persisted identity to `Id` and copies full identity to `SubClaimId`. |
| [PaymentWorkflowServiceTests.cs:215](../Tests/ClaimsPortal.Tests/PaymentWorkflowServiceTests.cs#L215) | Test entity identity explicitly set to 12. |
| [001_InitialSchema.sql:248](../Database/001_InitialSchema.sql#L248), [ClaimsPortalDbContext.cs:101](../Data/ClaimsPortalDbContext.cs#L101) | Schema declares `BIGINT PRIMARY KEY IDENTITY(1,1)`; EF maps the key. Identity seed 1 applies to the database table, **not each new FNOL or client model**. This is repository schema evidence, not deployed-schema verification. |

`CreateSubClaimAsync` adds a caller-supplied Data entity but does not assign its primary key ([DatabaseClaimService.cs:3002](../Services/DatabaseClaimService.cs#L3002)). No caller was found in the inspected source. `UpdateSubClaimAsync` likewise does not assign a new key.

The two `SubClaimId > 0 ? SubClaimId : Id` expressions are identity **derivations**, not assignments to the `SubClaimId` property. They are nevertheless the decisive sources of the invalid requested identity.

### Other objects carrying a property named SubClaimId

For completeness, these are foreign-key/payload copies, not new SubClaim identity generators:

| Assignment sites | Source |
|---|---|
| [DatabaseClaimService.cs:1636](../Services/DatabaseClaimService.cs#L1636), [DatabaseClaimService.cs:1643](../Services/DatabaseClaimService.cs#L1643) | Initial Reserve rows copy the newly persisted entity's `SubClaimId`. |
| [DatabaseClaimService.cs:1693](../Services/DatabaseClaimService.cs#L1693) | Auto-started workflow copies the persisted entity ID. |
| [DatabaseClaimService.cs:1970](../Services/DatabaseClaimService.cs#L1970) | Generated-document metadata uses positive model `Id`, otherwise null; its local source is [DatabaseClaimService.cs:1782](../Services/DatabaseClaimService.cs#L1782). |
| [Program.cs:271](../Program.cs#L271) | New Reserve copies `ReserveAdjustDto.SubClaimId`. |
| [Program.cs:603](../Program.cs#L603) | Workflow instance copies request payload `SubClaimId`. |
| [Program.cs:1075](../Program.cs#L1075) | Generated-document metadata copies a resolved database SubClaim ID, or null; resolution is at [Program.cs:1056](../Program.cs#L1056). |
| [WorkflowService.cs:85](../Services/WorkflowService.cs#L85) | Audit record copies the operation's `subClaimId` argument. |
| [PaymentWorkflowService.cs:53](../Services/PaymentWorkflowService.cs#L53) | Payment entity copies `CreatePaymentDto.SubClaimId`. |
| [ClaimDetail.razor:1488](../Components/Pages/Claim/ClaimDetail.razor#L1488) | Manual-document metadata copies selected model `Id`, or null. |
| [PaymentModal.razor:569](../Components/Modals/PaymentModal.razor#L569), [PaymentModal.razor:675](../Components/Modals/PaymentModal.razor#L675) | Component parameter -> payment UI model -> payment DTO. |
| [ReserveSetupModal.razor:136](../Components/Modals/ReserveSetupModal.razor#L136) | Component parameter -> reserve adjustment DTO. |
| [DatabaseClaimServiceTests.cs:200](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L200), [DatabaseClaimServiceTests.cs:209](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L209) | Reserve/Payment test fixtures copy the supplied persisted ID. |
| [PaymentWorkflowServiceTests.cs:153](../Tests/ClaimsPortal.Tests/PaymentWorkflowServiceTests.cs#L153), [PaymentWorkflowServiceTests.cs:208](../Tests/ClaimsPortal.Tests/PaymentWorkflowServiceTests.cs#L208), [PaymentWorkflowServiceTests.cs:237](../Tests/ClaimsPortal.Tests/PaymentWorkflowServiceTests.cs#L237) | Payment, Reserve, and DTO fixtures use constant 12. |

Razor parameter bindings also pass IDs into child components: [SubClaimsSummaryGrid.razor:246](../Components/Shared/SubClaimsSummaryGrid.razor#L246), [SubClaimsSummaryGrid.razor:249](../Components/Shared/SubClaimsSummaryGrid.razor#L249), [SubClaimFullView.razor:328](../Components/Shared/SubClaimFullView.razor#L328), [FinancialsPanel.razor:132](../Components/Shared/FinancialsPanel.razor#L132), and [ClaimDetail.razor:270](../Components/Pages/Claim/ClaimDetail.razor#L270). The financial components select model `Id` as their source ([SubClaimsSummaryGrid.razor:505](../Components/Shared/SubClaimsSummaryGrid.razor#L505), [SubClaimsSummaryGrid.razor:517](../Components/Shared/SubClaimsSummaryGrid.razor#L517), [SubClaimFullView.razor:615](../Components/Shared/SubClaimFullView.razor#L615), [FinancialsPanel.razor:115](../Components/Shared/FinancialsPanel.razor#L115)). These existing consumers matter if changing the meaning of `Id`; they do not participate in this draft failure.

Payment/workflow DTOs and related Data entities can carry nullable `SubClaimId` references, defaulting to null ([PaymentDtos.cs:11](../Models/Dto/PaymentDtos.cs#L11), [PaymentDtos.cs:67](../Models/Dto/PaymentDtos.cs#L67), [StartWorkflowRequest.cs:7](../Models/Dto/StartWorkflowRequest.cs#L7)). They are not the draft-save contract. Payment SQL procedures also copy their nullable `@SubClaimId` argument into Payments, not into a new SubClaim ([011_Create_PaymentModule.sql:266](../Database/011_Create_PaymentModule.sql#L266), [023_Payment_Issue_Ledger.sql:77](../Database/023_Payment_Issue_Ledger.sql#L77)).

## Affected files and closely coupled risks

### Direct cause

- [FnolStep3_DriverAndInjury.razor:836](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L836): supplies counter-valued `Id`.
- [DatabaseClaimService.cs:503](../Services/DatabaseClaimService.cs#L503), [DatabaseClaimService.cs:1538](../Services/DatabaseClaimService.cs#L1538): interprets local `Id` as persisted identity in both validation and save.
- [Claim.cs:251](../Models/Claim.cs#L251): shared model exposes ambiguous dual identities.
- [FnolNew.razor:351](../Components/Pages/Fnol/FnolNew.razor#L351): transports these feature models into the draft request and displays the failure.

### Other affected creation/round-trip paths

- [FeatureCreationModal.razor:271](../Components/Modals/FeatureCreationModal.razor#L271) and [FnolStep4_ThirdParties.razor:565](../Components/Pages/Fnol/FnolStep4_ThirdParties.razor#L565): Third Parties preserves the modal's random `Id`; its callback changes feature number, not identity. New third-party/property features therefore hit the same service problem, normally with a random number rather than 1.
- [SubClaimModal.razor:153](../Components/Modals/SubClaimModal.razor#L153): edit copying omits `SubClaimId`, leaving reliance on the ambiguous fallback. No caller for this modal was found in the inspected source; this is a latent path, not the demonstrated origin.
- [FnolNew.razor:103](../Components/Pages/Fnol/FnolNew.razor#L103) and [FnolNew.razor:112](../Components/Pages/Fnol/FnolNew.razor#L112): passes initial party data to steps 3/4 but not existing SubClaims. Both child lists start empty. Returning to/reloading the steps does not explicitly restore their persisted feature identities; `GoToStep4` clears/rebuilds the aggregate from child lists. Fixing only the first-save rejection will not establish reliable round-tripping.
- [FnolNew.razor:468](../Components/Pages/Fnol/FnolNew.razor#L468): step-3 Save Progress collects party/injury data but not the child feature collections. `GoToStep4` performs that feature transfer separately. Thus successful Save Progress before navigation is not proof that newly created features were saved.
- [DatabaseClaimService.cs:372](../Services/DatabaseClaimService.cs#L372): completed save/conversion runs the same pre-validation and is exposed to the same malformed identity contract.

If a local counter/random value happens to equal a genuine SubClaim ID already belonging to the current FNOL, the ownership check can pass and reconciliation can update the wrong feature. Silently accepting missing/foreign IDs as new, or simply removing ownership validation, is therefore unsafe.

## Recommended fix (not implemented)

### 1. Establish one authoritative persisted identity

Use the existing `long SubClaimId` as the sole persisted-identity field for draft save and conversion:

- Zero means not yet persisted under the current non-nullable contract; a positive value must be an actual database ID returned by persistence.
- Do not infer database identity from `Id`, `FeatureNumber`, claimant name, coverage, or list position.
- Keep ownership and duplicate-ID validation for explicit positive `SubClaimId` values.
- Apply this rule to **both** `ValidateSubClaimIdentityInputAsync` and `SaveRelatedEntitiesAsync`. Fixing pre-validation alone leaves the same failure in reconciliation.
- Remove/redefine the current conflicting-identity checks too: a UI-local `Id` need not equal a persisted `SubClaimId`. Leaving those checks unchanged would produce a different failure after a partial fix.
- Preserve existing rows and financial references; do not restore delete/recreate behavior.

If old callers genuinely require `Id`-only persisted requests, provide an explicit, bounded compatibility contract/adapter for those callers. Do not retain the unconditional fallback for new-feature models. The inspected load/save paths already populate explicit `SubClaimId`, so current in-process round-trips need not derive it from a local UI counter.

### 2. Keep local UI identity separate and preserve round-trips

- Retain local keys for unsaved-feature selection/removal, but do not use them as persistence keys. A distinct client key is clearer than overloading `Id`; simply making all local IDs zero would break existing remove-by-ID behavior.
- New features must retain `SubClaimId = 0` until inserted. Existing-feature edits must copy and retain `SubClaimId`.
- Pass the appropriate existing feature models into the wizard steps and preserve their identities across navigation/reload. Avoid losing existing features through a clear/rebuild from empty local collections.
- Continue returning generated IDs into the same models after successful saves ([DatabaseClaimService.cs:1653](../Services/DatabaseClaimService.cs#L1653)).
- Preserve existing completed-claim consumers that still use `Id`; moving those consumers to `long SubClaimId` should be explicit, not an accidental side effect. Do not globally redefine/remove `Id` without updating its dependent UI actions.

If duplicate prevention across lost responses/retries is required, use a stable client feature key with server-side idempotency as proposed in the [identity-preservation design](./SubClaimIdentityPreservation.md). This is separate from the immediate counter/fallback bug and should not be replaced with name/position matching.

### 3. Report save failure without advancing

Make the draft-save operation return a success result or propagate failure to the navigation handler, and advance only after a successful save. Preserve explicit logging/notification. This does not fix identity interpretation, but prevents the observed misleading navigation after a rejected save.

### 4. Add focused regression coverage during implementation

Existing service tests construct new features with **both identity fields omitted/zero** ([DatabaseClaimServiceTests.cs:173](../Tests/ClaimsPortal.Tests/DatabaseClaimServiceTests.cs#L173)). They verify service persistence with normalized fixtures, not the actual UI-generated identity shape.

Recommended cases:

1. First driver feature has local `Id = 1`, `SubClaimId = 0`: insertion succeeds with a generated persisted ID.
2. New third-party feature has a positive random local `Id`, `SubClaimId = 0`: insertion succeeds.
3. A new local ID collides with an existing persisted ID belonging to the same FNOL: insert a new feature, never update the existing row by local ID.
4. An explicit positive `SubClaimId` belonging to another FNOL, or repeated in one request, remains rejected without writes.
5. Repeated draft save and conversion preserve returned IDs and Payment/Reserve/ReserveHistory references.
6. Existing feature survives edit-copy, backward/forward navigation, and draft reload without losing its persisted identity or becoming a duplicate.
7. Save Progress includes the current feature collection, and a rejected save does not advance the wizard.

No tests/builds were run for this documentation-only investigation. The exact failing branch was established by tracing the actual modal callback, counter assignment, request object, validation expression, and exception interpolation. No live reproduction or database repair is claimed.
