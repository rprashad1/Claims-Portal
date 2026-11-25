# Claims Portal - Database Architecture and Data Model

## Assessment scope and evidence

This is a repository-level reverse engineering assessment, not a connection to or inspection of a deployed database. It records behavior visible in the current EF model, application code, SQL scripts, and existing project documentation. It does not assert which scripts have been run in any environment.

Evidence labels used below:

- **EF** - a `DbSet` and table mapping/key are present in `Data/ClaimsPortalDbContext.cs`.
- **SQL** - a repository SQL script creates, alters, or constrains the table.
- **App** - application code reads or writes the data.
- **Historical/conditional** - a script is optional, duplicates another script, alters a table it does not create, or describes an intermediate schema. Treat the state as deployment-dependent.

Confidence is **High** where the current code or explicit DDL is direct evidence; **Medium** where multiple scripts or code and DDL disagree; and **Low** where a table or behavior is only implied by an external dependency or historical script. The related [CurrentStateAssessment.md](CurrentStateAssessment.md) and [BusinessCapabilities.md](BusinessCapabilities.md) provide the application and capability context.

## 1. Executive summary

Claims Portal uses a SQL Server database accessed primarily through EF Core. The active persistence model contains 38 mapped tables grouped around FNOL and claims, party/address records, vendors, user administration, payments/reserves, workflow, and letter generation. The persisted claim aggregate is centered on `FNOL`: it stores the claim number and status, while `SubClaims` holds claim features. There is no separate `Claims` entity/table in the active EF model.

The code uses a mixture of relational master/detail records, scalar identifier references, and denormalized snapshots. Explicit EF relationships cover only a subset of the relationships described by SQL scripts. Schema evolution is chiefly manual SQL; the only checked-in EF migration is an empty baseline-style migration. Multiple duplicated, conditional, and conflicting scripts mean the deployed schema cannot be inferred from this repository alone.

**Core domains:** FNOL/claim/feature, people and addresses, vendors, reserve and payment, workflow, letter generation, and users/roles/groups.

**Observed design patterns:** EF Core `DbContext` with Fluent mappings, SQL Server identity keys, SQL-managed FKs and indexes, denormalized claim-number and party snapshots, explicit history/audit tables for some domains, and file-system storage for generated letters.

**Strengths:** an identifiable FNOL-centered record, broad intake capture, reusable party/address records, feature-level financial fields, separate payment/reserve ledgers, versioned workflow structures, and asynchronous database services.

**Major risks:** uncertain schema drift, duplicate party/vendor representations, a mismatch between some EF shapes and SQL DDL, missing or unenforced relational references, no application authentication/authorization boundary, incomplete financial transaction/reconciliation structures, and operational modules whose persistence schema exists without an active end-to-end process.

## 2. Database technology

| Area | Observed implementation |
|---|---|
| Database platform | SQL Server. **High confidence** for the application's configured provider and scripts; no deployed server/database was inspected. |
| ORM | Entity Framework Core; the project targets .NET 10 and references EF Core 10. |
| DbContext | `ClaimsPortalDbContext`, with table names and primary keys configured in `Data/ClaimsPortalDbContext.cs`. Many persistence classes are declared in that file; `LetterGenFormData` and user models are separate. |
| Context lifetime | Startup registers `AddDbContextFactory<ClaimsPortalDbContext>` with `UseSqlServer` and a scoped context created from that factory. Services use the context and, in some cases, the factory for independent contexts. |
| Connection | `Program.cs` reads the `ClaimsConnection` connection-string name through configuration. The actual connection string, secrets, server, and environment-specific database are not assessed here. |
| EF relationships | Fluent `HasOne` mappings explicitly configure Vehicle, SubClaim, and Claimant to FNOL; AddressMaster to EntityMaster; and VendorAddress to VendorMaster. Other DDL-defined references are not equivalently configured as EF navigations/relationships in the inspected model. |
| Decimal precision | Several monetary properties are explicitly configured as `decimal(18,2)`; SQL scripts also define financial columns at `decimal(18,2)` or, in older core schema, `decimal(15,2)`. |
| Migration strategy | Manual scripts are the primary schema evolution mechanism: numbered scripts in `Database/`, letter-related scripts in `sql/`, and workflow DDL in `scripts/`. The sole EF migration, `20260206_AddUserModule`, has empty `Up` and `Down` methods. |
| SQL objects | Scripts define tables, indexes, constraints, sequences, stored procedures, and views. They are not represented by a complete EF migration history. |
| Test provider | The database-service tests use EF Core InMemory, not SQL Server. They do not prove that the SQL scripts and EF mappings agree on a deployed schema. |

### Existing database-related tests

The .NET 10 test project includes xUnit, MSTest, EF Core InMemory, and Coverlet packages. The checked-in test methods use xUnit `[Fact]`; the small set of tests focuses on selected FNOL/policy, entity/address, vehicle, and claimant mapping behaviors. The file named `DatabaseClaimServiceIntegrationTests.cs` uses EF Core InMemory, so it is not a SQL Server integration test. These tests do not validate SQL script ordering, SQL Server constraints, or the deployed schema.

### Non-table SQL objects

The initial and alternate schema scripts define claim/FNOL number sequences, stored procedures, and views, including `FNOLSequence`, `ClaimNumberSequence`, `SubClaimFeatureSequence`, `sp_CreateFNOL`, `sp_FinalizeClaim`, `v_FNOLSummary`, `v_EntityWithAddress`, and `v_SubClaimFinancials`. Alternate claimant scripts also define `vw_ClaimantDetails`, `vw_SubClaimWithClaimant`, `vw_ClaimantFullDetails`, `vw_SubClaimWithEntity`, and entity/claimant stored procedures. The payment script includes an example payment procedure. These objects are SQL-script evidence; the active application paths examined primarily use EF queries and service/API code, and repository presence does not establish that the objects exist in a target database.

## 3. Entity inventory

The inventory distinguishes the 38 tables mapped by the current DbContext from tables created only by SQL scripts. For script-only relationships, an FK is listed only where a script explicitly defines it. A scalar field or a comment saying “FK” is not itself proof of a database constraint.

### FNOL and claims

