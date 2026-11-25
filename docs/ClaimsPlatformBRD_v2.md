# Claims Platform Business Requirements Document - v2

## Document status and evidence basis

**Purpose:** repository-backed business baseline for the implemented Claims Portal, modernization planning, testing expansion, and future AI/voice intake analysis.

**Baseline:** [Claims Portal Software Requirements Document (SRD) v1.0](../CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md), dated January 2025. The SRD labels itself "Production Ready"; that label is historical document metadata and is not independently verified by this BRD.

**Current-state evidence:** [CurrentStateAssessment.md](CurrentStateAssessment.md), [BusinessCapabilities.md](BusinessCapabilities.md), and [DatabaseArchitectureAndDataModel.md](DatabaseArchitectureAndDataModel.md). The code-level facts in those assessments are based on the checked-in repository. This document does not verify a running environment, deployed database, external policy system, operational controls, or business-owner acceptance.

**Status meanings:** Implemented = the core described behavior is evidenced as operational in the reviewed application; Partially Implemented = some but not all material requirements are evidenced; Not Implemented = no operational implementation was found; Implemented Differently = a materially different process or data design is present. For post-baseline capabilities, these labels describe the current capability, not a requirement in SRD v1.0.

This BRD records what exists today and the differences from the original baseline. It is not a new functional specification or an approval of future scope.

## 1. Executive Summary

Claims Portal is a .NET/Blazor application centered on automobile insurance FNOL intake and claim inquiry. It supports a five-step intake flow, draft persistence, conversion to a claim number, FNOL/claim search, claim detail, and claim feature (SubClaim) handling. Database-backed vendor/party management, reserve adjustment, payment entry/issue, workflow data and screens, user administration data, and letter-generation paths have also been added or expanded since the January 2025 SRD.

The current system is broader than SRD v1.0 in several areas, but not all of those additions are complete end-to-end capabilities. Reserve and payment functions operate through endpoints but have control and reconciliation gaps. Workflow structures and service behavior exist but are separate from automatic claim setup and have status-mapping limitations. Letter rules, generated-document metadata, and some PDF generation are present, while background queue processing and form-data operations are disabled. User roles and limits are stored, but authentication and authorization are not enforced. The dashboard remains partly mock-backed, and communication/log areas are not persistent correspondence systems.

The persisted claim header is `FNOL`, with `ClaimNumber` on that row; claim features are `SubClaims`. Database evolution uses manually applied SQL scripts and the sole EF migration is empty. The result is a useful implemented baseline, but not evidence of a complete, controlled, production claims platform or of any particular deployed schema state.

## 2. System Purpose

The original SRD describes a comprehensive insurance claims system covering the FNOL lifecycle from initial report through resolution. Current code implements an automobile claims portal that captures reported loss and party data, preserves drafts, converts a completed intake into a numbered claim, and supports searching and reviewing claim details.

Related capabilities cover claim features, vendor records, reserves, payments, workflow, and letters. The system does not currently evidence every lifecycle activity implied by "through claim resolution": payment voiding, complete recovery/salvage handling, persistent communication history, universal workflow assignment, and enforced role-based access are not established in the reviewed implementation.

## 3. Business Objectives

The SRD does not define measurable business KPIs. The following objectives restate its purpose and key features as business outcomes; they are not performance targets.

1. Capture structured FNOL information through a guided intake process.
2. Allow incomplete FNOLs to be saved and resumed, then submit complete reports into a claim-numbered record.
3. Allow staff to find and review claims using claim, FNOL, policy, loss-date, and status information.
4. Organize claim exposures into features with claimant, coverage, assignment, lifecycle, and financial data.
5. Maintain reusable vendor/entity information and support policy-related intake.
6. Track reserve and payment information associated with claims and features.
7. Provide a repository-grounded baseline for modernization and future testing and AI work.

The first six objectives originate in SRD v1.0's key features and functional requirements. Objective seven reflects this BRD's stated purpose; it is not an SRD v1.0 requirement.

## 4. Business Users and Roles

