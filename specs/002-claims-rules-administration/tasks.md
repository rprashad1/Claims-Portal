# Claims Rules Administration: Future Tasks

## Status and execution boundary

This is a documentation-only backlog for **002-Claims-Rules-Administration**, not an instruction to implement now. All tasks are unchecked future work. No code, migration, SQL script, database inspection, seed publication, or deployment is included in this deliverable.

References: [specification](spec.md), [data model](data-model.md), [design/current-state/NY sources](../../docs/ClaimsRulesAdministration.md).

Dependencies below are actual gates, not merely list order. Identity/access and financial-001 readiness are external prerequisites and are not assumed complete because partial code exists.

## A. Business and legal approval

- [ ] **A1** Approve program codes, jurisdiction/use/form selectors, TLC subclass/capacity, verified policy source, and loss-date/time-zone selection. Scope: CRA-001-006.
- [ ] **A2** Compliance verifies current controlling NY statutes/forms and TLC adopted rules, including March 1, 2026 transition. Distinguish requested 50,000 Basic + 150,000 APIP policy program from current 100,000 TLC floor; approve policy-transition/layer interpretation. Scope: CRA-030-035. Depends: A1.
- [ ] **A3** Approve the complete person/property feature matrix, physical-damage cause rules, optional APIP/OBEL/UM/SUM prerequisites, and review-required outcomes. Scope: CRA-010-016. Depends: A1, A2.
- [ ] **A4** Finance/Claims approve indemnity and expense amounts per coverage, category mapping, zero-default treatment, and explicit reserve-estimate exception terms. Scope: CRA-020-024. Depends: A1.
- [ ] **A5** Approve split/CSL pool membership, mixed injury/death nested-cap semantics, expense erosion, benefit sublimits, UM/SUM elections/offsets, and eligible limit restorations. Scope: CRA-030-048. Depends: A2.
- [ ] **A6** Approve canonical payment allocations, approval-time coverage/reserve holds, cancellation/void/reversal dependencies, Basic/APIP explicit split behavior, and rebind controls. Scope: CRA-040-049. Depends: A5 and external financial-001 decisions.
- [ ] **A7** Approve trusted actor source, editor/publisher separation, server permissions, audit retention/legal holds, and operational rule ownership. Scope: CRA-053-057. Independent of financial schema development.

**Gate A:** signed Claims/Finance/Compliance decision records; unapproved program variants remain inactive. Missing current legal/form confirmation cannot be replaced with cached FAQ assumptions.

## B. Read-only discovery and readiness (future authorization required)

- [ ] **B1** Inventory deployed schema/procedures/triggers/writers, rule-related existing infrastructure, and release versions. Verify the documented ReserveHistory model/schema mismatch is resolved before relying on issue events. Depends: Gate A and separate authorization for environment inspection.
- [ ] **B2** Profile stable SubClaim ownership, duplicate feature/setup rows, recreated claimant/property mappings, unallocated payments, financial/paid-history completeness, and currency. Depends: B1.
- [ ] **B3** Design/approve durable exposure round-trip and verified legacy mappings; preserve existing SubClaim/Reserve/Payment identities and numbers. Uncertain matches require an exception queue, never name-only merges. Depends: B2, A3.
- [ ] **B4** Confirm financial-001 atomic posting/availability/restoration/reconciliation contract and trusted actor/server access-control readiness. Produce explicit blocked dependencies where absent. Depends: A6, A7, B1.
- [ ] **B5** Approve physical schema/constraints/indexes and rollout compatibility plan from the logical model, including effective interval validation and capacity lock ordering. Depends: B2, B3, B4.

**Gate B:** reconciled evidence, safe identity mappings, compatible financial schema, and approved implementation/release scope. No DDL or implementation before separate authorization.

## C. Configuration and audit persistence (later implementation)

