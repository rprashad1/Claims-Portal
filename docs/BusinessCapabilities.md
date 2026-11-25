# Claims Portal - Implemented Business Capabilities

This inventory maps current application behavior to screens, persistence tables, and services. “Supported” means a user-facing flow or backend operation is present in the current code. Screens, fields, or database entities that exist without an operational save/process path are identified as such rather than counted as completed capabilities.

## First Notice of Loss

### Supported functions

- Start an FNOL, allocate an FNOL number, and persist an initial draft.
- Complete the five intake sections: loss details; policy and insured; driver and injury; third parties; review and save.
- Save progress as a draft, reopen an FNOL for editing, and search FNOLs by identifiers, policy, loss dates, and status.
- Capture incident dates/times, location, cause, weather, narrative, reporting party/method, and incident flags.
- Capture insured and policy information, insured vehicle details, driver, injuries, attorney representation, passengers, third-party vehicles/people, property damage, witnesses, and notified authorities.
- Create claim features during intake and convert a completed FNOL into a claim with a claim number.
- Select existing vendors for supported party roles; vendor and hospital/attorney/authority search services are reused by intake components.
- Maintain shared Vendor Master records used by intake party selection, including vendor search, create/edit, enable/disable, address maintenance, and duplicate/field validation.

### Related screens

- [FNOL wizard and edit route](../Components/Pages/Fnol/FnolNew.razor)
- [FNOL/claim search](../Components/Pages/Fnol/FnolSearch.razor)
- [Vendor Master](../Components/Pages/VendorMaster.razor) - shared party/vendor records used by intake and payment flows.
- Wizard sections under [Components/Pages/Fnol/](../Components/Pages/Fnol/)
- Party, vehicle, injury, witness, authority, property-damage, and feature modals under [Components/Modals/](../Components/Modals/)
- Shared address and injury components under [Components/Shared/](../Components/Shared/)

### Related database tables

`FNOL`, `Policies`, `Vehicles`, `Claimants`, `SubClaims`, `EntityMaster`, `AddressMaster`, `FnolWitnesses`, `FnolAuthorities`, `FnolPropertyDamages`, `LookupCodes`, `VendorMaster`, and `VendorAddress`.

### Related services

- `IDatabaseClaimService` / `DatabaseClaimService` - draft save, conversion, search, loading, and related claim data.
- `IDatabasePolicyService` / `DatabasePolicyService` and `PolicyMapper` - policy record access and mapping policy data to/from FNOL.
- `DatabaseLookupService` - lookup values including claimant, close, and reopen reasons.
- `DatabaseEntityService` and `EntityCreationService` - entity/address records and reporter entity creation.
- `IVendorService` / `DatabaseVendorService` - Vendor Master create, update, search, address, enable/disable, and validation operations.
- `IVendorSearchService` / `VendorSearchService` - vendor searches used by supported intake fields.
- `IAddressService` is registered to `MockAddressService`; the Geocodio implementation exists but is not registered at startup.

## Claims Management

### Supported functions

- Search claims and FNOLs, open claim details, and review the claim summary and captured loss/party information.
- Create and view claim features (sub-claims) with coverage, limits, claimant, adjuster, status, and financial fields.
- Close and reopen features using the close/reopen dialog, including reason and remarks and reserve values on reopening.
- Display feature status and claim data across tabs for loss, insured/vehicle, driver/passengers, third parties, financials, claims log, communication, letters, and workflow.
- Start and update a separate workflow instance, track workflow steps and coverage decisions, add workflow notes, and calculate a simple workflow health indicator.

The claims log and communication tabs are visual shells, not persisted claim-history or messaging functions; see Correspondence below. Feature close/reopen methods update sub-claim data, but do not themselves create a close/reopen audit record or recalculate the parent FNOL status.

### Related screens

- [Claim detail](../Components/Pages/Claim/ClaimDetail.razor)
- [Sub-claim view](../Components/Pages/Claim/SubClaimView.razor)
- [Feature summary grid](../Components/Shared/SubClaimsSummaryGrid.razor)
- [Feature detail/working grids](../Components/Shared/)
- [Close/reopen feature dialog](../Components/Modals/CloseReopenFeatureModal.razor)
- Workflow dashboard, editor, and instance panel under [Components/Pages/Workflow/](../Components/Pages/Workflow/)

### Related database tables

`FNOL`, `SubClaims`, `Claimants`, `Vehicles`, `EntityMaster`, `AddressMaster`, `FnolWitnesses`, `FnolAuthorities`, `FnolPropertyDamages`, `AuditLog`, `SubClaimAudits`, `WorkflowTemplates`, `WorkflowVersions`, `WorkflowSteps`, `WorkflowInstances`, `WorkflowStepInstances`, `CoverageDecisions`, and `WorkflowAudits`.

