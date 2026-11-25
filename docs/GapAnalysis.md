# Claims Platform Gap Analysis

## 1. Purpose and scope

This document compares the implemented Claims Portal described in [ClaimsPlatformBRD_v2.md](ClaimsPlatformBRD_v2.md), [CurrentStateAssessment.md](CurrentStateAssessment.md), [BusinessCapabilities.md](BusinessCapabilities.md), and [DatabaseArchitectureAndDataModel.md](DatabaseArchitectureAndDataModel.md) with representative capabilities expected of a modern insurance claims management platform.

The comparison is a repository-based assessment, not an audit of a deployed environment, legal compliance opinion, or independent market benchmark. Items described as absent are absent from the reviewed application/documentation evidence; infrastructure, external identity providers, database configuration, and operating procedures were not inspected. Where actual production controls may exist outside the repository, the gap is identified as **unverified**, not asserted absent.

Severity describes business/control impact if the gap is real:

- **Critical** - material security or financial-integrity exposure requiring priority validation and control.
- **High** - significant operational, data-integrity, or control weakness.
- **Medium** - meaningful capability or assurance gap with a bounded workaround.
- **Low** - limited impact, primarily documentation or maintainability.

Complexity is a relative delivery estimate, not a calendar estimate:

- **Small** - localized behavior or configuration change.
- **Medium** - coordinated changes across a few layers or a bounded process.
- **Large** - cross-cutting policy, identity, data, migration, integration, or operating-model work.

Dependencies are prerequisites or decisions needed to close the gap. Severity and complexity should be refined with business, security, finance, and operations owners before scheduling.

## 2. Executive summary

The strongest current capability is structured FNOL intake through draft, review, conversion, and claim inquiry. The main risks are that security and financial controls are not enforced in the application evidence, claim and feature lifecycles are only partly coordinated, payment/reserve accounting has a duplicate-decrement risk, and the database schema has no authoritative migration history.

Other material gaps include incomplete reassignment and workflow automation, weakly unified audit attribution, mock-backed dashboard measures, limited SQL Server and end-to-end testing, and letter processing that is only partly active. Voice AI readiness is low at the channel and evidence layer: existing FNOL records can hold structured facts after human review, but no call, transcript, recording, extraction provenance, or AI-review lifecycle is present.

### Highest-priority gaps

1. **SEC-01 / IAM-01: no evidenced authentication and authorization boundary** for claim, user-administration, and financial operations.
2. **FIN-01: reserve availability can be reduced at both payment creation and issue.**
3. **DATA-01: schema evolution is split across manual, conflicting scripts and an empty EF migration.**
4. **AUD-01 / TEST-01: audit coverage is fragmented and the tests do not establish SQL Server or end-to-end control behavior.**
5. **OPS-04: production resilience, monitoring, recovery, and service objectives are not evidenced by the reviewed material.**
6. **VAI-01 / VAI-02: no voice/AI intake artifacts or AI-specific human-review/provenance model exists.**

## 3. Gap inventory

### 3.1 Security gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| SEC-01 | No application sign-in/authentication or authorization requirements were found in startup and endpoint configuration. Administrative, user, workflow, payment, reserve, and claim operations therefore have no repository-evidenced authenticated access boundary. | Critical | Large | Identity-provider decision; user lifecycle and recovery requirements; endpoint/page inventory; role and claim-access policy; trusted principal/actor propagation. | [BRD](ClaimsPlatformBRD_v2.md), [Current State](CurrentStateAssessment.md) |
| SEC-02 | The original security design's role-based and claim-level access is not enforced. Stored roles/groups do not control access to claims or administrative functions. | Critical | Large | SEC-01; role/action matrix; claim ownership/team access rules; authorization test strategy. | [BRD](ClaimsPlatformBRD_v2.md), [Business Capabilities](BusinessCapabilities.md) |
| SEC-03 | Encryption at rest, key management, retention, and infrastructure protections for sensitive identity, injury, contact, and payment data are not demonstrated by the reviewed repository. This is an assurance gap; external platform controls may exist. | High | Large | Data classification; environment/deployment evidence; security and privacy owners; key and retention policies. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| SEC-04 | Some actor/user values are supplied by request data or fixed system values instead of being consistently derived from a trusted identity. | High | Medium | SEC-01; audit and attribution requirements; standard actor identity mapping. | [Current State](CurrentStateAssessment.md), [Data Model](DatabaseArchitectureAndDataModel.md) |