| Table | Purpose; primary key; major fields | Foreign keys / business function |
|---|---|---|
| `LookupCodes` (EF, SQL) | Reference values. PK `LookupCodeId`; `RecordType`, `RecordCode`, description, status, sort order, comments, audit fields. | No material FK. SQL has a uniqueness rule for record type/code. Lookup and display values used by intake and claim operations. |
| `Policies` (EF, SQL) | Policy data available to the application. PK `PolicyId`; policy number, insured entity ID, policy type, effective/expiration dates, status, audit fields. | `InsuredEntityId` is scalar; no active EF relationship. FNOL's policy number is a string reference/snapshot, not an active FK. |
| `FNOL` (EF, SQL) | FNOL and persisted claim header. PK `FnolId`; FNOL number, claim number, policy number and policy snapshot, insured contact/identity/address, loss facts, reporter details, status and timestamps. | Original DDL contained a policy FK, but `003_Vehicles_SchemaUpdates.sql` explicitly drops it because policy is external. `ReportedByEntityId` is scalar. Claim header and draft/open/closed lifecycle. |
| `SubClaims` (EF, SQL) | Claim feature/sub-claim. PK `SubClaimId`; `FnolId`, claim/feature numbers, claimant name/type/entity ID, coverage/limits, adjuster ID/name, status/close-reopen fields, paid/reserve/recovery/reimbursement amounts, subrogation/arbitration references. | SQL FK `FnolId -> FNOL.FnolId`; current EF explicitly maps this relationship. Other person/adjuster IDs are scalar. Feature-level claim and some financial summary data. |
| `Claimants` (EF, SQL) | Claimant and injury details. PK `ClaimantId`; FNOL/claim identifiers, name/type/entity ID, injured-party and injury facts, hospital and physician snapshots, attorney status, vendor IDs, VIN. | Current EF maps `FnolId -> FNOL`. Initial SQL also has `SubClaimId -> SubClaims`, but `SubClaimId` is absent from the current EF class. Entity, attorney, and vendor IDs do not have matching current EF relationships; alternate DDL has different claimant columns. |
| `Vehicles` (EF, SQL) | Insured and third-party vehicles. PK `VehicleId`; `FnolId`, claim number, party/listed flags, VIN, make/model/year/plate, damage/tow/storage/roadworthiness facts, owner/driver entity IDs, third-party insurance details. | SQL and EF FK `FnolId -> FNOL.FnolId`. Owner/driver IDs are scalar, notwithstanding comments describing them as entity references. |
| `AuditLog` (EF, SQL) | Generic field-change/event audit shape. PK `AuditLogId`; table name, record ID, transaction type, field, old/new values, user, time, IP, session. | No FKs by design because `RecordId` is polymorphic. A mapped structure; no active write path was found in the application code searched. |
| `FnolWitnesses` (EF, SQL) | Witness link and statement. PK `FnolWitnessId`; `FnolId`, `EntityId`, statement and creation fields. | SQL FKs to FNOL and EntityMaster. The service creates EntityMaster records for witnesses and links them to an FNOL. |
| `FnolAuthorities` (EF, SQL) | Authorities reported/notified for an FNOL. PK `FnolAuthorityId`; `FnolId`, legacy `EntityId`, optional `VendorId`, authority type, report number, creation fields. | SQL FKs to FNOL and EntityMaster in the original create script. VendorId is added later by SQL without a corresponding FK in that script. |
| `SubClaimAudits` (EF, SQL) | Feature close/reopen or recalculation history. PK `SubClaimAuditId`; sub-claim ID, action/reason/remarks, before/after reserve values, actor and date. | SQL FK to SubClaims. Workflow recalculation writes `StatusRecalc`; direct close/reopen operations do not consistently write this audit table. |
| `FnolPropertyDamages` (EF, SQL) | Property damage associated with an FNOL. PK `FnolPropertyDamageId`; FNOL/claim identifiers, property and owner snapshots, location, damage description, estimate, audit fields. | SQL FK to FNOL. OwnerEntityId is a scalar rather than an observed FK. |

### Claim parties and vendors

| Table | Purpose; primary key; major fields | Foreign keys / business function |
|---|---|---|
| `EntityMaster` (EF, SQL) | General person/business master used by claim parties and legacy vendor records. PK `EntityId`; type/group/party/vendor classification, name/DBA, personal identifiers, contact details, tax/payment flags, status and audit fields. | No outgoing FK in its main DDL. AddressMaster has an FK to it. Used for witnesses and compatibility records for some Vendor Master entries. |
| `AddressMaster` (EF, SQL) | Reusable addresses/contact details for EntityMaster. PK `AddressId`; entity ID, address type, street/unit/city/state/country/postal code, phone/email/status and audit fields. | SQL and EF FK `EntityId -> EntityMaster.EntityId`. |
| `VendorMaster` (EF, SQL) | Dedicated vendor/provider master. PK `VendorId`; vendor type, entity type, name/DBA, tax/contact data, effective dates, payment schedule, attorney/authority fields, status, legacy entity ID and audit fields. | `LegacyEntityId` is scalar. No FK to EntityMaster is defined in the vendor DDL. Vendor search/maintenance and selected intake parties use this master. |
| `VendorAddress` (EF, SQL) | Vendor addresses and address-specific contact information. PK `VendorAddressId`; `VendorId`, address type, street/location, contact details, status and audit fields. | SQL and EF FK `VendorId -> VendorMaster.VendorId`. |

### Financials and payments