### Related services

- `IDatabaseClaimService` / `DatabaseClaimService` - claim and feature loading, updates, close, and reopen.
- `WorkflowService` - workflow-derived status and health calculations.
- `DatabaseLookupService` - close/reopen reason lookups.
- `DatabaseEntityService` - supporting party and adjuster records.
- Workflow JSON endpoints are mapped in [Program.cs](../Program.cs).

## Claim Assignment

### Supported functions

- Select an adjuster while creating a feature; the selected adjuster ID and display name are stored on the feature.
- Define workflow step responsible-role text and store an optional `AssignedTo` value on workflow step instances.
- Store user supervisor, role, and assignment-group associations in the user administration data model.

There is no implemented claim-level assignment queue or reassignment workflow. The “Reassign” action shown in the feature grid is a placeholder. Workflow screens display responsible-role data and update step state/notes, but do not provide an operational assignment editor for `AssignedTo`. Feature creation falls back to sample adjusters when the entity lookup returns none.

### Related screens

- [Feature creation dialog](../Components/Modals/FeatureCreationModal.razor)
- [Feature edit/create dialog](../Components/Modals/SubClaimModal.razor)
- [Feature summary grid](../Components/Shared/SubClaimsSummaryGrid.razor) - “Reassign” action is not implemented.
- [User administration](../Components/Pages/Admin/Users.razor)
- [Workflow instance panel](../Components/Pages/Workflow/WorkflowInstancePanel.razor)

### Related database tables

`SubClaims` (adjuster ID/name), `EntityMaster` (adjuster lookup), `Users`, `UserRoles`, `AssignmentGroups`, `WorkflowSteps` (responsible role), and `WorkflowStepInstances` (assigned-to field).

### Related services

- `DatabaseEntityService.GetAdjustersAsync` supplies adjusters from `EntityMaster`.
- `DatabaseClaimService` persists feature assignment fields as part of related claim data.
- User records are managed through endpoints in [Program.cs](../Program.cs); there is no dedicated claim-assignment service.
- `WorkflowService` recalculates workflow statuses; it does not assign claims or users.

## Reserve Management

### Supported functions

- Enter initial Expense and Indemnity reserve amounts when creating a feature.
- Query active reserve rows for a claim, feature, and category.
- Adjust a reserve up or down with a required nonzero amount and reason; the resulting amount/available balance cannot be negative.
- Record reserve setup, increase, decrease, and payment-related changes in reserve history.
- Synchronize the feature's displayed Expense or Indemnity reserve when an adjustment is tied to a feature.
- Materialize reserve rows and setup history from feature reserves when payment creation finds no reserve row.

The current adjustment endpoint explicitly does not validate user authority limits. The user-limit fields are not used in reserve adjustment processing.

### Related screens

- [Feature creation dialog](../Components/Modals/FeatureCreationModal.razor) - initial reserves.
- [Reserve setup dialog](../Components/Modals/ReserveSetupModal.razor) - reserve changes.
- [Feature summary grid](../Components/Shared/SubClaimsSummaryGrid.razor) - opens the reserve dialog.
- [Claim detail](../Components/Pages/Claim/ClaimDetail.razor) - displays feature reserve values.

### Related database tables

`Reserves`, `ReserveHistory`, `PaymentCategories`, and `SubClaims`. User monetary limit fields are stored in `Users`, but are not applied by this flow.

### Related services

- Reserve query and adjustment endpoints in [Program.cs](../Program.cs).
- `DatabaseClaimService` creates initial reserve ledger rows when saving claim features.
- The reserve dialog calls `/api/payments/categories`, `/api/payments/reserves`, and `/api/reserves/adjust`.

## Financial Management

### Supported functions

- Store and display feature Expense/Indemnity reserves, paid fields, deductible, offset, recoveries, reimbursement, salvage reserve, and subrogation reserve.
- Display reserve totals and split reserve figures by feature in the claim financial panel and feature grid.
- Keep reserve balances and reserve-history entries when reserve and payment endpoints are used.
- Store decimal financial amounts using EF Core precision 18,2 mappings for the configured reserve, payment, and feature fields.

The financial summary panel does not calculate paid totals from payment records: its per-feature paid cells show zero and `TotalPaid` is a constant zero. Recovery and salvage values are represented in feature fields, but corresponding transaction entry flows are not implemented.

### Related screens