| User/role | Original SRD intent | Current application state |
|---|---|---|
| Claims Adjuster | Work and resolve claims and features. | Claim search/detail and feature operations are present. Adjuster selection is stored on features. No complete assignment queue or enforced user permissions were found. |
| Claims Supervisor | Oversee claim work, potentially approve or control actions. | Supervisor IDs and financial authority-limit fields are stored on user records. Their use as authorization or approval controls is not implemented. |
| Customer Service Representative | Capture and maintain reported FNOL/claim information. | The FNOL wizard and draft/edit paths support intake. No distinct CSR permissions or role-specific interface behavior was found. |
| Claims Administrator | Maintain vendor and supporting data. | Vendor, user, payment-reason/breakdown, letter-rule and workflow administration screens/endpoints exist to varying degrees. No enforced administrator role boundary was found. |
| Workflow responsible role / assignee | Not specified as a separate user persona in SRD v1.0. | Workflow definitions contain responsible-role text and step instances contain an assignee field; an operational assignment editor/queue was not found. |

`Users`, `UserRoles`, and `AssignmentGroups` are database-backed administration data. User creation hashes passwords, but the reviewed application has no sign-in/authentication flow or route/endpoint authorization. The listed roles therefore describe business intent and stored data, not a verified access-control model.

## 5. Current Functional Scope

### In the evidenced application scope

- Five-step FNOL capture with drafts, completion, claim number assignment, and related claim data.
- FNOL/claim search and claim detail inquiry.
- Feature creation/viewing and selected close/reopen, reserve, and payment operations.
- Entity/address and Vendor Master maintenance/search.
- Payment and reserve categories, details, history, and administrative endpoints.
- Workflow definition/runtime data and user-facing workflow screens.
- Letter rule administration and selected document generation/storage paths.
- User, role, assignment-group, supervisor, and authority-limit data maintenance.

### Present only partially, as UI/data structures, or not established

- Claim-level reassignment, complete claim assignment queues, and workflow assignee administration.
- End-to-end recovery, salvage, subrogation, litigation, arbitration, and negotiation work.
- Payment batch/file processing, voids, and full accounting/reconciliation.
- Persistent communication and claim activity history.
- Automatic workflow instantiation for every claim.
- Background letter queue processing and form-data extraction/persistence.
- Dashboard/reporting based consistently on persisted claim and payment data.
- Authentication, authorization, role enforcement, and monetary authority enforcement.
- Voice calls, transcripts, recordings, AI extraction, review provenance, and AI approval.

The system has no dedicated data mart/reporting subsystem identified in the reviewed materials. Database and current implementation details are summarized in [DatabaseArchitectureAndDataModel.md](DatabaseArchitectureAndDataModel.md).

## 6. FNOL Management

### Original requirements

SRD v1.0 FR-3.1.1 through FR-3.1.6 define a five-step wizard: loss details; policy and insured; driver and injury; third parties; and review/save. The baseline calls for incident facts, reporter/method, witnesses/authorities, policy and insured details, vehicles, driver/passenger injuries, attorneys, third parties, property damage, feature creation, draft save, claim submission, and claim-number confirmation.

### Currently implemented

- A five-step Blazor intake flow collects loss, policy/insured, driver/injury, third-party, and review data.
- Draft save and resume/edit flows are present. Drafts are stored in `FNOL` with status `D`; completion assigns a claim number if needed and changes the FNOL to open.
- Related vehicles, claimants, features, witnesses, authorities, property-damage rows, and party/address records are persisted.
- Claim conversion and claim number display are supported.
- Vendor search is reused for supported party roles.

### Partial implementations and deviations

- The SRD describes policy search and verification, but the current service registrations include both database-backed policy access and a mock `IPolicyService`; an external policy verification integration is not established by the reviewed evidence.
- The persisted policy and insured values are partly snapshots on `FNOL`; policy is not an active FK from FNOL.
- The original `ThirdParty` collection is a domain/UI shape, not a separate persisted table. Related data is mapped into `Vehicles`, `Claimants`, and shared entity/address records.
- Draft updates clear and recreate child rows rather than preserving a child-by-child edit history.
- The data model supports broad intake facts, but exact parity with every SRD option list, required-field rule, severity scale, and coverage display has not been established by the assessments.
- Feature creation is supported during intake; automatic feature generation for every coverage/claimant combination is not established as a general rule.