| Table | Purpose; primary key; major fields | Foreign keys / business function |
|---|---|---|
| `PaymentCategories` (EF, SQL) | Payment/reserve category reference. PK `CategoryId`; code, name, description, active flag. | Category code is used by reasons, reserves, and payments. SQL defines category references from financial tables. |
| `PaymentReasons` (EF, SQL) | Reason reference grouped under a category. PK `ReasonId`; category, reason code/name/description, active and creation fields. | SQL FK `CategoryId -> PaymentCategories.CategoryId`. |
| `PaymentBreakdowns` (EF, SQL) | Optional line-item type reference. PK `BreakdownId`; reason, breakdown code/name/description, active and creation fields. | SQL FK `ReasonId -> PaymentReasons.ReasonId`. |
| `Payees` (EF, SQL) | Payee master/snapshot source. PK `PayeeId`; entity type/ID, name, address, telephone, active and creation fields. | `EntityId` is explicitly optional and has no FK. SQL initially references this table from payment payee and mailing IDs; the application payment flow also uses party/vendor identifiers and snapshot fields, so those usages must not be assumed equivalent. |
| `Reserves` (EF, SQL) | Current reserve ledger/balance by claim, feature, and category. PK `ReserveId`; claim number, sub-claim ID, category, amount, available balance, currency, active and creation fields. | SQL FK to PaymentCategories. ClaimNumber and SubClaimId are not constrained to FNOL/SubClaims in the inspected DDL. |
| `ReserveHistory` (EF, SQL) | Reserve balance change history. PK `ReserveHistoryId`; reserve ID, change type, amount, balance after, reference ID, notes, actor and date. | SQL FK `ReserveId -> Reserves.ReserveId`; `ReferenceId` is polymorphic and not an FK. |
| `Payments` (EF, SQL) | Payment transaction record. PK `PaymentId`; claim/feature, category/reason, service dates, invoice, 1099, amount/check data, method, body-shop amounts, payee/mailing snapshots, status, actor/timestamps, linked-payment ID. | SQL FKs to category, reason, payee and mail-to Payees in the payment DDL. PaymentBatches FK/column is explicitly removed by `022_Payment_Cleanup.sql`. SubClaimId and LinkedPaymentId are scalar. |
| `PaymentDetails` (EF, SQL) | Payment breakdown lines. PK `PaymentDetailId`; payment, optional breakdown, amount and notes. | SQL FKs to Payments and PaymentBreakdowns; payment FK is defined with cascade delete. |
| `PaymentAudit` (EF, SQL) | Payment action audit. PK `PaymentAuditId`; optional payment ID, action, old/new values, actor and date. | DDL indexes PaymentId but does not define an FK. |
| `PaymentBatches` (SQL history only) | Proposed end-of-day batch. PK `BatchId`; batch date, file name, status and creation fields. | Created in `011_Create_PaymentModule.sql`, but `022_Payment_Cleanup.sql` drops it when that cleanup is applied. Not EF-mapped. |
| `PaymentFiles` (SQL history only) | Proposed generated batch-file metadata. PK `PaymentFileId`; batch ID, filename/path and creation date. | SQL FK to PaymentBatches. Created with the batch model and dropped by `022_Payment_Cleanup.sql`. Not EF-mapped. |

### Workflow

| Table | Purpose; primary key; major fields | Foreign keys / business function |
|---|---|---|
| `WorkflowTemplates` (EF, SQL) | Workflow definition header. PK `TemplateId`; name, claim type, description, active and creation fields. | Parent of versions. |
| `WorkflowVersions` (EF, SQL) | Versioned template definition. PK `VersionId`; template ID, version number, notes, effective date and active flag. | SQL FK to WorkflowTemplates. |
| `WorkflowSteps` (EF, SQL) | Ordered step definition. PK `StepId`; version, key, name/order, responsible role, required/auto-complete, SLA, closure block and status trigger. | SQL FK to WorkflowVersions. |
| `WorkflowInstances` (EF, SQL) | Runtime workflow for claim number and optional sub-claim. PK `InstanceId`; version, claim number, sub-claim ID, status and start/completion times. | SQL FK to WorkflowVersions. ClaimNumber and SubClaimId are not constrained to FNOL/SubClaims. |
| `WorkflowStepInstances` (EF, SQL) | Runtime state/assignment/deadline for a step. PK `StepInstanceId`; instance, step, state, assigned-to, start/completion/due times. | SQL FKs to WorkflowInstances and WorkflowSteps. |
| `CoverageDecisions` (EF, SQL) | Coverage decision associated with a workflow instance. PK `CoverageDecisionId`; instance, decision, reason, actor and date. | SQL FK to WorkflowInstances. |
| `WorkflowAudits` (EF, SQL) | Generic workflow action audit. PK `AuditId`; user, timestamp, action, old/new values and reason. | No FK is defined in the workflow DDL. |

### Letter generation and document data

| Table | Purpose; primary key; major fields | Foreign keys / business function |
|---|---|---|
| `LetterGen_AdminRules` (EF name; SQL naming varies) | Rule criteria and template/mail routing configuration. PK `Id`; coverage, claimant, attorney flag, document/template, mail-to, location, priority, notes and active/audit fields. | The EF mapping names `LetterGen_AdminRules`; a create script renames/creates `LetterGenAdminRules` without the underscore, and other scripts target both spellings. Rule storage and lookup. |
| `LetterGen_GeneratedDocuments` (EF, SQL) | Generated file metadata and optional content. PK GUID `Id`; optional rule, claim/feature references, document/file names, storage provider/path/content, type/size/hash, mail state and creation data. | Generated-document DDL conditionally adds a rule FK only if `LetterGen_AdminRules` exists. ClaimNumber/SubClaimId are not FKs. Files are commonly stored in the filesystem with metadata in SQL. |
| `LetterGen_Queue` (EF, SQL) | Durable request queue for letter generation. PK `QueueId`; claim number, comma-separated selected rule IDs, status/retry/error/host and timestamps. | No FK to FNOL or rules. The conversion service writes queue records; worker registration is disabled in startup. |
| `LetterGen_FormData` (EF, SQL) | Form field values associated by document/claim. PK `Id`; generated-document GUID, claim number, field name/value and creation fields. | No SQL FK to generated documents. The C# `GeneratedDocumentId` is non-nullable while the SQL script defines it nullable. Form-data endpoints are disabled. |

### User administration

| Table | Purpose; primary key; major fields | Foreign keys / business function |
|---|---|---|
| `UserRoles` (EF, SQL) | Role reference. PK `RoleId`; role name and description. | Parent reference for Users. A role record does not itself enforce authorization in the application. |
| `AssignmentGroups` (EF, SQL) | Assignment group reference. PK `GroupId`; group code/name/description. | Parent reference for Users. No persisted group membership join table was found. |
| `Users` (EF, SQL) | User profile and authority-limit data. PK `UserId`; username, password hash, contact, active dates/status, role/group/supervisor IDs, reserve/payment limits, creator/date. | SQL FKs to UserRoles, AssignmentGroups, and self-referencing supervisor. EF explicitly maps role and group relationships; supervisor remains a scalar in the model. The user records are not an active authentication/authorization boundary. |

### Script-only and unresolved table references

- **`MigrationAudit` (SQL-only, conditional):** `020_Add_Missing_ClaimantTypes.sql` creates it if missing, with `MigrationId` PK, script name, details, executor, and timestamp, then inserts a row. It has no EF DbSet.
- **`PaymentBatches` and `PaymentFiles` (historical SQL-only):** created by the payment module script, then explicitly dropped by the later cleanup script if present. Their presence in a database depends on script history.
- **`Claims` (unresolved external/table assumption):** the payment script comments refer to a possible `Claims` table, but it is not created by the reviewed schema scripts or mapped by EF. In current application persistence, the claim number resides on `FNOL`.
- **`ThirdParties` (unresolved conditional reference):** one SQL update script alters it only if it exists. No creation in reviewed scripts and no EF mapping were found. `Models.Claim.ThirdParties` is a domain/UI collection, not evidence of a table.

## 4. Data model analysis

### FNOL