- [Financial summary panel](../Components/Shared/FinancialsPanel.razor)
- [Feature summary grid](../Components/Shared/SubClaimsSummaryGrid.razor)
- [Claim detail](../Components/Pages/Claim/ClaimDetail.razor)
- [Payment entry dialog](../Components/Modals/PaymentModal.razor)
- [Reserve setup dialog](../Components/Modals/ReserveSetupModal.razor)

### Related database tables

`SubClaims`, `Reserves`, `ReserveHistory`, `Payments`, `PaymentDetails`, `PaymentAudit`, `PaymentCategories`, `PaymentReasons`, and `PaymentBreakdowns`.

### Related services

- `DatabaseClaimService` persists sub-claim financial values and initial reserve rows.
- Reserve and payment endpoints in [Program.cs](../Program.cs) update payment/reserve records.
- `FinancialsPanel` is a presentation component and does not have a dedicated financial reporting service.

## Payments

### Supported functions

- Create a pending payment associated with a claim and optional feature.
- Select category and reason; enter service dates, invoice, payment method, check/bank details, 1099 flag, payee snapshots, optional second payee, and payment detail breakdowns.
- Enter body-shop payments with parts and labor fields and optional service/breakdown detail.
- Validate payment method, field/manual-check number, remarks, body-shop parts/labor, payee information, coverage denial, and available reserve before creation.
- Issue a pending payment through the issue endpoint; update payment status and write reserve-history and payment-audit rows.
- Maintain payment reasons and breakdowns through API endpoints; the admin screen lists reasons/breakdowns and supports soft-deleting a reason.
- Search vendors and select claim parties/vendors as payment payees or mailing parties.

The create and issue operations both modify reserve availability in the current implementation. No payment void operation or end-to-end payment batch/file processing flow was found.

### Related screens

- [Payment entry dialog](../Components/Modals/PaymentModal.razor)
- [Payment administration](../Components/Pages/Admin/PaymentsAdmin.razor)
- [Financial summary panel](../Components/Shared/FinancialsPanel.razor)
- [Feature summary grid](../Components/Shared/SubClaimsSummaryGrid.razor)
- Vendor master and party search screens/components for selecting payees.

### Related database tables

`Payments`, `PaymentDetails`, `PaymentAudit`, `PaymentCategories`, `PaymentReasons`, `PaymentBreakdowns`, `Payees`, `Reserves`, `ReserveHistory`, `SubClaims`, `Claimants`, `VendorMaster`, and `EntityMaster`.

The SQL payment script also defines `PaymentBatches` and `PaymentFiles`; these do not have corresponding DbSets or an active batch-processing screen/flow in the current application.

### Related services

- Payment, issue, reason/breakdown, reserve, party-list, and vendor-search endpoints in [Program.cs](../Program.cs).
- [PaymentDtos.cs](../Models/Dto/PaymentDtos.cs) defines request/response data shapes.
- `DatabaseVendorService` / `VendorSearchService` support payee/vendor lookup.
- There is no dedicated payment service class.

## Document Management

### Supported functions

- Configure database-backed letter-generation rules by coverage, claimant, attorney representation, document name, template, mail-to text, location, priority, and active state.
- Upload HTML letter templates and generate sample PDFs through the letter maintenance screen.
- Manually generate a PDF for a claim from a selected rule/template or from a sample template.
- Render template HTML for editing and save edited HTML as a generated PDF.
- Generate letters from matching claim features/rules in the claim service and enqueue selected/all letter rules on claim conversion.
- Store generated-document metadata (claim/feature, filename, storage path/provider, size, hash, rule, mail-to, and generation type) and save PDF files to the filesystem.
- Browse generated letter files and serve files from the `GeneratedLetters` directory.
- View queue items and requeue them through the letter queue screen.

Important execution boundary: `LetterGenerationWorker` exists and the complete-claim path writes queue rows, but worker registration is commented out in [Program.cs](../Program.cs). In addition, form-field extraction, saved form data load/save, PDF flattening, preview, and PDF upload endpoints explicitly return disabled responses. `LetterGen_FormData` is mapped, but those disabled form endpoints do not provide an active form-data workflow.

### Related screens

- [Letter generation rules admin](../Components/Pages/LetterGenAdmin.razor)
- [Letter rules/template maintenance](../Components/Pages/Letters/AdminMaintenance.razor)
- [Manual letter generation](../Components/Pages/Letters/FormsGrid.razor)
- [Claim letter tab](../Components/Pages/Claim/ClaimDetail.razor)
- [Letter editor](../Components/Pages/Letters/EditLetterPage.razor)
- [Generated letters list](../Components/Pages/Admin/GeneratedLetters.razor)
- [Letter queue](../Components/Pages/Admin/LetterQueue.razor)