### Enhancements since the original SRD

Database-backed Vendor Master selection, authority/vendor bridging, additional party and hospital data, claimant-to-vehicle VIN association, and property-damage persistence extend the original intake model. These enhancements do not imply that every entity reference is a database-enforced relationship.

## 7. Claim Management

### Original requirements

SRD v1.0 FR-3.2.1 and FR-3.2.2 require claim search by claim number, FNOL number, policy number, loss-date range, and status; result actions; and a tabbed claim view for loss, insured/vehicle, driver/passengers, third parties, sub-claims, financials, claims log, and communication.

### Currently implemented

- FNOL/claim search is database-backed and supports identifiers, policy, loss dates, and status.
- Claim detail presents loss, insured/vehicle, party, feature, financial, claims log, communication, letters, and workflow areas.
- The claim number is stored on the `FNOL` row; there is no separate persisted `Claims` table in the current EF model.

### Partial implementations and deviations

- Claims Log and Communication areas are visual shells/sample content, not persistent history or messaging workflows.
- The root dashboard uses mock claim/adjuster services; the presence of claim-search data does not make the dashboard a persisted claims report.
- Search results are present, but the reviewed assessments do not establish all original result-grid pagination and quick-action details.
- Persisted lifecycle fields differ from the textual statuses in some domain/UI models.

### Enhancements since the original SRD

Separate workflow views, letter/document areas, and associated claim/feature views have been added to the claim detail experience.

## 8. SubClaim / Feature Management

### Original requirements

SRD v1.0 FR-3.1.6 and FR-3.2.3 call for feature creation, coverage and claimant, limits, deductibles/offsets, adjuster assignment, reserves, paid figures, recovery reserve, status, and actions for close, reserve changes, reassignment, payments, salvage, subrogation, litigation, arbitration, and negotiation.

### Currently implemented

- `SubClaims` stores claim features linked to an FNOL, including feature number, claimant/coverage details, adjuster ID/name, status, close/reopen fields, and selected financial totals.
- Users can create/view features, select adjusters, close and reopen features, and view feature status and reserve data.
- Feature-level expense and indemnity reserve values are synchronized in selected reserve operations.

### Partial implementations and deviations

- Close/reopen flows update feature fields, but do not consistently record a close/reopen audit or recalculate the parent FNOL.
- The feature grid's reassignment, salvage, subrogation, litigation, arbitration, and negotiation actions are placeholders or lack end-to-end transactions.
- Paid values in the financial summary are hardcoded to zero rather than derived from payment records.
- `SubClaims` provides a mix of summary financial fields and references; the separate reserve/payment ledgers do not establish complete reconciliation.
- The persisted feature status is a character. Workflow's richer status strings are reduced to a first character, which can conflate distinct states.
- The current persistence model does not include every financial property described by the SRD's illustrative SubClaim class.

### Enhancements since the original SRD

Separate reserve ledger/history, payment audit/detail, close/reopen metadata, and workflow linkage have been added around features. These structures are not equivalent to fully operational salvage/subrogation or feature reassignment capabilities.

## 9. Reserve Management

### Original requirements

SRD v1.0 describes initial Expense and Indemnity reserves on features and general financial tracking. It does not specify a complete reserve adjustment workflow, authority model, or reserve ledger in its functional requirements.

### Currently implemented

- Initial feature reserve values can be entered.
- Reserve rows are available by claim, feature, and category; code can materialize reserve rows/history from feature values if no reserve exists.
- Reserve adjustment endpoints record an amount and reason, reject a zero adjustment and negative resulting balance, write `ReserveHistory`, and update the applicable feature reserve field when supplied.

### Partial implementations and deviations

