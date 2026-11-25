# Sprint 2A: Coverage Programs Tasks

> Delivery update: see [implemented administration/evaluation scope and validation](../../docs/ClaimsRulesAdministrationImplementationSummary.md). The original checklist below is retained as planning history, not the delivery-status source; production deployment/Windows SSO acceptance remains pending.

## Status and boundaries

Planning backlog only. All unchecked tasks describe **future separately authorized implementation**; no code, migration, SQL/procedure, seed, database access or deployment is performed now.

References: [design](../../docs/CoverageProgramsAdministration.md), [module specification](coverage-programs-spec.md), [module data model](coverage-programs-data-model.md), [parent tasks](tasks.md).

Scope: Coverage Programs Create/Edit/Expire/History and required production controls. Rule editors/publication, FNOL binding, reserve/limit amounts and payment behavior are explicitly outside Sprint 2A.

## A. Approving the module contract

- [ ] **2A-A1** Approve the six example codes and jurisdiction/use/TLC class/capacity definitions; confirm they are not implicit aliases or programme inheritance. Map CP-001-004, CP-022.
- [ ] **2A-A2** Approve five capability declarations and validation: independent split/CSL, NY PIP, explicit TLC APIP classification, OBEL; no dollar defaults or whole-rule-family disable flags. Depends: A1. Map CP-020-024.
- [ ] **2A-A3** Approve immutable identity/classification/start, date/time-zone/status contract, and expiry-only-shortening/no-reactivation scope. Depends: A1. Map CP-010-015.
- [ ] **2A-A4** Approve trusted actor/server viewer/admin policies, antiforgery, audit retention and audited database-writer integration. No client actor, UI-only role check or public fallback. Map CP-030-035, CP-042.
- [ ] **2A-A5** Approve catalogue-only production gate and defer parent full-rule/financial dependencies until runtime integration. Depends: A2-A4. Obtain separate implementation/deployment authorization.

**Gate A:** owner-approved contract and authorization. Unresolved capability/legal classification or absent identity integration is a blocker, not assumed data.

## B. Future discovery and schema planning

- [ ] **2A-B1** Under separate environment authorization, inventory target schema/writers/permissions, CoverageProgram/RuleHistory name collisions, deployment history and supported schema-evolution tooling. Depends: Gate A.
- [ ] **2A-B2** Profile existing catalogue data if present: IDs, normalized-code conflicts, dates, capabilities, attribution/history; approve explicit exception/import representation. No name-derived coverage. Depends: B1.
- [ ] **2A-B3** Approve additive table/check/index/audited-writer/read-permission design, operation guard ordering and rollback. Do not introduce other rule/claim/financial tables. Depends: B2, A4.
- [ ] **2A-B4** Approve optional code manifest with explicit classifications/dates/capabilities and source provenance; do not relabel previous codes silently. Depends: B2, A1-A3.

**Gate B:** verified schema/permission plan and recoverable rollout. Full financial-001 schema repair is not a prerequisite for isolated catalogue administration; it remains mandatory for future financial runtime.

## C. Future database and service implementation

- [ ] **2A-C1** Create reviewed additive program/history schema and mutation/read surfaces through the authorized migration mechanism, retaining preexisting IDs/history. Depends: Gate B.
- [ ] **2A-C2** Implement single audited transactional writer with trusted context, normalized uniqueness, rowversion, immutable fields, capability/date checks, no-op errors, per-program sequence and history append. No duplicate trigger/application history writers. Depends: C1, A4.
- [ ] **2A-C3** Implement actor/operation serialization, canonical hash, identical-result replay and conflict handling, including concurrent lost-response retries. Depends: C2.
- [ ] **2A-C4** Apply application-principal execute/read-only access, deny direct unaudited table DML/delete and history modification, and test deployment-principal separation. Depends: C2.
- [ ] **2A-C5** Implement typed program service/API envelopes, server permissions/antiforgery and exact validation/ProblemDetails/ETag contract; preserve identity across UI/server calls. Depends: C3, C4, external approved identity readiness.
- [ ] **2A-C6** Implement captured-AsOfUtc queries, bounded search/filter/page/history reads, explicit failure propagation and status conversion. Depends: C1, C5.

Evidence: CP-001-035, CP-041-044; CPA-02-17.

## D. Future administration UI

- [ ] **2A-D1** Add Coverage Programs navigation/route only; no executable-rule links, Publish or AutoApply actions. Depends: C5, C6.
- [ ] **2A-D2** Build server-paged list with status/jurisdiction/use/capability filters, explicit expired visibility and distinct loading/error/empty states. Depends: D1.
- [ ] **2A-D3** Build Create/Edit forms with five explicit capability declarations, immutable field locking, required new reasons and bounded accessible validation. Both split/CSL can be selected. Depends: D1, A2-A3.
- [ ] **2A-D4** Build ExpireNow/future-date confirmation, programme-versus-policy warning and stale-concurrency reload/diff flow. No backdating, expiry extension or reactivation. Depends: D3, C5.
- [ ] **2A-D5** Build details/history with current audit metadata, paged event sequences and before/after diff; show all four rule families NotConfigured. No Delete action. Depends: D2-D4, C6.

Evidence: CP-040-046; CPA-07-13, CPA-16-19.

## E. Future tests and operational acceptance

- [ ] **2A-E1** Add focused validation/status/time-zone unit tests and exact capability dependency/no-op cases. Depends: C2, C6.
- [ ] **2A-E2** Run SQL Server tests for unique codes after expiry, rollback, immutable history, direct-write/delete restrictions, rowversion races and operation replay serialization. Depends: C3-C4.
- [ ] **2A-E3** Run API permission/antiforgery/overposting/ProblemDetails/paging/ETag tests using the approved trusted actor contract. Depends: C5-C6.
- [ ] **2A-E4** Run accessible UI Create/Edit/Expire/History and failure/stale-state tests; prove no feature/reserve/payment/rule-set writes. Depends: D5.
- [ ] **2A-E5** Run CPA-01 through CPA-20; add forward-compatible immutable-version fixture without creating runtime-rule modules. Record exact outputs and database-principal evidence. Depends: E1-E4.
- [ ] **2A-E6** Rehearse additive deployment, optional import and non-destructive rollback in an authorized environment. Preserve all existing claim/financial data and catalogue history. Depends: E5, B4 if importing.
- [ ] **2A-E7** Obtain owner acceptance, audit retention/monitoring evidence, representative paging/load measurements and identity/permission release approval. Numeric performance SLOs require agreed volumes before release. Depends: E6.

## F. Future controlled release

- [ ] **2A-F1** Enable module UI/API for approved administrators/viewers after acceptance; keep runtime readiness NotConfigured and do not change existing FNOL/claim/payment flows. Depends: E7.
- [ ] **2A-F2** Monitor mutation/history parity, failed writer calls, concurrency conflicts and denied access; investigate every unexplained unlogged/duplicate write. Depends: F1.
- [ ] **2A-F3** Exercise disable-mutations rollback without dropping schema, deleting seeds, altering expiry/history or restoring unaudited DML. Depends: F1.

**Sprint 2A completion:** all four program actions work through the audited authorized writer; CPA-01-20 pass; no physical-delete or unaudited-update application path exists; five capabilities and four future rule families are represented without activating claims logic.

## Deferred follow-on work

Future sprints add policy/form selectors, immutable complete rule-set versions and independent publisher approval, rule-family editors, actual numeric coverage/reserve settings, Basic/APIP/OBEL legal eligibility, FNOL/claim bindings and financial capacity controls. They depend on parent initiative/financial readiness, not on the existence of an administratively Active programme.