`FNOL` is the primary persisted intake/header row. Draft save creates or updates it, setting status `D`; complete save assigns a claim number when missing and sets status `O`. Policy data and insured details are copied into snapshot fields. The policy number is not an enforced FK because the SQL update and EF comments explicitly remove that relationship. **Confidence: High.**

### Claim

There is no standalone persisted `Claim` table in the current DbContext. The UI/domain `Models.Claim` is mapped by `DatabaseClaimService` to `FNOL` plus related rows. The claim number is stored on `FNOL` and copied onto several child/transaction rows as a convenient identifier. **Confidence: High.**

### Feature / SubClaim

`SubClaims` represents claim features. It belongs to an FNOL through `FnolId`, and stores a feature number, claimant/coverage details, assignment display data, lifecycle fields, and several financial totals/references. SQL enforces the FNOL FK; the EF model also configures it. Adjuster and claimant IDs are not necessarily enforced as relational references. Feature creation can also seed reserve ledger rows through application code. **Confidence: High.**

### Claimant

`Claimants` stores claimant and injury/hospital/attorney snapshots and can reference a shared entity by ID. The current model belongs to FNOL and does not expose a sub-claim ID. Earlier SQL DDL contains `SubClaimId` and a claimant-to-subclaim FK; an alternate 007 schema uses `ClaimId`, `EntityId`, and other fields. This is a material schema evolution conflict. **Confidence: High that the code model is FNOL-linked; Medium for a deployed table shape.**

### Vehicle

`Vehicles` is FNOL-linked and stores vehicle and damage facts, plus owner and driver entity IDs. Those entity IDs are scalar in the current model/DDL; the relationship labels in comments do not establish FK enforcement. VIN is also used as a matching/linking value in domain mapping rather than a normalized vehicle-party relationship. **Confidence: High.**

### Policy

`Policies` is a policy lookup/master shape with policy number, insured entity, type, validity, and status. FNOL stores policy number and a subset of policy and insured information as snapshots. The code and SQL indicate policy may come from an external system; no enforced FNOL-to-Policies relationship remains. **Confidence: High.**

### Vendor

Two representations coexist: `EntityMaster` supports broad person/business party records, while `VendorMaster`/`VendorAddress` holds vendor-specific information. `VendorMaster.LegacyEntityId` supports a legacy bridge, and the claim service may create an EntityMaster compatibility record when a selected vendor lacks one. This can leave duplicate identity/contact data and requires careful interpretation of IDs. **Confidence: High.**

### Reserve

`Reserves` stores category-level amount and available balance keyed by claim number and optional feature ID; `ReserveHistory` records balance changes. The feature also has Expense/Indemnity reserve and paid fields in `SubClaims`. Claim and feature IDs in the reserve table are not FK-constrained in the reviewed DDL. Existing code can create a reserve row from feature values when payment creation finds none. **Confidence: High.**

### Payment

`Payments` stores amount, method/check information, status, party snapshots/IDs, and optional feature/category/reason. `PaymentDetails` stores optional breakdown lines; `PaymentAudit` stores action snapshots. Reserve changes are recorded in `ReserveHistory`. Payment and reserve operations are implemented in minimal API endpoints, not a dedicated payment service. Payment creation and issue each modify available reserve in the current code, creating a duplicate-decrement risk. **Confidence: High.**

### Workflow

Workflow is a separate template/version/step and runtime-instance model. `WorkflowService` derives sub-claim and FNOL statuses from workflow state and coverage decisions. The SQL DDL contains workflow FKs, but the EF model does not configure the equivalent relationships. Workflow's claim number and sub-claim references are scalar, not constrained to the claim tables. The status mapping converts descriptive status strings to the first character of a `char`, which collapses distinct states. **Confidence: High.**

### User

Users reference a role and assignment group, with optional supervisor and per-user monetary limit fields. Passwords are stored as derived hashes by the user-management code. There is no implemented sign-in or authorization enforcement in the application startup/endpoints reviewed; consequently these are user data and administration structures rather than an active security boundary. **Confidence: High.**

## 5. Relationship analysis

### One-to-one

No material one-to-one relationship is explicitly modeled in the current EF configuration or core DDL. Some records may be used operationally as if unique (for example one active reserve per claim/feature/category), but the inspected schema does not establish that as a unique one-to-one constraint.

### One-to-many

- `FNOL -> Vehicles`, `SubClaims`, and `Claimants`: explicit EF relationships; SQL FKs exist.
- `FNOL -> FnolWitnesses`, `FnolAuthorities`, and `FnolPropertyDamages`: SQL FKs; EF relationship configuration is not equivalent in the context.
- `EntityMaster -> AddressMaster`: explicit EF and SQL relationship.
- `VendorMaster -> VendorAddress`: explicit EF and SQL relationship.
- `PaymentCategories -> PaymentReasons`, `Reserves`, and `Payments`: SQL category references.
- `PaymentReasons -> PaymentBreakdowns` and `Payments`: SQL reason references.
- `Reserves -> ReserveHistory`: SQL FK.
- `Payments -> PaymentDetails`: SQL FK with cascade delete.
- `WorkflowTemplates -> WorkflowVersions -> WorkflowSteps`: SQL FKs.
- `WorkflowVersions -> WorkflowInstances`; `WorkflowInstances -> WorkflowStepInstances` and `CoverageDecisions`; `WorkflowSteps -> WorkflowStepInstances`: SQL FKs.
- `UserRoles -> Users`, `AssignmentGroups -> Users`, and supervisor `Users -> Users`: SQL user schema constraints; only role/group are explicitly configured as EF relationships.
- `PaymentBatches -> PaymentFiles` existed in the historical batch schema; both tables are removed by cleanup script 022.

### Many-to-many

No explicit many-to-many association or join table was identified. A workflow step definition can be referenced by multiple step instances and an instance has multiple step instances, but this is a pair of one-to-many relationships, not a direct many-to-many. User group membership is a single nullable group ID on User; there is no user/group junction table. Party/vehicle associations may be represented by domain-level VIN matching or snapshots rather than relational join records.

## 6. Capability-to-table mapping

The mapping follows [BusinessCapabilities.md](BusinessCapabilities.md) and distinguishes persisted data from structures that are only partially used.