- User reserve authority-limit values are stored but not enforced.
- Reserve claim/sub-claim references are scalar in the reviewed DDL; one-active-reserve uniqueness is not established.
- Reserve balances and feature summary values can diverge; no overall reconciliation rule was found.
- Payment creation and payment issue both modify available reserve, creating a duplicate-decrement risk.

### Enhancements since the original SRD

The reserve ledger, adjustment endpoint, history, and category mapping are post-baseline implementation detail. They extend the SRD's general financial tracking concept but do not establish approval controls or accounting-grade reconciliation.

## 10. Payment Processing

### Original requirements

SRD v1.0 identifies financial tracking and payment tracking as key features and includes payment-related feature-grid actions. It does not define payment creation/approval/issue, check controls, payment details, payee snapshots, voids, or batch processing as functional requirements.

### Currently implemented

- Payment entry can create a pending payment associated with a claim and optional feature.
- Category/reason, service dates, invoice, payment method/check data, 1099, payee snapshots, optional second payee, and detail breakdowns are supported.
- Selected validation covers payment method, check number, remarks, body-shop amounts, payee, coverage-denial state, and available reserve.
- A separate issue endpoint updates payment status and records payment audit and reserve history.
- Reason and breakdown administration endpoints/screens exist.

### Partial implementations and deviations

- Payment creation and issue both reduce available reserve in the current flow.
- User payment authority limits are not applied, and role-based authorization is absent.
- No payment void operation or active batch/file processing workflow was found; SQL batch/file tables are dropped by a cleanup script.
- `Payees` and FK definitions do not consistently match how claim/vendor identifiers and payee snapshots are used by the application.
- Payment, reserve, audit, and detail writes occur across several saves; no single encompassing transaction was established.
- Financial display does not derive paid totals from `Payments`.

### Enhancements since the original SRD

Payment categories, reasons, breakdowns, payment detail/audit records, reserve validation, and issue processing extend the baseline's general payment tracking.

## 11. Correspondence and Letter Generation

### Original requirements

SRD v1.0 includes a Communication tab and claims-log/activity presentation in claim detail, but does not define letter-rule administration, template storage, document generation, delivery, or message persistence requirements.

### Currently implemented

- Letter rules can be stored and administered; templates are HTML files.
- Manual and selected automatic PDF generation paths exist, with generated-document metadata stored in SQL and files stored on the filesystem.
- Claim conversion can enqueue a letter-generation request.
- Claim pages and administrative screens can display generated files and queue records.

### Partial implementations and deviations

- The queue worker exists but is not registered at application startup.
- Form-field extraction, form data load/save, PDF flattening, preview, and upload endpoints are disabled.
- SQL and EF disagree on the letter rule table name; generated documents and filesystem files are not one atomic storage unit.
- The Communication tab's messages are sample content; send clears text but does not send or persist correspondence.
- No general correspondence history or email-delivery workflow was found.

### Enhancements since the original SRD

Database letter rules, template/PDF generation, generated-document metadata, queue records, and letter administration are post-baseline additions. They are partial document capabilities, not a complete correspondence-management module.

## 12. Vendor Management

### Original requirements

SRD v1.0 FR-3.3.1 requires vendor create, view/edit, and search, with vendor type, business/individual name, multiple addresses, contacts, payment methods (Check/ACH/Wire), and W-9/1099 tax information.

### Currently implemented

- Vendor Master supports database-backed search, create/edit, enable/disable, address maintenance, and duplicate/field validation.
- `VendorMaster` and `VendorAddress` store vendor identity, contacts, addresses, tax flags, payment frequency/day and vendor-specific fields.
- Vendor search is reused in intake and payment flows.

### Partial implementations and deviations

- The current vendor persistence model contains bulk-payment schedule fields but does not establish the SRD's multiple payment-method list (Check/ACH/Wire).
- A separate `EntityMaster` remains in use for parties and compatibility records, so the original unified vendor/entity design is now split.
- Vendor legacy IDs and selected-party IDs are not universally constrained by FKs.

### Enhancements since the original SRD

Dedicated Vendor Master/Address tables, vendor search services, status control, tax fields, and bridge logic extend the original unified vendor/entity concept. The split creates parallel ownership and consistency concerns.

