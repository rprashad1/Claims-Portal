# Sprint 1 - Financial Integrity Code Impact Analysis

## Purpose and scope

This is a code-level impact analysis for initiative `001-claims-modernization-financials`, focused on Sprint 1 / D6: eliminate the payment reserve double-decrement and establish an atomic, idempotent issue posting. It is an implementation planning artifact only. No application code, schema, or migration is changed by this analysis.

Reviewed: [FinancialDefinitions.md](FinancialDefinitions.md), [FinancialImplementationGuide.md](FinancialImplementationGuide.md), [Sprint1-FinancialIntegrity.md](Sprint1-FinancialIntegrity.md), [spec.md](../specs/001-claims-modernization-financials/spec.md), [data-model.md](../specs/001-claims-modernization-financials/data-model.md), [tasks.md](../specs/001-claims-modernization-financials/tasks.md), along with the active payment/reserve endpoints, EF model, DTOs, SQL scripts, UI components, and claim persistence paths.

## Executive findings

1. **Payment/reserve logic is implemented directly in `Program.cs`; there is no dedicated payment, reserve, or financial service class.**
2. **The active POST `/api/payments` path creates a Pending payment, decreases `Reserves.Available` by `dto.Amount`, and writes a `Payment` ReserveHistory row.** The adjacent comment says not to decrement, but the code still does.
3. **POST `/api/payments/{id}/issue` decreases `Reserves.Available` again**, using `CheckAmount ?? Amount`, writes `PaymentIssued`, marks the payment Issued, and writes PaymentAudit. It does not decrease `Reserves.Amount` or update SubClaims paid/reserve fields.
4. Payment creation and issue do not share one lifecycle transaction. Creation also may seed a reserve and setup history in earlier saves, saves payment/audit, then saves details. Issue's tracked updates are sent in one `SaveChangesAsync`, but has no conditional update/idempotency key and is vulnerable to concurrent requests.
5. **No payment approval endpoint/UI, cancel/reject endpoint/UI, or void endpoint/UI was found.** Current create sets Pending; current issue accepts an unapproved payment unless other validation happens to reject it.
6. Reserve updates and SubClaims financial fields have multiple owners: payment/reserve endpoints, initial feature setup, close/reopen, full claim saves, and UI-local close handling. These paths can create divergence or orphaned financial references.
7. Financial summaries are not payment-ledger-driven. `FinancialsPanel` hardcodes TotalPaid to zero, while other screens sum persisted SubClaims fields that payment processing does not update. The SQL `v_SubClaimFinancials` view also relies on SubClaims summary columns and has a narrower formula than the proposed definition.
8. The payment-module SQL script contains a separate `sp_CreatePaymentIfReserveAvailable` procedure that also reduces Available and inserts a `PaymentReserved` row. No active application caller was found, but a deployed/manual caller could bypass an API-only fix.
9. Existing tests contain no matches for payment/reserve accounting or ReserveHistory; Sprint 1 will need focused service, SQL Server, and endpoint-level tests.

## Current flow trace

### Reserve adjustment

`ReserveSetupModal` reads reserve rows through GET `/api/payments/reserves` and posts an adjustment to `/api/reserves/adjust`. The handler starts a database transaction, finds or creates a reserve, adds the adjustment to both `Amount` and `Available`, writes a `ReserveHistory` row, copies the resulting amount into the SubClaims indemnity/expense field, and commits.

### Payment creation

`PaymentModal` posts `CreatePaymentDto` to POST `/api/payments`. The handler may lazily create a reserve row and `Setup` history from SubClaims and save them before checking coverage denial and available reserve. It then sets payment status to Pending, deducts `dto.Amount` from `Available`, adds a `Payment` history row, and adds a `PaymentAudit` with `PaymentId = null`. Payment plus audit are saved; payment details are saved in another call. No encompassing explicit transaction or request idempotency is present.

### Payment approval, issue, and void

No approval workflow was found. The issue endpoint directly accepts any payment not already Issued; it does not require Approved. It deducts `CheckAmount ?? Amount` from `Available`, inserts `PaymentIssued`, sets Issued, adds PaymentAudit, and calls `SaveChangesAsync`. No active UI caller for the issue endpoint was found. No void/cancel/reject processing path was found.