- [ ] **C1** Add approved program/version/rule/typed-condition/four-payload structures and common audit/effective fields. Published copies must be self-contained. Depends: Gate B.
- [ ] **C2** Add restrictive references, draft rowversion, immutable publication hashes, no physical-delete paths, and append-only RuleHistory. Depends: C1, A7.
- [ ] **C3** Implement independent approval, serialized publication/interval checks, prospective retirement, and source lineage. Published payload cannot be edited. Depends: C2.
- [ ] **C4** Add exposure/coverage/pool snapshots, feature bindings, evaluation/check evidence, and scoped uniqueness. Depends: C1, B3.
- [ ] **C5** Add constrained capacity events/projection with existing Payment/ReserveHistory references; no new accounting ledger. Depends: C4, B4, A6.

Evidence: CRA-001-006, CRA-012-013, CRA-052, CRA-054-058; future SQL Server tests AT-04, AT-20-24.

## D. Deterministic engine and simulation

- [ ] **D1** Implement allowlisted fact/operator/check catalog and bounded typed grammar; preserve unknown/false distinctions and reject executable expressions. Depends: C1, A3, A5.
- [ ] **D2** Implement version selection, pinning, immutable-version cache, input/hash staleness checks, and explainable result/check shapes. Depends: D1, C3, C4.
- [ ] **D3** Implement additive feature union/deduplication, exclusive reserve/limit priority, conjunctive payment rules, and explicit conflicts/no-match outcomes. Depends: D1.
- [ ] **D4** Implement publication completeness/overlap/type/dependency-cycle validators and deterministic side-effect-free simulations/diffs. Depends: D2, D3, C3.
- [ ] **D5** Add approved synthetic NY/TLC/commercial configuration fixtures only after business/legal sign-off. Requested $200,000 TLC and current regulatory floors remain distinct fixtures. Depends: D4, A2-A6.

Evidence: CRA-010, CRA-030-035, CRA-050-052, CRA-056; AT-01-03, AT-19, AT-21, AT-23.

## E. FNOL and reserve integration

- [ ] **E1** Integrate stable exposure keys into existing intake/save contracts while preserving UI-local versus persisted feature identity and wizard behavior. Depends: C4, B3.
- [ ] **E2** Add candidate preview/explanations at existing review boundary; unknown facts permit draft save but block auto-apply. Keep manual additions under identical rules. Depends: E1, D2-D4.
- [ ] **E3** Implement atomic/idempotent new-feature/binding and both-category template setup via the financial posting contract, including explicit zero setup and complete audit. No best-effort successful fallback. Depends: E2, B4, A4.
- [ ] **E4** Verify retries, reorder, omission, completed saves, conversion, and template publication do not recreate persisted features or reset financial values. Depends: E3.
- [ ] **E5** Implement approved whole-occurrence rebind/impact review with immutable history and no implicit limit reduction or removal. Depends: C5, D2, E4, A6.

Evidence: CRA-004-005, CRA-011-024; AT-01-05, AT-18, AT-20, AT-23.

## F. Coverage/payment controls

- [ ] **F1** Implement verified split/person/occurrence/CSL/layer scope resolution and charge allocation, including inside/outside-limit expense and claim-level allocation guards. Depends: C5, D3, A5, B4.
- [ ] **F2** Integrate advisory entry checks and authoritative approval holds across capacity and reserve domains. Holds are not paid or outstanding-reserve changes. Depends: F1, A6, external availability/authorization readiness.
- [ ] **F3** Integrate issue revalidation and canonical one-time financial posting, replacing own hold atomically under ordered shared-scope locks. Check current coverage decision and authority at issue. Depends: F2, B4.
- [ ] **F4** Add Basic/APIP exhaustion, explicit boundary split messages, OBEL elections/benefit prerequisites, and SUM/offset review checks. Depends: F1, A2, A5, F3.
- [ ] **F5** Integrate cancellation/release and permitted linked limit restorations with financial-001 reversal contracts; Basic reversal after APIP usage raises a dependency exception. Depends: F2-F4, A6.
- [ ] **F6** Add independent capacity-to-payment/ledger reconciliation and observable failure/blocked-attempt evidence. Unknown legacy data blocks affected automation rather than assuming zero. Depends: F3-F5.

Evidence: CRA-040-049, CRA-055, CRA-058; AT-06-18, AT-23-24.

## G. Administration and operational UI