## 13. Workflow Management

### Original requirements

SRD v1.0 does not define a workflow engine, versioned workflow templates, workflow steps, runtime instances, coverage decisions, SLAs, or workflow health reporting.

### Currently implemented

- Workflow template, version, step, instance, step-instance, coverage-decision, and audit structures are present.
- Workflow editor/dashboard and instance panels exist.
- The service can recalculate feature/FNOL status and compute a basic health indication using due dates.

### Partial implementations and deviations

- Workflow is separate from the FNOL conversion path; automatic instance creation for every claim is not established.
- Assignment fields and responsible-role text exist, but no complete assignment editor/queue was found.
- DDL defines workflow-internal FKs, but there are no FK constraints from workflow instances to FNOL/SubClaims in the inspected scripts.
- Rich text states are reduced to one character in the feature status field.
- Workflow audit records do not establish that every action is comprehensively audited.

### Enhancements since the original SRD

The workflow engine and dashboard are post-baseline additions. The SRD does not define the workflow semantics or require the current derived-status behavior.

## 14. User Administration

### Original requirements

SRD v1.0 lists user personas and states that existing authentication integration must be configured, role-based access control is future work, and claim-level permissions are future work.

### Currently implemented

- User, role, and assignment-group records and administration screens/endpoints are present.
- User data includes status/dates, supervisor, and reserve/payment authority-limit fields.
- Create/update paths store PBKDF2-derived password hashes.

### Partial implementations and deviations

- No application sign-in, authentication scheme, authorization policy, or route/endpoint authorization enforcement was found.
- Role, group, supervisor, and monetary limit data are not an active authorization or financial-control boundary.
- Hashing is present, but no sign-in/password verification flow is evidenced.

### Enhancements since the original SRD

User maintenance, password-hash storage, role/group associations, supervisor relationships, and authority-limit fields were added. They do not fulfill the SRD's stated future authentication/RBAC requirements.

## 15. Reporting and Search

### Original requirements

SRD v1.0 requires claim search by claim/FNOL/policy number, loss-date range, and status; search result actions; and claim detail display. A root dashboard is listed in the architecture/project structure, but the SRD does not define report calculations or data-source requirements.

### Currently implemented

- FNOL/claim search uses database-backed claim services and supports key identifiers, policy, loss date, and status.
- Workflow dashboard counts are database-backed.
- The root dashboard displays totals and recent claims, but its registered claim/adjuster services are mocks.

### Partial implementations and deviations

- The root dashboard is not a reliable view of persisted claim totals.
- Financial paid totals are hardcoded to zero; there is no dedicated reporting service, report builder, export pipeline, or data mart identified.
- SQL scripts define reporting views, but their presence does not establish that those views exist or are used in a deployed database.
- The exact original search pagination/quick-action behavior is not fully established by the reviewed assessments.

### Enhancements since the original SRD

Workflow counts and health indicators are added reporting-like views. They do not turn the application into a comprehensive claims reporting platform.

## 16. Data Architecture

- **Application/database:** ASP.NET Core/Blazor interactive server application, EF Core, and SQL Server.
- **Connection:** startup uses the `ClaimsConnection` configuration key with a DbContext factory and scoped context. This differs from the SRD deployment example's `ClaimsPortal` key; actual environment configuration is not inspected.
- **Claim persistence:** `FNOL` is the claim header and stores ClaimNumber/status; `SubClaims` stores features. No separate `Claims` table is mapped.
- **Party/policy:** FNOL contains policy and insured snapshots; policy linkage is not an active FK. `EntityMaster`/`AddressMaster` and the separate `VendorMaster`/`VendorAddress` coexist.
- **Additional domains:** reserve/payment, workflow, user administration, and letter/document tables have been added beyond the SRD's core schema.
- **Evolution:** SQL scripts under `Database/`, `sql/`, and `scripts/` are the primary schema history. The sole EF migration is empty; duplicate script numbering and conflicting table shapes make deployed schema state uncertain.
- **Data quality:** scalar IDs and denormalized claim numbers are common. Some SQL FKs are absent from EF relationship configuration; some scalar fields are not constrained in the SQL DDL.
- **Storage:** generated documents are commonly files in the application filesystem with metadata in SQL. Data consistency between database rows and file assets is not established as atomic.