### Related database tables

`LetterGen_AdminRules`, `LetterGen_GeneratedDocuments`, `LetterGen_Queue`, and `LetterGen_FormData`. Generated PDF contents are stored in filesystem paths by the active save/generate routes; the generated-document record stores metadata and a path.

### Related services

- `LetterService` - renders HTML templates to PDF using Playwright.
- `DatabaseClaimService` - matches rules to claim features, generates/enqueues letters, and records generated-document metadata in automatic generation paths.
- `LetterConfigStore` - persists the legacy rule configuration in `letterConfig.json`.
- `LetterGenerationWorker` - queue processor implementation, currently not registered at startup.
- PDF helper services (`PdfFormService` and `ITextPdfFormService`) exist, while associated form endpoints are partly disabled.
- Letter generation and form endpoints are mapped in [Program.cs](../Program.cs).

## Correspondence

### Supported functions

- A Communication tab is available on claim detail and renders example messages, contact information, and message/contact controls.
- The current message-send handler only clears the typed text. It does not send or persist a message. The displayed messages and contact details are sample UI content.
- Letter generation supports a `MailTo` value and generated-document metadata has mail-related fields, but no email delivery or sent-correspondence workflow is implemented in the reviewed application code.

Accordingly, no persistent claim correspondence or messaging capability is currently implemented.

### Related screens

- Communication tab rendered by [CommunicationPanel.razor](../Components/Shared/CommunicationPanel.razor), included on [ClaimDetail.razor](../Components/Pages/Claim/ClaimDetail.razor).
- Letter screens are listed under Document Management; they generate documents but do not provide email delivery.

### Related database tables

No correspondence/message table is mapped in `ClaimsPortalDbContext`. `LetterGen_GeneratedDocuments` includes mail-recipient/status metadata, but there is no active correspondence delivery history.

### Related services

No messaging or correspondence service is registered. `LetterService` handles document rendering, not delivery.

## User Administration

### Supported functions

- Search and list users by username/name/email and status.
- Create users with username, password, contact, role, assignment group, supervisor, dates/status, and per-category reserve/payment limit fields.
- View and update user profile/status/role/group/supervisor/limit information; update a password by storing a PBKDF2-derived hash.
- Retrieve role and assignment-group choices.

User maintenance is not authentication: the application contains no sign-in or authorization flow, and user roles/limits are not enforced by the financial endpoints.

### Related screens

- [Users administration](../Components/Pages/Admin/Users.razor)
- Navigation entries in [NavMenu.razor](../Components/Layout/NavMenu.razor)

### Related database tables

`Users`, `UserRoles`, and `AssignmentGroups`.

### Related services

- User, role, and group endpoints in [Program.cs](../Program.cs).
- [PasswordHasher.cs](../Utils/PasswordHasher.cs) for hashing and verification primitives; only hashing is called by the current user create/update endpoints.
- No dedicated user-administration service is present.

## Reporting

### Supported functions

- Show total, open, in-review, and adjuster counts and a recent-claims list on the root dashboard.
- Show workflow-instance counts by status and a count of steps awaiting coverage on the workflow dashboard.
- Filter and display claim/FNOL search results.
- Display claim feature reserve totals and financial fields in claim detail.

The root dashboard reads mock `IClaimService` and `IAdjusterService` implementations rather than persisted claim records. Workflow counts are database-backed. Financial display is limited by the hardcoded zero paid values described under Financial Management. No dedicated report builder, export pipeline, or analytics service was found.

### Related screens

- [Root dashboard](../Components/Pages/Dashboard.razor)
- [FNOL and claims search](../Components/Pages/Fnol/FnolSearch.razor)
- [Workflow dashboard](../Components/Pages/Workflow/WorkflowDashboard.razor)
- [Claim detail and financial panel](../Components/Pages/Claim/ClaimDetail.razor) and [FinancialsPanel.razor](../Components/Shared/FinancialsPanel.razor)

### Related database tables

- Workflow dashboard: `WorkflowInstances`, `WorkflowStepInstances`, and `WorkflowSteps`.
- Claim/FNOL search: `FNOL` and related claim tables.
- Financial display: `SubClaims` (the panel receives feature data; it does not query payment totals).
- Root dashboard: no claims tables are queried by its registered mock services.

### Related services

- `MockClaimService` and `MockAdjusterService` back the root dashboard.
- `DatabaseClaimService` backs FNOL and claims search.
- `/api/workflow/dashboard` in [Program.cs](../Program.cs) backs workflow counts.
- `FinancialsPanel` computes reserve totals from supplied sub-claim values and does not use a reporting service.