| Capability | Supporting tables / data | Implementation note |
|---|---|---|
| First Notice of Loss | `FNOL`, `Policies`, `Vehicles`, `Claimants`, `SubClaims`, `EntityMaster`, `AddressMaster`, `FnolWitnesses`, `FnolAuthorities`, `FnolPropertyDamages`, `LookupCodes`, `VendorMaster`, `VendorAddress` | Drafts and completed intake persist the FNOL and child records. Policy/claimant/vendor references include snapshots and unconstrained scalar IDs. |
| Claims Management | `FNOL`, `SubClaims`, `Claimants`, `Vehicles`, `EntityMaster`, `AddressMaster`, witness/authority/property tables, `SubClaimAudits`, workflow tables | Claim header is FNOL; feature is SubClaim. `AuditLog` is mapped but no active write path was found. |
| Claim Assignment | `SubClaims`, `EntityMaster`, `Users`, `UserRoles`, `AssignmentGroups`, `WorkflowSteps`, `WorkflowStepInstances` | Adjuster ID/name is stored on SubClaims; workflow roles and assigned-to fields are available. No complete assignment queue/reassignment model was found. |
| Reserve Management | `Reserves`, `ReserveHistory`, `PaymentCategories`, `SubClaims` | Reserve ledger and history are used; feature-level reserve fields also remain. Reserve IDs to claim/feature are not constrained in inspected DDL. |
| Financial Management | `SubClaims`, `Reserves`, `ReserveHistory`, `Payments`, `PaymentDetails`, `PaymentAudit`, `PaymentCategories`, `PaymentReasons`, `PaymentBreakdowns` | Captures some financial totals and transaction detail. Recoveries/salvage/subrogation lack complete dedicated transaction ledgers. |
| Payments | `Payments`, `PaymentDetails`, `PaymentAudit`, `PaymentCategories`, `PaymentReasons`, `PaymentBreakdowns`, `Payees`, `Reserves`, `ReserveHistory`, `SubClaims`, plus party/vendor tables | Payment entry and issue endpoints exist. `PaymentBatches`/`PaymentFiles` are historical SQL-only structures dropped by cleanup. |
| Document Management | `LetterGen_AdminRules`, `LetterGen_GeneratedDocuments`, `LetterGen_Queue`, `LetterGen_FormData`; file-system templates and generated files | Metadata/rules and some PDF generation are implemented; queue worker is not registered at startup; form-data endpoints are disabled. |
| Correspondence | `LetterGen_AdminRules`, `LetterGen_Queue`, `LetterGen_GeneratedDocuments`; claim number and party snapshot fields | Supports letter-related generation and delivery metadata only. No general message, email, call, or correspondence-history table was found. |
| User Administration | `Users`, `UserRoles`, `AssignmentGroups` | User maintenance data and limits exist. No authentication/authorization use of these rows was found. |
| Reporting | `FNOL`, `SubClaims`, financial and workflow tables; script-defined views such as `v_FNOLSummary` and `v_SubClaimFinancials` | There is no dedicated reporting data mart or report-fact schema. Some views appear only in SQL scripts; current dashboard/report use is not evidence that these deployed SQL views exist. |

## 7. Data ownership analysis

| Business record | Master/system-of-record in this codebase | Child/supporting data | Confidence and caveat |
|---|---|---|---|
| FNOL | `FNOL` | Vehicles, Claimants, SubClaims, witnesses, authorities, property damage, EntityMaster/AddressMaster | High; draft and completion service writes this header. |
| Claim | `FNOL` row carrying ClaimNumber and status | SubClaims/features and FNOL child records | High; no separate Claims DbSet/table. |
| Feature/SubClaim | `SubClaims` | SubClaimAudits, Reserves, ReserveHistory, Payments, workflow rows | High; linked to FNOL by FK. |
| Claimant | `Claimants` for claim-specific injury/role details | EntityMaster and AddressMaster; vendor IDs for hospital/attorney | High for app model; exact deployed columns uncertain due conflicting scripts. |
| Vehicle | `Vehicles` for FNOL-specific vehicle facts | EntityMaster IDs for owner/driver, plus claimant VIN association | High; party relationships are partly scalar/VIN-based. |
| Policy | `Policies` when locally available; policy snapshots on `FNOL` | FNOL policy number/effective dates/status and insured snapshot | Medium; policy is described as external and the FNOL FK is dropped. |
| Vendor | `VendorMaster` | `VendorAddress`; optional legacy EntityMaster via `LegacyEntityId` | High; EntityMaster remains a parallel legacy/general party store. |
| Reserve | `Reserves` | `ReserveHistory`; SubClaims reserve summary values | High; no unique constraint was observed to guarantee one active reserve per claim/feature/category. |
| Payment | `Payments` | PaymentDetails, PaymentAudit, ReserveHistory, party/payee snapshots | High; payment references to Payees/party records have inconsistent semantics. |
| Workflow | `WorkflowTemplates` for definitions; `WorkflowInstances` for runtime state | Versions, steps, step instances, decisions, audits | High; separate from claim lifecycle persistence and only linked by scalar identifiers. |
| Letter generation | `LetterGen_AdminRules` for rules; `LetterGen_GeneratedDocuments` for document metadata | Queue, optional form data, template and generated files on filesystem | Medium; table-name discrepancy and worker/endpoint disablement affect active use. |
| User administration | `Users` | `UserRoles`, `AssignmentGroups`, optional self supervisor | High for stored data; not a functioning authentication/authorization system. |

## 8. Claim data lifecycle

The following describes the current service flow, not a guaranteed atomic database transaction.

1. **Draft FNOL:** `DatabaseClaimService` creates or updates an `FNOL` row, assigns/uses an FNOL number, stores policy/insured/loss snapshots, and sets `FnolStatus = 'D'`.
2. **Draft child persistence:** existing child records for the FNOL are removed and recreated for the saved intake state. This includes vehicles, claimants, witnesses, authorities, property damage, and sub-claims; related entity/address records can also be created.
3. **Completed FNOL / claim number:** `SaveCompleteFnolAsync` assigns a claim number if absent, sets the FNOL status to `'O'`, saves the FNOL row, clears existing related child rows, and persists the current child data again.
4. **Feature/SubClaim:** each feature is stored in `SubClaims`, linked to the FNOL. Feature financial values are stored there; application code may also materialize Expense and Indemnity reserve rows and setup history.
5. **Reserve:** `Reserves` stores category amount and available balance; `ReserveHistory` stores setup/adjustment/payment references.
6. **Payment:** payment creation writes `Payments`, optional `PaymentDetails`, `PaymentAudit`, and reserve history/balance changes. Payment issue later changes payment status and also adjusts reserve availability in the current implementation.
7. **Closure:** feature close/reopen code updates feature status and closure fields, but the reviewed service methods do not consistently write the close/reopen audit record or recalculate the parent FNOL. The separate workflow service may recalculate a feature and FNOL status when invoked, but workflow instances are not automatically established by every claim conversion.