For D6, the target should be: Pending creation has no reserve/paid accounting movement; approval may create a non-accounting availability commitment; one approved issue operation creates exactly one `PaymentIssued` accounting row with paid positive and outstanding reserve change negative, atomically with status and projections. Lifecycle audit remains separately auditable.

## 1-5. File impact inventory

The following inventory distinguishes active writers, readers, UI models, and script-only paths. Each entry states its purpose, current behavior, and recommended implementation impact.

### Core API, persistence, and data contracts

| File | Purpose | Current behavior | Required modification |
|---|---|---|---|
| [Program.cs:249](../Program.cs#L249) | Hosts reserve/payment minimal APIs. | POST `/api/reserves/adjust` changes `Reserves.Amount` and `Available`, writes ReserveHistory, and copies a feature reserve amount to SubClaims within a transaction. POST `/api/payments` performs lazy reserve seeding, create-time Available deduction and history write; POST issue performs a second deduction and history write. The create-time comment is inconsistent with executable code. | Move balance and ledger mutations behind a shared financial posting/service boundary. Remove create-time reserve/history deduction. Make issue require Approved, use one canonical amount, update outstanding reserve once, release the approval commitment, and insert one combined `PaymentIssued` row with status, projection, and audit in one transaction. Add conditional state/concurrency and idempotency protection. Add explicit approval/cancel/reject/void handling if Sprint 1 implements the documented lifecycle. |
| [Program.cs:236](../Program.cs#L236) | Serves reserve data to dialogs. | GET `/api/payments/reserves` returns `Amount` and `Available`; reserve selection can return the latest or multiple rows. | Preserve the contract or version it deliberately. Ensure clients distinguish outstanding `Amount` from availability; validate uniqueness/selection semantics rather than relying on `OrderByDescending(ReserveId)` in callers. |
| [Program.cs:321](../Program.cs#L321) | Creates Payments and PaymentDetails. | Validates payment details and coverage, creates Pending, but mutates availability/history. PaymentAudit is written with null PaymentId; details are saved later. A lazily seeded reserve/setup row can persist before later validation fails. | Keep payment creation non-accounting. Persist Payment, details, and correlated audit atomically; write the generated PaymentId to PaymentAudit. Avoid partial lazy reserve/history writes; reserve baselines must use the defined seed/ledger path. Make retries safe. |
| [Program.cs:860](../Program.cs#L860) | Issues an existing payment. | Requires only that status is not already Issued, not that it is Approved. Uses `CheckAmount ?? Amount`, checks and decrements Available, writes `PaymentIssued`, sets status, adds audit, then saves once. No status concurrency token or unique event key is checked. | Accept an issue command rather than CreatePaymentDto; read amount from persisted approved payment and reject amount mismatch. In one transaction conditionally transition Approved→Issued, decrease `Reserves.Amount` once, release commitment/recompute Available, append exactly one ledger event, update any maintained SubClaims projection, and write correlated audit. Retry returns the prior outcome only when status and ledger event reconcile. |
| [Program.cs:219](../Program.cs#L219) | Payment reason and breakdown read/admin APIs. | GET reasons/breakdowns/categories support the entry modal; reason/breakdown CRUD is reference-data maintenance. | No direct D6 accounting change. Keep category/reason resolution consistent; do not treat the Reimbursement reason as proof of a recovery receipt. |
| [Data/ClaimsPortalDbContext.cs:20](../Data/ClaimsPortalDbContext.cs#L20) | EF Core mapping and entity definitions for SubClaims, Reserves, ReserveHistory, Payments, details, and audit. | Maps financial entities, decimal precision, and current fields. `ReserveHistory.ReserveId` is non-null and `ChangeType` is free text. EF Payment status defaults to Draft although API create uses Pending. SubClaims has reserve/paid/recovery/reimbursement fields but no persisted salvage total in the active EF class. | Later schema/model work must align entity mappings to the approved ledger extension, status set, idempotency/concurrency constraints, and typed payment references. Do not treat EF mapping as evidence of deployed schema. Keep this initiative’s schema/migration changes separate from this documentation-only analysis. |
| [Models/Dto/PaymentDtos.cs:5](../Models/Dto/PaymentDtos.cs#L5) | HTTP request contracts for create, details, and reserve adjustment. | `CreatePaymentDto` contains both Amount and CheckAmount and is reused by issue to supply CreatedBy; there is no dedicated approval/issue/void request contract or idempotency value. | Separate create and transition command contracts. Do not accept client-supplied issue amount as authoritative. Include stable request/idempotency identity and reason/actor metadata as required by the service contract. Keep reserve adjustment input separate from payment status commands. |
| [Services/DatabaseClaimService.cs:1542](../Services/DatabaseClaimService.cs#L1542) | Persists features and seeds initial reserve rows/history. | `SaveRelatedEntitiesAsync` creates reserve rows and `Setup` history for positive initial SubClaims reserves. Seeding is wrapped in a broad best-effort catch, so claim/feature persistence can succeed while reserve setup fails. | Route initial reserve setup through the shared posting operation or explicitly define it as a migration/baseline event. Do not silently report successful financial setup when seeding fails; preserve FNOL behavior while surfacing/reconciling reserve-seed failures. |
| [Services/DatabaseClaimService.cs:342](../Services/DatabaseClaimService.cs#L342) | Saves draft/completed claim aggregates and related rows. | Save paths call `ClearRelatedEntitiesAsync`, which removes all SubClaims, then recreate them and seed reserves. This can change `SubClaimId` for a claim that already has payments/reserves/history and risks orphaning or misattributing financial records. | Do not let a claim save silently replace financial identities. Before D6 cutover, establish and test a guard/preservation approach for already-financialized claims. Keep broad FNOL workflow redesign out of D6, but treat stable SubClaim identity as a deployment safety dependency. |
| [Services/DatabaseClaimService.cs:2956](../Services/DatabaseClaimService.cs#L2956) | Closes/reopens a feature and reads previous reserves. | Reopen writes new reserve values directly to SubClaims; it does not update Reserves or ReserveHistory. `UpdateSubClaimAsync` is a generic update method and no call site was found in the repository. | Route any reserve-changing reopen operation through approved ledger posting/projection logic before declaring SubClaims a derived summary. Do not make close/reopen a bypass for reserve history. Keep any generic update method from overwriting ledger-derived fields. |
| [Models/Claim.cs:251](../Models/Claim.cs#L251) | UI/domain `Claim` and `Models.SubClaim` representation. | Carries expense/indemnity reserves, paid, recovery, salvage reserve, and subrogation reserve fields. It is distinct from the EF `Data.SubClaim`; some displayed fields do not have corresponding persisted EF properties. | Change mapping/read DTOs when financial summary values become ledger-derived. Do not persist or calculate accounting totals from this UI model as an independent source. Preserve existing intake reserve capture behavior. |

### SQL scripts and database-backed report artifacts

| File | Purpose | Current behavior | Required modification |
|---|---|---|---|
| [Database/011_Create_PaymentModule.sql:242](../Database/011_Create_PaymentModule.sql#L242) | Historical/conditional payment, reserve, history, detail, and audit DDL plus a stored procedure. | Defines `sp_CreatePaymentIfReserveAvailable`; it inserts Pending, decrements Available, and inserts `PaymentReserved` history. No application caller was found, but a deployed SQL caller could continue the create-time deduction after the API is fixed. | Inventory whether the procedure exists/is called in each environment. Update or retire its accounting behavior alongside the API; ensure there is no alternate writer that reserves at Pending and then issues through the API. Preserve DDL evidence; do not apply changes without the migration plan. |
| [Database/011_Create_PaymentModule.sql:110](../Database/011_Create_PaymentModule.sql#L110) | Creates Reserves, ReserveHistory, Payments, PaymentDetails, and PaymentAudit. | Current DDL makes ReserveHistory.ReserveId required, uses free-text ChangeType, and has string payment status. | Align a later controlled schema change with the approved event model and transaction constraints; do not assume this conditional script is the deployed catalog. |
| [Database/021_Payment_Enhancements.sql](../Database/021_Payment_Enhancements.sql) | Adds payment method/body-shop/second-payee/payment amount fields. | Adds CheckAmount and other payment columns used by current UI/API. | No D6 change in this analysis; include in deployed-schema and Amount-vs-CheckAmount profiling before changing issue validation. |
| [Database/022_Payment_Cleanup.sql](../Database/022_Payment_Cleanup.sql) | Cleans payment category/reference and removes batch/file tables. | Reclassifies Reimbursement as a payment reason and drops PaymentBatches/PaymentFiles. | Confirm target schema history. Keep a negative/outgoing reimbursement payment distinct from an incoming recovery/reimbursement credit in accounting/report mapping. |
| [Database/001_InitialSchema.sql:247](../Database/001_InitialSchema.sql#L247) | Initial SubClaims schema and `v_SubClaimFinancials` view. | View uses SubClaims paid/reserve/recoveries fields and derives `NetLiability`; it omits the proposed reimbursement/subrogation/salvage category treatment. It is script-defined; deployment/use is unverified. | If deployed or consumed, replace/reconcile it with ledger-derived reporting and approved net-incurred formula. First verify existence and consumers; do not assume a script view is active. |

### UI pages and components

| File | Purpose | Current behavior | Required modification |
|---|---|---|---|
| [Components/Modals/PaymentModal.razor:621](../Components/Modals/PaymentModal.razor#L621) | Captures and submits a payment. | Posts to create only; sets `Model.Amount = Model.CheckAmount ?? 0`, and body-shop recalculation combines parts/labor/service/breakdown lines. It has no approval, issue, cancel, reject, or void workflow. | Keep create as Pending with no accounting movement. Show canonical amount and prevent undisclosed difference between Amount/CheckAmount. Add status actions only with explicit transition/API support; no UI action may bypass Approved. |
| [Components/Modals/ReserveSetupModal.razor:143](../Components/Modals/ReserveSetupModal.razor#L143) | Reads and adjusts a feature reserve. | Displays `Reserve.Amount`, posts `/api/reserves/adjust`, and refreshes on success. | Display outstanding and available as separate concepts if availability semantics change. Continue to route adjustments through the shared posting operation; surface service failures rather than allowing a local-only balance update. |
| [Components/Shared/FinancialsPanel.razor:7](../Components/Shared/FinancialsPanel.razor#L7) | Claim Financial Summary panel and payment entry action. | Reserves come from supplied SubClaims; paid cells show `$0.00` and `TotalPaid` is hardcoded to zero. Closing PaymentModal does not invoke a financial refresh callback. | Replace placeholders with authoritative ledger summary; display outstanding, available, net paid, recoveries, net incurred, and as-of date. Refresh after payment creation/status change and distinguish Pending/Approved from paid. |
| [Components/Shared/SubClaimsSummaryGrid.razor:171](../Components/Shared/SubClaimsSummaryGrid.razor#L171) | Claim feature grid with reserve/paid/recovery columns and actions. | Displays UI-model fields; opens payment/reserve dialogs. On close, it zeroes local reserve fields even though the close service does not post a reserve decrease. Payment modal close refreshes the claim. | Read financial columns from ledger-derived projections; ensure close does not visually imply a financial reserve release without a ledger event. Route payment actions through new transition behavior and refresh after results. |
| [Components/Shared/SubClaimFullView.razor:226](../Components/Shared/SubClaimFullView.razor#L226) | Feature detail grid and aggregate financial summary. | Sums SubClaims reserve/paid/recovery fields; offers reserve action but no payment lifecycle controls. Local close handling also zeroes reserve fields. | Use the same authoritative claim/feature summary source as FinancialsPanel; remove/replace optimistic reserve-zeroing unless a matching ledger event is committed. Add activity history/status only as part of the planned UI scope. |
| [Components/Shared/WorkingSubClaimsGrid.razor:35](../Components/Shared/WorkingSubClaimsGrid.razor#L35) | Displays working-feature reserve columns and reserve totals. | Totals the UI-model indemnity/expense reserve values; does not read the ledger or show paid/recovery. | No D6 endpoint change, but migrate to the shared reserve projection/query if it is an active financial display. Do not create a second reserve calculation. |
| [Components/Shared/SubClaimsSummarySection.razor:49](../Components/Shared/SubClaimsSummarySection.razor#L49) | Hosts the full feature view, summary grid, and working grid. | Passes claim/subclaim data to the shared components. | No independent calculation; preserve one shared financial data source and refresh path across hosted components. |
| [Components/Pages/Claim/ClaimDetail.razor:151](../Components/Pages/Claim/ClaimDetail.razor#L151) | Claim page hosting feature summary and financial tab. | Supplies claim-domain SubClaims to `SubClaimsSummaryGrid` and `FinancialsPanel`. | Update data loading/refresh to obtain ledger-backed summary values after payment transitions; keep nonfinancial claim tabs and FNOL/claim workflows unchanged. |
| [Components/Pages/Claim/SubClaimView.razor:64](../Components/Pages/Claim/SubClaimView.razor#L64) | Feature route hosting `SubClaimFullView`. | Loads claim details and passes the UI model to the full view. | Ensure the same authoritative financial projection/history is available here; do not calculate separate totals in the route. |
| [Components/Modals/CloseReopenFeatureModal.razor:402](../Components/Modals/CloseReopenFeatureModal.razor#L402) | Closes/reopens features and lets user choose reserve values on reopen. | Calls DatabaseClaimService; reopening updates only SubClaims reserve fields. | Avoid using the modal/service path to alter a reserve projection without a ledger posting. Any change must be coordinated with reserve posting; otherwise keep the existing lifecycle behavior out of the D6 change and flag it as an unresolved financial consistency dependency. |
| [Components/Modals/FeatureCreationModal.razor:47](../Components/Modals/FeatureCreationModal.razor#L47) | Captures initial loss/expense reserves in FNOL feature creation. | Stores initial values in the in-memory Models.SubClaim; DatabaseClaimService later seeds Data.Reserves and Setup history. | Preserve intake UX. Ensure initial reserve setup remains a single, visible baseline/ReserveSetup operation; do not add payment deductions to feature creation. |
| [Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor:586](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor#L586) | FNOL driver/injury page hosting feature creation. | Displays initial reserve values in the intake flow. | No D6 UI change; regression-test that capture and conversion remain unchanged. |
| [Components/Pages/Fnol/FnolStep4_ThirdParties.razor:285](../Components/Pages/Fnol/FnolStep4_ThirdParties.razor#L285) | FNOL third-party page hosting feature creation. | Displays initial reserve values in the intake flow. | No D6 UI change; regression-test that capture and conversion remain unchanged. |
| [Components/Pages/Fnol/FnolStep5_ReviewAndSave.razor:900](../Components/Pages/Fnol/FnolStep5_ReviewAndSave.razor#L900) | Reviews reserve values before FNOL/claim save. | Totals UI-model reserve fields. | No D6 reporting cutover here; keep FNOL review intact and ensure the saved initial amount is reconciled to its reserve baseline. |
| [Components/Modals/SubClaimModal.razor:140](../Components/Modals/SubClaimModal.razor#L140) | In-memory SubClaim create/edit modal. | Copies/edits reserve properties and invokes a callback; no direct persistence caller was found in the repository search. | Do not wire reserve edits into persistence without a ledger posting contract. No direct D6 modification if it remains unused. |
| [Components/Pages/Admin/PaymentsAdmin.razor:1](../Components/Pages/Admin/PaymentsAdmin.razor#L1) | Payment reference administration. | Lists/manages reasons and breakdowns; it is not a payment queue and has no issue/approval/void action. | No D6 change unless later repurposed; do not treat it as the missing payment lifecycle UI. |

### Supporting workflow/audit code

| File | Purpose | Current behavior | Required modification |
|---|---|---|---|
| [Services/WorkflowService.cs:77](../Services/WorkflowService.cs#L77) | Recalculates SubClaim workflow status and writes SubClaimAudits. | Updates workflow/feature status, not reserve or payment accounting. | No D6 financial change. Preserve workflow status behavior; do not use SubClaimAudits as the financial ledger. |
| [Database/011_CloseReopen_SubClaims_AuditTrail.sql](../Database/011_CloseReopen_SubClaims_AuditTrail.sql) | Defines close/reopen audit fields and SubClaimAudits. | Script includes previous/new reserve audit fields, but the payment/reserve paths do not write those records; WorkflowService writes status-recalculation audit entries. | No direct D6 change. Do not assume this table supplies complete reserve history. |
| [Models/Vendor/VendorPayment.cs](../Models/Vendor/VendorPayment.cs) | Vendor Master payment/contact details. | Used by Vendor records and vendor maintenance; it is not the claim `Payments` entity or payment processing route. | No D6 modification. Keep distinct from claim payment ledger and payee snapshots. |

## 6. APIs affected

The current routes are minimal APIs in [Program.cs](../Program.cs), not controller/service endpoints.

| API | Current behavior | D6 impact |
|---|---|---|
| `GET /api/payments/reserves` ([Program.cs:236](../Program.cs#L236)) | Returns reserve amount and availability. | Keep usable by payment/reserve UI; clarify Outstanding versus Available and enforce deterministic reserve scope. |
| `POST /api/reserves/adjust` ([Program.cs:249](../Program.cs#L249)) | Updates reserve amounts/history and SubClaims reserve fields. | Route through shared posting operation; preserve one adjustment event and transaction/concurrency guarantees. |
| `POST /api/payments` ([Program.cs:321](../Program.cs#L321)) | Creates Pending but currently decrements Available and writes `Payment` history. | Remove financial effect; create Payment/Details/Audit atomically and return idempotently if applicable. |
| `POST /api/payments/{id}/issue` ([Program.cs:860](../Program.cs#L860)) | Issues non-Issued payment, decrements Available, writes history/audit. | Require Approved; use persisted canonical amount; atomically update status, outstanding/available projections, one `PaymentIssued` row, and audit. |
| `GET /api/payments/categories`, `/reasons`, `/breakdowns` ([Program.cs:219](../Program.cs#L219), [Program.cs:511](../Program.cs#L511)) | Supplies payment category/reason/detail lookup data. | No direct D6 change; retain correct categories and distinguish outgoing reimbursement reason from incoming recovery credit. |
| Payment reason/breakdown POST/PUT/DELETE ([Program.cs:911](../Program.cs#L911), [Program.cs:927](../Program.cs#L927), [Program.cs:950](../Program.cs#L950), [Program.cs:966](../Program.cs#L966)) | Reference maintenance only. | No direct D6 change. |

No current endpoint was found for payment approval, cancellation, rejection, void, payment status/history query, or idempotency lookup. A future implementation needs explicit commands for the approved lifecycle (at minimum approve, cancel/reject, and void if in Sprint scope); do not silently overload create or issue to represent them. There is no API currently called by UI to issue a payment.

## 7. UI pages affected

### Direct Sprint 1 impact

- Claim Financial Summary on [ClaimDetail.razor](../Components/Pages/Claim/ClaimDetail.razor) via [FinancialsPanel.razor](../Components/Shared/FinancialsPanel.razor): paid is hardcoded zero; create modal has no refresh callback.
- Feature reserve/payment actions in [SubClaimsSummaryGrid.razor](../Components/Shared/SubClaimsSummaryGrid.razor), [ReserveSetupModal.razor](../Components/Modals/ReserveSetupModal.razor), and [PaymentModal.razor](../Components/Modals/PaymentModal.razor).
- Feature financial aggregation on [SubClaimFullView.razor](../Components/Shared/SubClaimFullView.razor), hosted by [SubClaimView.razor](../Components/Pages/Claim/SubClaimView.razor).
- Availability/status display must not imply that a Pending payment is paid or that reserve accounting changed at create.

### Indirect/report consumers

- [WorkingSubClaimsGrid.razor](../Components/Shared/WorkingSubClaimsGrid.razor) and [SubClaimsSummarySection.razor](../Components/Shared/SubClaimsSummarySection.razor) show reserve projections/aggregates.
- [CloseReopenFeatureModal.razor](../Components/Modals/CloseReopenFeatureModal.razor) can reset SubClaims reserve values through a service path that does not post ReserveHistory.
- FNOL reserve capture/review in [FeatureCreationModal.razor](../Components/Modals/FeatureCreationModal.razor), [FnolStep3_DriverAndInjury.razor](../Components/Pages/Fnol/FnolStep3_DriverAndInjury.razor), [FnolStep4_ThirdParties.razor](../Components/Pages/Fnol/FnolStep4_ThirdParties.razor), and [FnolStep5_ReviewAndSave.razor](../Components/Pages/Fnol/FnolStep5_ReviewAndSave.razor) must remain behaviorally unchanged; only the backend reserve baseline integration is in scope.
- [PaymentsAdmin.razor](../Components/Pages/Admin/PaymentsAdmin.razor) is lookup maintenance, not a payment processing page.

## 8. Reports affected

| Report/surface | Current behavior | Required modification |
|---|---|---|
| Claim Financial Summary ([FinancialsPanel.razor](../Components/Shared/FinancialsPanel.razor)) | Sums feature reserve fields; per-feature paid is zero and TotalPaid is a constant zero. | Read ledger-derived outstanding reserve, net paid, recovery categories, net incurred, currency, and as-of date. |
| Feature financial grid and cards ([SubClaimFullView.razor](../Components/Shared/SubClaimFullView.razor)) | Sums `SubClaims`/UI model fields for paid, reserve, recovery, offset; payment route does not update paid fields. | Use shared ledger-backed projection/query; avoid summing claim totals plus feature totals twice. |
| Feature grid ([SubClaimsSummaryGrid.razor](../Components/Shared/SubClaimsSummaryGrid.razor)) | Displays reserve/paid/recovery fields; local close callback sets reserve values to zero. | Display authoritative reserve projections and do not zero without a corresponding committed adjustment event. |
| Working feature reserve totals ([WorkingSubClaimsGrid.razor](../Components/Shared/WorkingSubClaimsGrid.razor)) | Totals model reserve values only. | Reuse the same projection source; do not introduce independent arithmetic. |
| SQL view `v_SubClaimFinancials` ([001_InitialSchema.sql](../Database/001_InitialSchema.sql)) | Derives totals from SubClaims fields and subtracts Recoveries only for NetLiability. Script presence does not establish deployed use. | Verify deployed usage; update later to include approved non-overlapping reimbursement/subrogation/salvage definitions and ledger as-of/date-range semantics. |

No dedicated financial report service, month-end report, payment listing, or ledger activity report was found. Reporting work is therefore new or must be added to the current page/service data path; it is not a matter of changing an existing ledger report.

## 9. Database tables affected

| Table/entity | Relationship to D6 | Required treatment |
|---|---|---|
| `Payments` | Source of payment identity, amount, status, and instrument details. | Make transition state authoritative; enforce one issue event per payment and one canonical accounting amount. |
| `PaymentDetails` | Optional payment breakdown lines. | Persist with payment creation in one transaction; do not let partial details represent a submitted payment. |
| `PaymentAudit` | Payment lifecycle/action audit. | Correlate create/approve/issue/void/cancel/reject entries to PaymentId; include in relevant transaction. Current create row has null PaymentId. |
| `Reserves` | Current amount and available projection by claim/feature/category. | Stop create-time deduction; define Amount as outstanding and Available as outstanding less approved commitments; issue decreases outstanding exactly once; concurrency-protect and reconcile. |
| `ReserveHistory` | Existing reserve change history; proposed primary financial ledger. | Insert one combined PaymentIssued row; retain immutable legacy rows; add typed references/amount components/idempotency through a later approved schema change. |
| `SubClaims` | Feature identity and existing reserve/paid/recovery summary fields. | Treat financial fields as projections, not a parallel transaction source. Payment endpoints currently do not update paid fields; avoid stale/conflicting updates from adjustment, close/reopen, or claim save. |
| `PaymentCategories` | Defines reserve/payment categories such as expense and indemnity. | Resolve the reserve category consistently between create, approve, and issue; no D6 history duplicated by a category change. |
| `PaymentReasons` | Includes payment reason configuration; cleanup script represents reimbursement as a payment reason. | Preserve distinction between an outgoing reimbursement/offset payment and an incoming recovery credit. |
| `PaymentBreakdowns` | Optional payment detail types. | No direct reserve accounting role; transactionally persist with PaymentDetails. |
| `FNOL` | Parent claim header for SubClaims. | No planned D6 accounting change; preserve claim/FNOL workflow and stable feature ownership. |

`SubClaimAudits` is not a substitute for ReserveHistory: current workflow writes status recalculation audit, not a complete reserve/payment ledger. `PaymentBatches` and `PaymentFiles` appear in the original payment SQL but are dropped by cleanup and are not active EF/application features. Party/vendor tables are payment-reference dependencies, not reserve-accounting tables; profile their IDs before any future FK redesign.

## 10. D6 implementation risks and controls

| Risk | Why it matters | Required control before/with implementation |
|---|---|---|
| Removing only the create decrement leaves issue changing Available but not outstanding Amount. | The target definition requires outstanding reserve to decrease once and paid to increase once; current code updates neither paid fields nor reserve Amount on issue. | Implement both ledger components and the matching projection update in one issue transaction; do not stop at deleting the create deduction. |
| Payment amount differs by path. | Create uses `dto.Amount`; issue uses `CheckAmount ?? Amount`; UI assigns Amount from CheckAmount but direct clients/data may differ. | Finance approves canonical value; validate Amount/CheckAmount; issue uses persisted approved payment amount only. |
| Approval workflow is absent. | Requiring Approved will make current direct issue path unusable until approval operation exists. | Add and test the transition endpoint/service/UI or explicitly sequence an approved interim state; do not allow silent bypass. |
| No issue idempotency/concurrency guard. | Two simultaneous issue calls can both pass the status check before either saves. | Conditional status update/rowversion, reserve locking/atomic update, unique payment issue reference, and deterministic idempotency key. |
| Partial creation/seeding effects. | Lazy reserve/history writes happen before later coverage/payment validation; details are saved later; audit PaymentId is null. | Make creation transactionally complete with no financial movement; ensure failed validation leaves no orphan reserve/history/payment/audit/detail. |
| SQL stored procedure remains a second writer. | `sp_CreatePaymentIfReserveAvailable` independently decrements Available and inserts `PaymentReserved`; API-only D6 fix could be bypassed. | Confirm all deployed procedure callers; disable/update every active writer in the same release. |
| Initial reserve is seeded through two paths. | DatabaseClaimService seeds on feature save; payment API also materializes from SubClaims. Best-effort seeding can leave missing/duplicate rows. | Centralize/idempotently seed the baseline and reconcile before issue; do not fabricate opening history. |
| SubClaim identity is replaced on claim save. | Deleting/recreating SubClaims can invalidate Payment.SubClaimId, Reserve.SubClaimId, and ReserveHistory links. | Preserve stable identifiers or gate financial posting for affected saves; verify FNOL workflow safety before D6 rollout. |
| Close/reopen mutates SubClaims reserves outside the ledger. | Reopen can make the summary disagree with Reserves and history; UI close handlers can display zero without a posting. | Coordinate reserve changes with ledger posting or keep this known path from overriding authoritative projections. Regression-test workflow behavior. |
| Financial report source is inconsistent. | Paid in FinancialsPanel is zero, while other screens read stale SubClaims fields and SQL view has narrower formula. | Change all active financial consumers to one projection/query and add independent reconciliation assertions. |
| Unknown historical double decrements. | Existing history may contain both create and issue rows, with different amount/sign/balance semantics. | Profile by PaymentId/reference and reserve before/after; document exceptions and use approved correction/projection rebuild. Never delete or rewrite rows blindly. |
| Deployed schema is uncertain. | Manual conditional SQL and EF model may not match the target database. | Inspect live catalog, indexes, constraints, procedures, row counts, and callers before migration or cutover. |

## Recommended implementation order

1. Inventory deployed schema and stored procedure callers; profile Payments, Reserves, ReserveHistory, and SubClaims consistency.
2. Approve accounting amount, issue reserve effect, availability commitment, and payment lifecycle transitions.
3. Define shared posting service and transactional/idempotent contract; add targeted tests before wiring APIs.
4. Make create non-accounting and atomic; implement approval/cancel/reject commitment behavior.
5. Implement issue as one status transition plus one combined PaymentIssued ledger event and projection update.
6. Add permitted void as one compensating event or explicitly defer it while rejecting unsupported void transitions.
7. Verify every active writer (including SQL procedures and reopen/update paths); reconcile legacy balances.
8. Update summary/read paths and payment UI only when projections are authoritative; regression-test FNOL and Claims workflow.

## Testing coverage gap

Existing repository tests did not contain matches for Payments, Reserves, ReserveHistory, or SubClaim financial-field accounting. Sprint 1 should add tests for payment create with no financial delta, approval availability commitment, one issue posting, duplicate/concurrent issue, transaction rollback at each write boundary, canonical amount mismatch, void compensation, reserve adjustments, and regression of feature creation/claim saving/close-reopen behavior.

## Explicitly out of scope

This analysis does not implement code, schema changes, or migrations. Authentication/authorization, reserve/payment authority enforcement, full recovery/salvage/subrogation workflows, month-end execution, payment network/batch processing, and redesign of FNOL/Claims workflows are not Sprint 1 D6 changes.