The complete table inventory and relationship evidence are in [DatabaseArchitectureAndDataModel.md](DatabaseArchitectureAndDataModel.md).

## 17. Security Model

The original SRD calls for integration with an existing authentication system, future RBAC and claim-level permissions, SQL Server encryption at rest, HTTPS, input validation, and parameterized queries through EF.

Current code configures production HTTPS redirection/HSTS and uses EF Core for database access. Some forms/endpoints have validation. The reviewed startup and route configuration do not show authentication, authorization middleware/policies, route or endpoint requirements, or claim-level permissions. User roles and authority limits are stored but not enforced. The code review did not establish encryption at rest or a deployed infrastructure configuration.

This is a material gap from the security intent, not a claim about external network, database-host, or infrastructure controls that were outside the review.

## 18. Current Limitations

1. The dashboard mixes mock-backed claim summaries with database-backed search and workflow counts.
2. Communication and claims-log views are not persistent history or messaging systems.
3. Feature reassignment, salvage, subrogation, litigation, arbitration, and negotiation actions are not complete operational workflows.
4. Financial paid totals are not calculated from payment records.
5. Reserve authority limits, payment limits, and role-based access are not enforced.
6. Payment reserve balance can be reduced at both creation and issue.
7. Payment batch/file processing and payment voiding are absent from the active flow.
8. Recovery, salvage, and subrogation transaction lifecycles are incomplete.
9. Workflow is not proven to be automatically started for every claim and cannot preserve its full textual status in the legacy character status field.
10. Letter background processing is disabled at startup; form-data endpoints are disabled.
11. Claimant, vehicle, vendor, and workflow relationships rely partly on snapshots or scalar IDs.
12. Tests cover a small set of mappings using EF Core InMemory, not SQL Server or end-to-end workflows.
13. The repository does not establish deployed database state, policy-system integration, infrastructure encryption, retention, or business control procedures.

## 19. Technical Debt

- **Schema management:** SQL-led schema evolution, an empty EF migration, duplicate numbering, conflicting DDL, and no deployment manifest create drift and reproducibility risk.
- **Data ownership:** EntityMaster and VendorMaster overlap; policy and insured snapshots coexist with master data; ClaimNumber is repeated without relational enforcement.
- **Model alignment:** current EF classes and historical SQL differ in claimant/entity schemas, column types/nullability, and letter table naming.
- **Integrity:** many reserve/payment/workflow/party references are scalar; orphaning and stale snapshot risks are not uniformly prevented by constraints.
- **Financial controls:** reserve decrement duplication, unused monetary authority limits, partial transactions, and missing reconciliation paths reduce control confidence.
- **Lifecycle audit:** generic AuditLog has no found active writer; close/reopen and system actor attribution are inconsistent.
- **Status model:** textual workflow states do not map faithfully to a single-character feature status.
- **Modular consistency:** database and mock service implementations coexist, including the root claims dashboard.
- **Document processing:** filesystem/SQL metadata are separate, queue processing is disabled, and form-data functionality is partly disabled.
- **Testing:** the four focused tests described in the current assessment do not exercise SQL Server-specific behavior or major end-to-end business flows.

These are observed repository risks. Whether any specific database has drifted or contains inconsistent data requires a separate environment-specific assessment.

## 20. Future Modernization Opportunities

The following are candidate modernization workstreams derived from the documented gaps. They are not approved requirements, committed scope, or implementation instructions.