Important relationships: `FNOL.FnolId` is the declared parent for the core intake child tables and `SubClaims.FnolId`; many downstream tables instead carry `ClaimNumber` and/or `SubClaimId` as scalar values with no FK. Multiple `SaveChangesAsync` calls and child delete/recreate behavior mean that the entire lifecycle is not shown as one explicit transaction.

## 9. Financial data architecture

### Reserves and reserve history

`Reserves` records category-specific `Amount` and `Available` balances, optionally associated with a claim and feature. `ReserveHistory` records change type, amount, balance after, optional reference, notes, and actor/time. Feature-level Expense and Indemnity reserve/paid values also live on `SubClaims`, so the data model has both a summary representation and a ledger representation. No database uniqueness constraint for one active reserve per claim/sub-claim/category was identified.

### Payments and details

`Payments` stores transaction values and status, while payee/mailing names and addresses are also stored as snapshots. `PaymentDetails` stores optional breakdown lines, and `PaymentAudit` stores old/new action data. The SQL payment module originally constrained category, reason, payee and mail-to values; the later cleanup removes batch support. The current application passes party/vendor identifiers through payment fields in ways that do not consistently match the Payees FK semantics in the original DDL.

### Recoveries, salvage, and subrogation

- `SubClaims` has aggregate `Recoveries` and `Reimbursement` values and subrogation/arbitration file and adjuster fields.
- No dedicated recovery transaction, salvage transaction, or subrogation ledger table was found.
- The current EF persistence `SubClaim` class does not include a salvage reserve property. Other UI/domain shapes or old documentation mentioning salvage do not prove a persisted financial transaction.
- Payment categories/reasons and payment transaction records do not by themselves establish recovery, salvage, or subrogation processing.

### Incomplete or risky financial structures

- Financial totals can be duplicated across SubClaims and the Reserve ledger; the repository does not establish a single reconciliation invariant.
- Payment create and issue both decrement reserve availability in the current endpoint flow.
- Reserves and payments reference claims/features by scalar identifiers rather than FK constraints.
- User limit fields are stored but not enforced in reserve/payment operations.
- Payment audit and reserve history writes occur in several saves; no single encompassing transaction was identified for all payment state changes.
- `PaymentBatches` and `PaymentFiles` were explicitly removed by SQL cleanup, and no active batch/file payment workflow is present.

## 10. Workflow data architecture

The SQL DDL establishes this model:

```text
WorkflowTemplates
  -> WorkflowVersions
       -> WorkflowSteps
       -> WorkflowInstances
            -> WorkflowStepInstances
            -> CoverageDecisions
WorkflowAudits (standalone audit records)
```

Templates classify workflows by claim type. Versions provide effective/version metadata. Steps define ordering, responsible role text, required/automatic completion flags, SLA days, closure blocking, and a status trigger. Runtime instances store claim number and optional sub-claim ID. Step instances store state, assignee text and due dates; coverage decisions store decision, reason, actor and time.

`WorkflowService` derives feature status from the latest coverage decision and earliest incomplete required step, and can derive FNOL status from sub-claim states. It also computes a basic health value from due dates. The SQL script defines relationships among workflow definition/runtime tables, but not a relational FK from instances to FNOL/SubClaims. EF does not configure the DDL relationships as explicit model relationships. `WorkflowAudits` has no FK and an audit row is not automatically equivalent to every workflow state transition.

The status service maps descriptive names such as `CoverageApproved` or `CoverageDenied` to the first character of a `char` feature status; this collapses distinct states. The workflow schema therefore provides more detail than the legacy persisted status field can represent. Workflow is separately invoked and is not proven to be automatically created for every claim.

## 11. Document and letter data model

| Structure | State in repository |
|---|---|
| Letter rules | Database-backed `LetterGen_AdminRules` model and admin flows exist, with a legacy JSON configuration store also registered. SQL scripts disagree on table spelling: the EF mapping uses an underscore; the create/rename script ultimately creates `LetterGenAdminRules` without one; related scripts target both names. |
| Letter queue | `LetterGen_Queue` stores claim, selected rule IDs as comma-separated text, state, retries, errors and host. Claim conversion writes queue rows. `LetterGenerationWorker` exists but `AddHostedService` is commented out in `Program.cs`. |
| Generated documents | `LetterGen_GeneratedDocuments` stores metadata and optional content. Current code writes generated document metadata and saves files in the application filesystem. Claim and feature identifiers are not relational FKs. |
| Template storage | Templates are HTML files under the application web root; generated PDFs/files are stored in the `GeneratedLetters` directory. The SQL schema stores file paths and optional bytes but does not make filesystem assets transactional with database metadata. |
| Form data | `LetterGen_FormData` stores field name/value records. Its SQL `GeneratedDocumentId` is nullable while the C# property is non-nullable. The associated form-data extraction/load/save/flatten/upload endpoints are explicitly disabled, so the table is not evidence of an active form-data workflow. |

The queue, generated-document metadata, filesystem storage, and manual/selected generation paths are partly active. Background queue processing is not active at startup. The generated-document rule FK is conditional in SQL and checks the underscored table name, adding another point of sensitivity to the rule-table naming discrepancy.

## 12. Security data model

### Stored

- `Users`: username, PBKDF2-derived password hash, contact/status dates, role/group IDs, supervisor ID, reserve/payment authority limit fields.
- `UserRoles`: role name and description.
- `AssignmentGroups`: group code/name/description.
- SQL user DDL defines FKs from Users to roles/groups and a self-reference to a supervisor. EF maps role and group relationships; SupervisorUserId is scalar.

### Implemented versus enforced

User creation/update and hash generation are present. The reviewed startup and route code do not configure a sign-in/authentication scheme, authorization policies, or endpoint authorization requirements. Therefore user role, assignment-group, supervisor, and authority-limit fields are **stored but not established as enforced access or financial controls**. A password hash is not proof of an implemented authentication system.

Claim, party, policy, and payment records include sensitive personal, contact, identity, and financial data. The code-level review found no field-level encryption configuration. This does not establish whether SQL Server, storage, network, or hosting infrastructure provides encryption or access controls; those deployment facts were not inspected.

## 13. Entity relationship summary

Textual ERD (solid relationships are supported by explicit EF or SQL FKs; parenthetical scalar references are not necessarily constrained):