- [ ] **G1** Add Claims Rules Administration navigation and Coverage Programs/version workspace with shared filters and server-enforced viewer/editor/publisher controls. Depends: C3, A7, external access-control readiness.
- [ ] **G2** Add Feature Creation Rules and Reserve Templates editors with typed conditions, both reserve amounts, dates/reasons, validation, and simulation. Depends: G1, D4, A4.
- [ ] **G3** Add Coverage Limits editor with numeric split/CSL/layer structures, regulatory versus policy labels, member pools, expense terms, and legal/form source evidence. Depends: G1, D4, A5.
- [ ] **G4** Add Payment Validation Rules editor showing target scopes/stages and immutable mandatory controls. Depends: G1, D4, F1.
- [ ] **G5** Add Rule History, before/after diffs, independent approval/publication/retirement, and restricted decision drill-through. No Delete action. Depends: G1-G4, C2.
- [ ] **G6** Add FNOL candidate and payment capacity/exhaustion explanations, accessible field/error summaries, stale-edit conflicts, and paged history. Depends: E2, F4, G5.

Evidence: CRA-053-057; AT-21-23 and end-to-end workflow acceptance.

## H. Validation and controlled release

- [ ] **H1** Implement focused unit cases for matrix, type/unknown/priority/cycle behavior and exact amount/date boundaries. Depends: D5; expand with E/F behavior as available.
- [ ] **H2** Run SQL Server integration cases for shared-scope concurrency, unique feature/setup/event keys, complete rollback, restrictive FKs, hold replacement, and history immutability. Depends: C2-C5, E3, F5.
- [ ] **H3** Run all specification AT-01 through AT-24, plus server permission and accessible admin/FNOL/payment UI tests. Record exact outputs, no proxy-only assertions. Depends: H1, H2, G6.
- [ ] **H4** Run approved production-like legacy conversion/reconciliation rehearsals without fabricated dates/policy limits or ambiguous remapping. Depends: B2-B4, E5, F6, separate environment authorization.
- [ ] **H5** Run shadow evaluation against approved expected cases; classify every unexplained discrepancy and prove no changed financial behavior in shadow mode. Depends: H3, H4.
- [ ] **H6** Obtain Claims/Finance/Compliance operational sign-off and approved latency/load/retention/runbook evidence. Depends: H5, A7.
- [ ] **H7** Enable a program-scoped reviewed-candidate pilot, then explicitly authorize auto-apply/financial enforcement. Monitor exception rate, capacity contention, audit failures, and reconciliation. Depends: H6.
- [ ] **H8** Exercise rollback by disabling new automatic application for the affected program while retaining pinned versions, existing audit/financial evidence, and safe controlled manual processing. Do not restore hardcoded amount bypasses or delete data. Depends: H7.

**Completion gate:** all accepted rules have legal/business provenance, every acceptance case passes, no unexplained reconciliation variance remains for enabled scopes, server controls are enforced, and rollback preserves claim identities and accounting evidence.

## Deliverable traceability

| Requested content | Design location | Future task groups |
|---|---|---|
| Current / future state | [Design sections 2-3](../../docs/ClaimsRulesAdministration.md#2-evidence-and-current-state) | A, B, E |
| Database design | [Data model](data-model.md) | B, C |
| UI design | [Design section 9](../../docs/ClaimsRulesAdministration.md#9-administration-ui-design) | G |
| Rule engine | [Design section 4](../../docs/ClaimsRulesAdministration.md#4-rule-engine-design) | D, E, F |
| Reserve defaults | [Design section 5](../../docs/ClaimsRulesAdministration.md#5-reserve-template-design) | A4, E3 |
| Audit | [Design section 10](../../docs/ClaimsRulesAdministration.md#10-audit-design) | A7, C2-C3, G5 |
| NY / TLC support | [Design section 6](../../docs/ClaimsRulesAdministration.md#6-ny-and-tlc-rules-support) | A2-A5, D5, F4 |
| Payment / shared limits | [Design section 7](../../docs/ClaimsRulesAdministration.md#7-coverage-limits-and-payment-validation) | F |
| Testing / release | [Specification acceptance strategy](spec.md#acceptance-and-test-strategy) | H |