1. **Establish a governed baseline:** reconcile the current EF model, SQL scripts, and target database; identify the authoritative schema and supported upgrade path.
2. **Clarify business lifecycle semantics:** agree on FNOL, claim, feature, status, close/reopen, and workflow definitions before replacing or extending lifecycle behavior.
3. **Strengthen security controls:** define identity provider, authentication, authorization, claim access, actor attribution, data protection, and financial authority policies.
4. **Rationalize party ownership:** clarify system-of-record responsibility across EntityMaster, VendorMaster, claimant snapshots, and policy data.
5. **Strengthen financial integrity:** define ledger/reconciliation, payment lifecycle, reserve consumption point, authority, void/reversal, and audit expectations.
6. **Complete audit and history coverage:** define which business events must be attributable and queryable across claim, feature, payment, reserve, workflow, and correspondence.
7. **Align operational modules:** decide the intended operating model for workflow assignment, letter queue processing, messaging, and reporting before treating existing screens/tables as complete services.
8. **Expand verification:** define SQL Server integration, end-to-end workflow, financial control, authorization, and regression evidence beyond the current InMemory mapping tests.

Sequencing, acceptance criteria, platform choices, and budgets require business and technical owner decisions and are outside this baseline.

## 21. Voice AI Readiness Assessment

### Existing foundation

- The five-step FNOL process already captures structured loss, policy/insured, driver/injury, vehicle, claimant, witness, authority, and property-damage data.
- The current lifecycle supports saving a draft and continuing through human review and the existing completion/claim-number flow.
- `FNOL`, `Vehicles`, `Claimants`, `SubClaims`, `EntityMaster`, and related child records can represent structured FNOL data after it has been reviewed and accepted.

### Missing voice/AI capabilities

No voice-call/session, recording, transcript, speaker-turn, AI summary, extraction confidence, provenance, AI review flag, or human correction domain was found in the reviewed model or scripts. FNOL narrative and reporter fields are not a substitute for source audio, attributed transcript, extraction evidence, or an approval record.

### Readiness conclusion

**Structured downstream intake readiness: Moderate.** Existing FNOL data and draft/complete flows can represent structured facts after human review.

**Voice/AI channel readiness: Low.** The current repository does not implement call capture, transcription, AI extraction, review-state provenance, or recording/transcript lifecycle.

**Human review:** The existing manual review-and-save step is a relevant boundary in the current intake process, but no AI-specific review or acceptance state exists. This assessment does not define an implementation or automated decision authority.

## Requirements Traceability Matrix

The matrix traces baseline SRD requirements and separately identifies capabilities added after the SRD. Evidence links point to the repository assessments; they do not prove deployed operation.