```text
FNOL (claim header and claim number)
 +-- Vehicles
 +-- SubClaims (features)
 |    +-- SubClaimAudits
 |    +-- (Reserves by ClaimNumber/SubClaimId)
 |    |    +-- ReserveHistory
 |    +-- (Payments by ClaimNumber/SubClaimId)
 |         +-- PaymentDetails
 |         +-- PaymentAudit
 +-- Claimants
 +-- FnolWitnesses ---- EntityMaster ---- AddressMaster
 +-- FnolAuthorities -- EntityMaster
 +-- FnolPropertyDamages
 +-- (PolicyNumber snapshot/reference) ---- Policies [no active FK]

EntityMaster
 +-- AddressMaster
 +-- (legacy/compatibility relation) VendorMaster.LegacyEntityId [scalar]

VendorMaster
 +-- VendorAddress
 +-- (selected claim party IDs) Claimants / FnolAuthorities [scalar]

PaymentCategories
 +-- PaymentReasons
 |    +-- PaymentBreakdowns
 +-- Reserves
 +-- Payments

WorkflowTemplates
 +-- WorkflowVersions
      +-- WorkflowSteps
      |    +-- WorkflowStepInstances
      +-- WorkflowInstances
           +-- WorkflowStepInstances
           +-- CoverageDecisions

UserRoles --------+
AssignmentGroups -+-- Users -- (SupervisorUserId self-reference)

LetterGen_AdminRules -- (conditional RuleId reference) LetterGen_GeneratedDocuments
LetterGen_Queue [claim number, no FK]
LetterGen_FormData [document GUID, no FK]
```

## 14. Redundant or legacy structures

| Finding | Evidence and assessment |
|---|---|
| Claim versus FNOL | The application domain has a `Claim` object, but the current persistence model has no `Claims` DbSet/table. `FNOL` stores ClaimNumber and status. Payment SQL comments that assume a `Claims` table are not supported by the active EF model. |
| EntityMaster versus VendorMaster | Both persist party/vendor-like identity and contact data. VendorMaster has `LegacyEntityId`; services create compatibility EntityMaster rows for vendor-backed authority entries. Duplicate/parallel records are a current design characteristic. |
| Competing claimant schemas | Initial SQL uses `FnolId` and `SubClaimId`; the 007 alternate script uses `ClaimId`, `EntityId`, and a different set of injury/address columns; the current EF claimant class uses `FnolId`, `ClaimantEntityId`, and vendor IDs but no SubClaimId. Applying a script to an already-created database may skip creation without reconciling columns. |
| Competing EntityMaster/AddressMaster schemas | Initial DDL uses BIGINT IDs and the current `EntityMaster` shape; alternate 007 DDL uses INT keys and materially different columns. The guard checks only whether the table exists, not whether its schema matches the active model. |
| Letter rule table spelling | EF maps `LetterGen_AdminRules`; SQL create/rename, generated-document FK, and follow-up scripts do not consistently use the same spelling. This is a schema and runtime compatibility risk, not merely a naming preference. |
| Payment batch/file tables | SQL 011 creates both; SQL 022 explicitly drops both and removes `Payments.BatchId`. They are historical/disabled structures after cleanup, not active EF entities. |
| MigrationAudit | Created conditionally by claimant-type normalization SQL and absent from EF. It is an optional script execution log, not a uniform migration system. |
| ThirdParties | A script conditionally adds a column if the table already exists. The reviewed repo has no creation or EF mapping for this table; domain/UI `ThirdParty` is not a persisted entity. |
| Generic AuditLog | The table and EF DbSet exist, but no `AuditLogs.Add` call was found in the application service/endpoint search. Separate payment, sub-claim, and workflow audit tables have more specific usage. |
| Payees | The table/model exists, but payment fields also carry name/address snapshots and current payment-party selection can reference claim/vendor IDs. The Payees FK design and observed ID semantics are not fully aligned. |
| Duplicate script numbering / alternate scripts | `Database/` contains repeated prefixes (008, 010, 011, 018), plus separately located `sql/` and `scripts/` DDL. This makes filenames alone insufficient to infer a unique schema version or execution order. |
| Disabled or unused letter structures | Queue and form-data tables exist, but the queue worker is unregistered and form-data endpoints are disabled. These tables are partially implemented rather than proof of a continuously operating pipeline. |

`PaymentBatches` and `PaymentFiles` are explicitly described as unused/no-data in cleanup script 022. Other table use statements above are based on application code search and should be treated as repository evidence, not proof that no external client uses a table.

## 15. Data integrity review

### Foreign-key coverage

- Core parent-child relationships for vehicles, sub-claims, claimants, addresses, and vendors are represented by SQL FKs and several are explicit in EF.
- Witness, authority, property-damage, user, payment, reserve-history, and workflow constraints are mostly expressed in SQL scripts rather than complete EF relationship configuration.
- ClaimNumber, SubClaimId, claimant/entity IDs, adjuster IDs, vendor IDs, workflow claim references, generated-document claim references, and polymorphic audit references are frequently scalar or snapshot fields without FKs.
- The original Claimants-to-SubClaims FK refers to a column missing from the current EF model; alternate claimant DDL differs further.
- Reserve and payment data may retain orphan claim/feature identifiers because those references are not constrained in reviewed DDL.

### Duplication and consistency

- FNOL stores policy and insured snapshots while Policies and EntityMaster/VendorMaster also store master data.
- Claim number is repeated on child, financial, workflow and document rows; there is no FK enforcing synchronization with the FNOL claim number.
- EntityMaster and VendorMaster overlap, with an optional legacy ID but no database constraint or evidenced universal deduplication rule.
- SubClaims financial summaries overlap with reserve/payment ledger data. The repository does not show a comprehensive reconciliation invariant.
- Vehicle-to-owner/driver and claimant-to-vehicle associations can rely on scalar IDs or VIN matching rather than a constrained relationship.

### Audit and transaction integrity

- Audit patterns are fragmented: generic `AuditLog`, `SubClaimAudits`, `PaymentAudit`, `ReserveHistory`, and `WorkflowAudits` have different shapes and coverage.
- `AuditLog` is mapped but no active write path was found. Some close/reopen code does not write `SubClaimAudits`; workflow recalculation does write a status-recalc audit.
- Actor identity is often caller-provided or a fixed/system value and is not consistently tied to an authenticated principal.
- Service operations contain multiple `SaveChangesAsync` calls. Draft updates remove and recreate related records; payment creation/issue updates multiple tables; no encompassing transaction was established in the inspected flows.
- SQL scripts include different precision, nullability, and column definitions over time (for example decimal(15,2) in initial core DDL versus 18,2 elsewhere; current string `CoverageLimits` versus historical decimal). Actual database compatibility must be verified against a target database before deployment decisions.

### Data quality and deployment confidence