### 3.2 Claims workflow gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| CLM-01 | Claim, FNOL, feature, and workflow status semantics are not aligned. Workflow strings are reduced to a first character for the persisted feature status, and distinct states can collapse to the same code. | High | Large | Approved lifecycle/status glossary; status transition and migration rules; workflow and claim ownership decisions; regression tests. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| CLM-02 | Claim/feature assignment is incomplete: an adjuster can be stored on a feature, but a full work queue, reassignment process, and workflow assignee administration are not evidenced. | High | Large | Role/group policy; workload and assignment rules; user identity; claim access controls; operational ownership. | [Business Capabilities](BusinessCapabilities.md), [BRD](ClaimsPlatformBRD_v2.md) |
| CLM-03 | Close/reopen behavior does not consistently write the feature audit or recalculate the parent FNOL status. Child records are cleared and recreated during saves, which is not a durable change history. | High | Medium | Lifecycle definitions; required audit events; transaction boundaries; expected history/retention. | [Current State](CurrentStateAssessment.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| CLM-04 | Workflow instances are separate from FNOL conversion; automatic workflow creation for every claim is not established, and links to claim/feature records are scalar rather than FK-enforced. | Medium | Large | Approved workflow applicability rules; lifecycle/status design; data relationship strategy; assignment model. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| CLM-05 | The claim detail includes claims-log and communication areas that do not provide persistent activity history or messaging. | Medium | Medium | Business decision on required event history, correspondence channels, retention, and users. | [Business Capabilities](BusinessCapabilities.md), [BRD](ClaimsPlatformBRD_v2.md) |

### 3.3 Financial control gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| FIN-01 | Payment creation and payment issue both reduce reserve availability in the current flow, creating a duplicate-decrement risk for the same payment. | Critical | Medium | Finance-approved reserve consumption point and payment state transitions; idempotency/concurrency expectations; SQL Server integration tests; correction/reconciliation policy for existing records. | [BRD](ClaimsPlatformBRD_v2.md), [Current State](CurrentStateAssessment.md), [Business Capabilities](BusinessCapabilities.md) |
| FIN-02 | User reserve/payment authority limits are stored but not enforced. The reviewed implementation does not establish approval thresholds or separation of duties. | High | Large | Finance authority matrix; identity and role enforcement; approval workflow; audit requirements. | [BRD](ClaimsPlatformBRD_v2.md), [Business Capabilities](BusinessCapabilities.md) |
| FIN-03 | Payment lifecycle controls are incomplete: no active void/reversal or batch/file workflow is evidenced, and creation/issue updates span multiple saves without one identified encompassing transaction. | High | Large | Finance-defined lifecycle and accounting events; transaction/reversal semantics; downstream payment-system integration; reliability tests. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| FIN-04 | Feature financial summaries and reserve/payment ledgers do not have a demonstrated reconciliation invariant. Paid amounts in the claim financial panel are hardcoded to zero. | High | Large | Authoritative financial source-of-truth decision; accounting definitions; reporting requirements; data-quality baseline. | [Current State](CurrentStateAssessment.md), [Business Capabilities](BusinessCapabilities.md), [BRD](ClaimsPlatformBRD_v2.md) |
| FIN-05 | Recovery, salvage, and subrogation have selected aggregate fields or references, but no complete transaction and settlement lifecycle is evidenced. | Medium | Large | Business process definitions; recovery accounting and ownership; external carrier/legal/vendor dependencies. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |

### 3.4 Reporting gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| REP-01 | The root dashboard uses mock claim and adjuster services; its displayed claim totals/recent claims are not a reliable view of persisted claim data. | High | Medium | Metric definitions; database-backed source selection; data freshness expectations; automated result tests. | [Current State](CurrentStateAssessment.md), [Business Capabilities](BusinessCapabilities.md) |
| REP-02 | Paid and total-paid figures in the financial summary are hardcoded rather than calculated from payment records. | High | Medium | FIN-04; approved accounting definitions; payment-to-feature reconciliation. | [Current State](CurrentStateAssessment.md), [BRD](ClaimsPlatformBRD_v2.md) |
| REP-03 | No comprehensive reporting service, report builder, export pipeline, or analytics/data mart is evidenced. Script-defined SQL views do not prove deployed or application use. | Medium | Large | Business reporting catalogue; authoritative data sources; access/security policy; performance and retention expectations. | [Business Capabilities](BusinessCapabilities.md), [Data Model](DatabaseArchitectureAndDataModel.md) |

### 3.5 Audit and compliance gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| AUD-01 | Audit coverage is fragmented across generic, payment, reserve, sub-claim, and workflow tables. The generic `AuditLog` is mapped but no active write path was found; not all transitions are recorded. | High | Large | Audit event catalogue; legal/business retention requirements; actor identity; data ownership; storage/query requirements. | [Current State](CurrentStateAssessment.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| AUD-02 | Event attribution is not consistently tied to a trusted authenticated user; some actor values are caller-provided or fixed/system values. | High | Medium | SEC-01; immutable identity mapping; service-to-service actor conventions; audit controls. | [Current State](CurrentStateAssessment.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| AUD-03 | Retention, deletion, legal hold, privacy request handling, and evidence-chain requirements are not defined or demonstrated in the reviewed materials. This is an unknown-control area, not a finding that a legal obligation has been violated. | High | Large | Jurisdiction and product scope; privacy/legal review; records schedule; infrastructure and file-storage inventory. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| AUD-04 | Generated-document metadata and filesystem assets are separate stores; consistent retention, access, integrity verification, and recovery behavior are not established. | Medium | Medium | Document classification; storage/backup policy; retention; access controls; asset reconciliation requirements. | [Data Model](DatabaseArchitectureAndDataModel.md), [Business Capabilities](BusinessCapabilities.md) |

### 3.6 Testing gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| TEST-01 | The checked-in suite contains a small set of xUnit mapping/service tests using EF Core InMemory. It does not validate SQL Server FK/constraint behavior or the schema scripts. | High | Large | Stable schema baseline; SQL Server test environment; data setup/cleanup policy; CI execution capacity. | [Current State](CurrentStateAssessment.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| TEST-02 | End-to-end tests for authentication/authorization, complete claim lifecycle, close/reopen, payment/reserve accounting, workflow, and letter processing are not evidenced. | High | Large | SEC-01; defined acceptance criteria; test identities and safe fixtures; operational test dependencies. | [Current State](CurrentStateAssessment.md), [BRD](ClaimsPlatformBRD_v2.md) |
| TEST-03 | SRD v1.0 provides a manual testing checklist, but the reviewed test suite does not cover that checklist end-to-end or report systematic coverage against it. | Medium | Medium | Requirements-to-test mapping; agreed supported scope; test data and browser automation environment. | [Original SRD](../CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md), [BRD](ClaimsPlatformBRD_v2.md) |

### 3.7 Data architecture gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| DATA-01 | Schema changes are primarily manual SQL across multiple folders, with duplicate numbering and conflicting historical definitions. The only EF migration is empty, so there is no authoritative, reproducible schema history in EF. | High | Large | Deployed database inventory and backup; script execution history; designated schema owner; migration and release governance. | [Data Model](DatabaseArchitectureAndDataModel.md), [BRD](ClaimsPlatformBRD_v2.md) |
| DATA-02 | Important relationships use scalar IDs and repeated claim numbers without FKs or a demonstrated synchronization rule. Orphan and stale-reference risks span payments, reserves, workflow, claimant/vendor links, and documents. | High | Large | Canonical entity/claim ownership; data profiling; integrity rules; deployment-specific constraint review; migration sequencing. | [Data Model](DatabaseArchitectureAndDataModel.md) |
| DATA-03 | EntityMaster and VendorMaster overlap, while policy and insured information is also snapshotted. Conflicting claimant and EntityMaster SQL definitions differ from current EF shapes. | High | Large | Data ownership decisions; duplicate detection and reconciliation; deployed schema and data profiling; consumer inventory. | [Data Model](DatabaseArchitectureAndDataModel.md) |
| DATA-04 | Letter-rule table spelling varies between EF and SQL; form-data nullability differs between C# and DDL. Other historic column/type/precision differences also require target-database verification. | Medium | Medium | Target database inspection; table/column reconciliation; deployment test; letter-service ownership. | [Data Model](DatabaseArchitectureAndDataModel.md) |
| DATA-05 | Claim is represented by FNOL plus child records rather than a dedicated Claims table; repeated ClaimNumber strings are used across domains. This is an implemented design, but needs explicit ownership and lifecycle rules for modernization. | Medium | Large | Business glossary; claim/incident/feature relationship decisions; consumer and integration inventory. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |

### 3.8 User management gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| USER-01 | User, role, and group maintenance is not connected to an application sign-in or authorization lifecycle. This is the user-management manifestation of SEC-01/SEC-02. | Critical | Large | Identity-provider selection; account lifecycle, provisioning/deprovisioning, credential and recovery policy; security design. | [BRD](ClaimsPlatformBRD_v2.md), [Current State](CurrentStateAssessment.md) |
| USER-02 | Supervisor and monetary authority fields are data only; the payment/reserve paths do not apply them as delegated limits or approval rules. | High | Large | Finance-approved authority matrix; role enforcement; approval and audit model; FIN-02. | [Business Capabilities](BusinessCapabilities.md), [BRD](ClaimsPlatformBRD_v2.md) |
| USER-03 | Assignment groups and supervisor links do not provide an operational claim assignment queue or a complete team workload process. | Medium | Large | Claims assignment policy; user/role model; claim access rules; CLM-02. | [Business Capabilities](BusinessCapabilities.md), [Data Model](DatabaseArchitectureAndDataModel.md) |

### 3.9 Operational readiness gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| OPS-01 | The letter queue can be written and viewed, but its background worker is not registered at startup; form-data endpoints are disabled. | Medium | Medium | Business decision on whether asynchronous processing is required; worker hosting/retry/monitoring model; document storage policy. | [Current State](CurrentStateAssessment.md), [Business Capabilities](BusinessCapabilities.md) |
| OPS-02 | Database-backed and mock service implementations coexist, including the root claims dashboard and policy interfaces. Environment behavior may not represent a consistent system of record. | High | Medium | Environment/service mode inventory; source-of-truth decisions; configuration validation and test coverage. | [Current State](CurrentStateAssessment.md), [BRD](ClaimsPlatformBRD_v2.md) |
| OPS-03 | The SRD deployment example uses a different connection-string key from current startup, and schema setup is not represented by one verified deployment sequence. | Medium | Medium | Configuration inventory; deployment-specific verification; schema baseline; release/runbook ownership. | [Original SRD](../CLAIMS_PORTAL_SOFTWARE_REQUIREMENTS_DOCUMENT.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| OPS-04 | Monitoring, alerting, backup/restore, disaster recovery, availability, capacity, and service-level objectives are not evidenced by the reviewed documents. This is an operational assurance gap, not proof those controls are absent in the hosting environment. | High | Large | Production environment and provider details; business continuity targets; operations/security owners; recovery exercises. | [Current State](CurrentStateAssessment.md), [BRD](ClaimsPlatformBRD_v2.md) |
| OPS-05 | Generated files are stored in the application filesystem while metadata is stored in SQL; deployment portability, backup coordination, access control, and orphan cleanup are not established. | Medium | Medium | Storage ownership; backup/restore and retention policies; file access rules; reconciliation requirements. | [Data Model](DatabaseArchitectureAndDataModel.md), [Business Capabilities](BusinessCapabilities.md) |

### 3.10 Voice AI readiness gaps

| ID | Gap | Severity | Complexity | Dependencies | Evidence |
|---|---|---|---|---|---|
| VAI-01 | There is no voice-call/session, recording, transcript, speaker-turn, or transcription lifecycle in the current application/data model. | High | Large | Business use case and channel boundary; telephony/provider decisions; privacy/legal review; retention and access policy. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |
| VAI-02 | There is no AI extraction provenance, confidence, source-segment linkage, human correction, review/approval state, or uncertainty handling. | High | Large | Human decision authority; review process; data provenance and audit requirements; secure identity model; VAI-01. | [BRD](ClaimsPlatformBRD_v2.md), [Current State](CurrentStateAssessment.md) |
| VAI-03 | Consent, recording notice, data retention, model/vendor handling, and deletion requirements for voice data are not established. No compliance conclusion is possible from repository evidence. | High | Large | Legal/privacy/security decisions; jurisdiction; vendor/data-processing review; records policy; VAI-01. | [BRD](ClaimsPlatformBRD_v2.md) |
| VAI-04 | Existing FNOL records can hold structured intake after review, but are not designed as an evidence store for audio, transcript, extraction history, or AI-human decision lineage. | Medium | Large | Canonical FNOL field mapping; data ownership; provenance model; migration/schema governance. | [BRD](ClaimsPlatformBRD_v2.md), [Data Model](DatabaseArchitectureAndDataModel.md) |

## 4. Recommended modernization roadmap

This roadmap is a recommended dependency order, not a committed schedule. No dates, staffing, budgets, or business approvals were provided. Security and financial risks should be validated immediately while foundational decisions are made.

| Phase | Focus | Main gaps addressed | Dependencies / exit evidence |
|---|---|---|---|
| 0. Validate the baseline | Confirm target environments, deployed schema, script history, external services, existing infrastructure controls, and business-critical processes. Resolve uncertainty before treating repository observations as production facts. | DATA-01, DATA-04, OPS-02, OPS-03, OPS-04, SEC-03, AUD-03 | Environment/database inventory; reviewed schema baseline; service/configuration map; security/operations evidence; named business and technical owners. |
| 1. Establish security and control policy | Decide identity, account lifecycle, roles, claim access, actor attribution, financial authority, data classification, and sensitive-data protections. | SEC-01 to SEC-04, USER-01 to USER-02, AUD-02, FIN-02 | Approved authorization/authority matrix; identity-provider and deployment decisions; acceptance criteria; security and finance sign-off. |
| 2. Contain financial integrity risk | Specify reserve consumption and payment state transitions; verify and correct duplicate reserve decrement behavior; establish transactional/idempotent processing and payment reconciliation expectations. | FIN-01 to FIN-05, REP-02, TEST-02 | Finance-approved accounting rules; database baseline from Phase 0; identity/authority model from Phase 1; SQL Server tests for create/issue/retry/failure cases. |
| 3. Govern lifecycle, data, and audit | Agree claim/feature status semantics, close/reopen outcomes, assignment ownership, workflow applicability, audit events, and canonical party/vendor/policy ownership. Reconcile schema before adopting a controlled evolution path. | CLM-01 to CLM-05, DATA-02 to DATA-05, AUD-01, AUD-03, USER-03 | Business lifecycle and data-owner decisions; deployed-data profiling; retention decisions; upgrade/rollback acceptance; role model from Phase 1. |
| 4. Expand verification and operational assurance | Build SQL Server integration and end-to-end control coverage; establish monitored service behavior, recovery procedures, backup/restore evidence, and consistent configured service implementations. | TEST-01 to TEST-03, OPS-01 to OPS-05, REP-01 to REP-03, AUD-04 | Stable schema and requirements; test SQL Server and CI environment; service-level and recovery targets; operations/storage owners. Critical financial and security tests precede release of related changes. |
| 5. Decide future channels and automation | Decide whether to complete letter queue/correspondence capabilities and define voice AI business, privacy, review, provenance, and acceptance requirements before any pilot is scoped. | Remaining OPS-01, CLM-05, VAI-01 to VAI-04 | Human process owner; privacy/legal/security review; identity/audit foundation; retention and storage policy; measured acceptance criteria. |

### Roadmap ordering notes

- Phase 0 is an evidence gate: repository documentation cannot establish deployed database or infrastructure state.
- Phase 1 is a prerequisite for dependable user attribution, claim access, assignment, approval, and AI human-review identity.
- Phase 2 addresses the most immediate identified financial integrity risk; its behavior should be protected by SQL Server tests before related workflow expansion.
- Phase 3 depends on business decisions about lifecycle, ownership, retention, and audit. Schema changes should follow a verified target baseline.
- Phase 4 is ongoing assurance rather than a one-time feature phase. Operational controls may already exist outside the repository and should be validated before being classified as absent.
- Phase 5 is gated by privacy, security, retention, identity, and human decision authority; the existing FNOL draft flow is only a downstream structured-data foundation.

## 5. Assessment limitations

- The analysis uses repository documents and their code-backed findings; it did not inspect a live database, production settings, cloud/IIS configuration, or operational runbooks.
- Complexity and severity are comparative estimates. They are not estimates in person-days and do not account for the organization's vendor, staffing, procurement, or governance constraints.
- "Modern platform" is used as a capability lens for security, lifecycle, financial control, auditability, data integrity, reporting, testing, operability, and channel readiness. This document does not assert a legal or regulatory checklist.
- Any production control not visible in the reviewed material must be confirmed with its owner before deciding whether it is absent or merely undocumented.

## Source documents

- [Claims Platform BRD v2](ClaimsPlatformBRD_v2.md)
- [Current State Assessment](CurrentStateAssessment.md)
- [Implemented Business Capabilities](BusinessCapabilities.md)
- [Database Architecture and Data Model](DatabaseArchitectureAndDataModel.md)