| ID / requirement | Type | Status | Current evidence and variance |
|---|---|---|---|
| FR-3.1.1 - Five-step FNOL wizard | Baseline | Implemented | Five-step flow is present for loss, policy/insured, driver/injury, third parties, and review. See [BusinessCapabilities.md](BusinessCapabilities.md) and [CurrentStateAssessment.md](CurrentStateAssessment.md). |
| FR-3.1.2 - Loss details, reporter, witnesses, authorities, and incident flags | Baseline | Partially Implemented | The current assessment confirms capture of core loss, reporting, witness, authority, and incident data. Exact baseline option lists and required-field semantics are not fully evidenced by the reviewed documents. |
| FR-3.1.3 - Policy search/verification, insured, vehicle and coverage information | Baseline | Partially Implemented | Policy data and a database policy service exist, but mock policy service registration remains and external verification is not established. FNOL keeps policy snapshots without an active policy FK. |
| FR-3.1.4 - Driver, injury scale/details, attorney, passengers | Baseline | Partially Implemented | Driver/injury/passenger/attorney data is captured, but the current persistence model uses text injury severity; the SRD's numeric 1-5 severity contract and all listed fields/options are not evidenced as exact matches. |
| FR-3.1.5 - Third-party types, party/vehicle/injury data, property damage | Baseline | Implemented Differently | Broad third-party/property data is captured, but domain `ThirdParty` data maps into claimant/vehicle/entity records rather than a dedicated ThirdParties table. |
| FR-3.1.6 - Review, draft, feature creation, adjuster/reserve entry, submit and claim number | Baseline | Partially Implemented | Draft, completion, claim-number assignment, feature creation, adjuster and initial reserves are supported. General automatic feature generation for all coverage/claimant combinations is not established. |
| FR-3.2.1 - Search by claim/FNOL/policy/date/status, result actions | Baseline | Partially Implemented | Database-backed FNOL/claim search supports identifiers, policy, loss dates and status. Exact pagination and all quick actions are not established by the current assessments. |
| FR-3.2.2 - Claim detail tabs, including log and communication | Baseline | Implemented Differently | Claim detail contains the primary information areas; log and communication are visual/sample shells without persistent history or messaging. Letter and workflow views are additions. |
| FR-3.2.3 - Feature grid and all listed actions | Baseline | Partially Implemented | Feature data and close/reserve/payment paths exist. Reassign, salvage, subrogation, litigation, arbitration, and negotiation actions are placeholders or incomplete; paid values are not calculated from payments. |
| FR-3.3.1 - Vendor create/edit/search, multiple addresses, payment methods and tax data | Baseline | Partially Implemented | Vendor CRUD/search, address records, and tax fields exist. The SRD's multiple payment-method list is not evidenced; a separate EntityMaster remains alongside VendorMaster. |
| SRD 1.2 - Policy integration and verification | Baseline | Partially Implemented | Policy rows and database policy access exist, but the registered mock interface and external integration uncertainty prevent a full integration claim. |
| SRD 1.2 - Financial tracking of reserves and payments | Baseline | Partially Implemented | Reserve and payment paths exist, but paid reporting, duplicate reserve decrement risk, authority enforcement, reconciliation, and recovery/salvage flows are incomplete. |
| SRD 8.1 - Existing authentication integration | Baseline | Not Implemented | User/password hash data exists, but no application sign-in/authentication flow is evidenced. |
| SRD 8.2 - Role-based and claim-level authorization | Baseline | Not Implemented | Role/group/claim-related user fields are stored, but no authorization enforcement or claim-level permission model was found. |
| SRD 8.3 - Encryption at rest, HTTPS, validation, parameterized access | Baseline | Partially Implemented | HTTPS redirection/HSTS in production, EF-based database access, and selected validation are present. Repository evidence does not establish encryption at rest or universal validation; infrastructure state is unknown. |
| SRD 10 - Testing checklist | Baseline | Partially Implemented | Four focused xUnit facts use EF Core InMemory. The original checklist's broad FNOL, claim inquiry, vendor, and data-integrity scenarios are not covered as a complete suite. |
| Post-baseline: reserve ledger and adjustment | Enhancement | Partially Implemented | Reserve/ReserveHistory and adjustment endpoints exist, but authority and reconciliation safeguards are absent. |
| Post-baseline: payment creation and issue | Enhancement | Partially Implemented | Pending payment and issue paths exist; reserve decrement, authorization, transactionality, void/reversal, and batch processing are incomplete. |
| Post-baseline: letter rules and document generation | Enhancement | Partially Implemented | Rule administration and selected PDF/file paths exist; worker registration, form-data endpoints, and schema naming consistency are incomplete. |
| Post-baseline: workflow engine | Enhancement | Partially Implemented | Versioned definitions, runtime states, decisions, and derived status/health exist; automatic startup, assignment, claim linkage, and faithful status mapping are incomplete. |
| Post-baseline: user administration | Enhancement | Partially Implemented | User/role/group/limit maintenance exists, but authentication and authorization do not. |
| Post-baseline: persistent correspondence | Enhancement | Not Implemented | Communication messages are sample UI and are not persisted or sent; letter mail metadata is not an email/correspondence history. |
| Post-baseline: reporting/dashboard | Enhancement | Partially Implemented | Workflow dashboard counts are database-backed; root claims dashboard is mock-backed and financial paid figures are hardcoded. |
| Post-baseline: Voice AI intake | Future capability | Not Implemented | No call/session, recording, transcript, AI extraction, provenance, or AI/human review persistence or processing was found. Existing FNOL draft structures are reusable for reviewed structured output. |

## Source documents

- [Original Software Requirements Document](../CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md)
- [Current State Assessment](CurrentStateAssessment.md)
- [Implemented Business Capabilities](BusinessCapabilities.md)
- [Database Architecture and Data Model](DatabaseArchitectureAndDataModel.md)