- Script ordering is not represented by an authoritative migration manifest. Several scripts are conditional or rerunnable but do not validate the full expected schema.
- The one EF migration is empty, so EF migration history cannot be used to reconstruct the schema.
- The current letter rule table naming mismatch and form-data nullability mismatch can produce runtime/model/schema disagreement.
- No SQL Server integration test in the reviewed test set validates FKs, migrations, stored procedures, indexes, or deployed table shape.
- These are code/script risks, not confirmation that a particular database currently contains bad or orphaned records.

## 16. Architectural strengths

- FNOL is an identifiable parent record with a clear draft-to-open conversion path.
- Child tables separate vehicles, claimants, features, witnesses, authorities, and property-damage records from the FNOL header.
- Shared EntityMaster/AddressMaster records support reusable person/address data, and VendorMaster has vendor-specific fields and addresses.
- Financial data separates current reserve balance, reserve history, payment transaction, payment detail, and payment audit structures.
- Workflow definitions are versioned and separated from runtime instances and step states.
- User, role, and assignment-group records are distinct tables, with supervisor and authority-limit fields available for business context.
- Most tables have explicit primary keys; SQL scripts define useful lookup, date, and status indexes and selected check constraints.
- The EF model and application services provide a concrete code-level source of truth for current application persistence behavior, even though they are not a complete schema migration history.

## 17. Technical debt and risks

1. **Schema drift and uncertain deployment state:** manual scripts, duplicate numbering, conflicting DDL, and an empty EF migration prevent reliable reconstruction of the deployed schema from migration history.
2. **Model/DDL mismatch:** claimant, entity/address, letter-rule, form-data, and financial column definitions vary between scripts and the current EF model.
3. **Partial relational integrity:** many important IDs are scalar and unconstrained; repeated claim numbers and party snapshots can become inconsistent.
4. **Duplicated party ownership:** EntityMaster and VendorMaster represent overlapping business parties with only a partial legacy bridge.
5. **No authentication/authorization enforcement:** user, role, group, and authority-limit data are stored but not shown to gate application operations.
6. **Financial control risk:** payments can decrement reserve availability at both creation and issue; authority limits are not enforced; ledger and feature summaries are not comprehensively reconciled.
7. **Incomplete recovery/salvage processing:** aggregate fields and references exist, but dedicated transaction ledgers and end-to-end processes were not found.
8. **Audit coverage gaps:** generic audit exists without a found write path, actor fields may be caller-supplied, and close/reopen auditing is inconsistent.
9. **Multi-save lifecycle operations:** child replacement and financial updates can be partially persisted if a later save fails; explicit encompassing transaction boundaries were not established.
10. **Workflow state information loss:** the workflow service's descriptive status is reduced to one character in the feature field, conflating materially different states.
11. **Letter processing boundary:** rules/queue/document schema exists, but the worker is disabled at startup and form-data routes are disabled; filesystem files and database metadata are not a single atomic store.
12. **Limited database-specific testing:** EF InMemory tests do not validate SQL Server FK behavior, script application order, constraint names, or model compatibility.
13. **Sensitive-data handling uncertainty:** claim data includes identity and contact information; repository code does not establish field-level encryption, retention, or deployed SQL security controls.

## 18. Voice AI FNOL readiness assessment

This section assesses data fit only. It does not propose an implementation or assert that voice/AI processing exists today.

### A. Existing tables that can be reused unchanged

- **`FNOL`:** suitable for the structured FNOL result after review. It already stores loss facts, narrative, reporting party/method, insured/policy snapshot and status. A draft can be represented by the existing draft status and FNOL number.
- **`Vehicles`:** stores vehicle facts associated with the FNOL.
- **`Claimants`:** stores claim-specific party and injury facts.
- **`SubClaims`:** stores claim features once created through the existing claim process.
- **`Policies`:** can supply policy lookup data where locally available; the code treats policy references as external/snapshot-based.
- **`EntityMaster` / `AddressMaster`:** can represent people and structured addresses already captured during intake.
- **`FnolWitnesses`, `FnolAuthorities`, `FnolPropertyDamages`:** can store the corresponding structured facts when present.

**Assessment:** these tables support structured claim intake data and the existing draft/review/complete lifecycle, but they do not represent voice or AI artifacts.

### B. Existing tables that would likely require extension

- `FNOL` has `LossDescription`, reporter identity/contact, and `ReportingMethod`, but no fields for transcript provenance, per-field extraction confidence, AI/human edits, or review outcome.
- `Claimants` and `Vehicles` hold structured extracted values but do not preserve which utterance/source supplied a value or whether it was confirmed.
- `AuditLog` is generic and is not shown as an active write path; it does not by itself provide a defined conversational review/provenance model.

This is an assessment of absent fields relative to the described voice scenario, not a proposed schema change.

### C. New logical data domains not represented in the current model

- Voice session/call metadata and lifecycle.
- Transcript content, speaker/turn segmentation, and transcription confidence.
- Recording asset reference, consent/retention metadata, and storage provenance.
- Conversation summary and extraction provenance linking candidate facts to transcript segments.
- Human review decisions, corrections, unresolved questions, and approval state.

The `FNOL` narrative could hold a summary but is not a substitute for an attributed transcript or recording record. No voice-session, transcript, recording, AI-summary, or AI-review table/model was found. **Confidence: High for absence from the reviewed EF model and repository scripts; deployment-specific external systems were not inspected.**

## 19. Recommended next documentation

The next documents should consolidate business rules and evidence rather than imply unverified implementation:

- **`ClaimsPlatformBRD.md`:** define business actors and boundaries, terms such as claim/feature/FNOL, lifecycle and status meanings, current operating workflows, decision rights, external systems, data ownership, security/privacy obligations, and traceable business requirements. Distinguish current behavior from desired or policy-defined behavior.
- **`GapAnalysis.md`:** create a traceability matrix from business requirement to current screen/service/table, implementation evidence, status (implemented/partial/schema-only/not found), dependency, and risk. Include the contradictions identified here and mark deployment-dependent questions.
- **Spec-Kit adoption material:** establish a canonical glossary, system boundary, requirements IDs, source-of-truth hierarchy, acceptance evidence, and decision log. Keep observed behavior separate from proposed requirements so generated specifications do not turn historical documentation into presumed functionality.
- **Voice AI initiative documentation:** record the intended call-to-FNOL workflow, human-review boundary, consent and retention assumptions, data provenance needs, exception/uncertainty cases, and mappings to existing FNOL fields. Identify which facts are repository evidence and which require business, legal, privacy, security, or operational confirmation.

These are documentation priorities only; no implementation or schema change is proposed here.
