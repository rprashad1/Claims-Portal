# Sprint 2B: Auto Feature Rules Tasks

> Delivery update: [administration and evaluation only](../../docs/ClaimsRulesAdministrationImplementationSummary.md) is implemented. This larger automatic-feature backlog remains future; automatic save/apply, release, exposure and financial-isolation tasks must not be marked complete based on this slice.

## Status and scope

All tasks are future, separately authorized implementation work. This deliverable creates no code, migrations, SQL, seeds or deployments.

References: [plan](../../docs/AutoFeatureRulesImplementationPlan.md), [specification](auto-feature-rules-spec.md), [model](auto-feature-rules-data-model.md). Focus exclusively on Feature Creation Rules; no reserve-template, coverage-limit or payment-validation implementation.

Dependencies below are prerequisites, not just list order. Sprint 2A is not assumed implemented.

## A. Approving the feature-only contract

- [ ] **2B-A1** Confirm Sprint 2A programme identities/capabilities, shared history, trusted identity and viewer/editor/reviewer/apply permissions are implemented/verified before release.
- [ ] **2B-A2** Approve the complete matrix, canonical PIP compatibility mapping, supported programmes, physical-cause confirmation, owner/driver/passenger rules and policy-presence verification source. No numerical coverage decisions. Depends: A1.
- [ ] **2B-A3** Approve feature-family release versus parent full-manifest refinement, independent review and effective-loss windows; staged expiry must not masquerade as runtime expiry. Depends: A2.
- [ ] **2B-A4** Approve explicit injury/damage Unknown treatment, incomplete-draft/enabled-completion behavior, unassigned generated-feature baseline and legacy ambiguity review. Depends: A2.
- [ ] **2B-A5** Approve no financial effects on generated creation, unchanged manual reserve behavior, required versus optional nonfinancial initialization and rollout/rollback controls. Depends: A3-A4.

**Gate A:** signed business/architecture scope and separate implementation authorization. Existing programme flags, client actors and legacy role defaults are not verified evidence.

## B. Future discovery and stable facts

- [ ] **2B-B1** Under separate environment authorization, inventory FNOL/claimant/feature schema/writers, policy facts, rule/history names, financial side effects and target migration mechanism. Depends: Gate A.
- [ ] **2B-B2** Profile same-name/role/VIN ambiguity, legacy claimant aliases, missing status/exposure identities, manual feature duplicates and financial references. Produce exceptions, no automatic merges/deletes. Depends: B1.
- [ ] **2B-B3** Design/add approved durable ClaimExposure links and FNOL aggregate concurrency guard; preserve child-replacement behavior except required association/round-trip corrections. Depends: B2.
- [ ] **2B-B4** Round-trip explicit roles/occupancy/owner/item identities and Yes/No/Unknown injury/damage through relevant models, modals, claimant save/reload. Empty optional injury text cannot erase Yes. Depends: B3, A4.
- [ ] **2B-B5** Add confirmed per-insured-vehicle physical-damage cause and minimal trusted programme/coverage-presence evidence. Preserve raw existing cause/weather; no inference from Snow/Wet road. Depends: B4, A2.

**Gate B:** exact save/reload fact/identity equality and no changed existing SubClaim/Reserve/Payment references; uncertain legacy cases excluded from automatic apply.

## C. Future rule/release/evidence persistence

- [ ] **2B-C1** Add approved rule/header/immutable revision/output structures and common audit/effective fields, scoped code uniqueness and restrictive no-delete relationships. Depends: Gate B.
- [ ] **2B-C2** Extend shared RuleHistory and audited writer for staged Create/Edit/Expire, rowversion and operation replay; preserve all existing program audit semantics. Depends: C1, A1.
- [ ] **2B-C3** Add immutable feature-only release/approval/lifecycle manifest contract with program-window serialization; validate exact source revision membership and hashes. Depends: C2, A3.
- [ ] **2B-C4** Add evidence/binding/evaluation/action structures and canonical exposure/coverage uniqueness, preserving long SubClaim identity. No finance tables or dollar fields. Depends: C1, B5.

Evidence: AF-001-016, AF-034-036.

## D. Future pure engine and previews

- [ ] **2B-D1** Implement bounded typed predicates, role/output validity, mandatory coverage-presence guard, all matrix rows and additive union/deduplication. No executable/admin formulas. Depends: C1, B5.
- [ ] **2B-D2** Implement approved feature-release selection by verified programme/loss date, pinned binding resolution and explicit missing/unknown/conflict outcomes. Depends: D1, C3-C4.
- [ ] **2B-D3** Implement physical-damage mutual exclusivity, staged-release completeness validator and synthetic previews/exact output diffs. Depends: D2.
- [ ] **2B-D4** Implement stale input/release/policy/token checks and explainable minimal evaluation results; unauthorized client facts cannot create trust. Depends: D3, C4.

Evidence: AF-020-024; AFB-01-11, AFB-17, AFB-22-24.

## E. Future feature-only save integration

- [ ] **2B-E1** Establish one aggregate save/apply transaction and shared writer concurrency/operation protocol across draft/completed FNOL and dependent child/feature writes. Existing header conversion cannot commit before failed auto-apply. Depends: D4, B3.
- [ ] **2B-E2** Create only missing features/bindings by verified exposure/canonical coverage; allocate unused feature numbers, retain omitted/closed features, return stable IDs and reconcile verified manual matches. Depends: E1.
- [ ] **2B-E3** Separate generated persistence from reserve-seeding/category materialization and monetary workflow effects; no client financial fields accepted. Preserve existing manual reserve setup path without implementing templates or adjusting accounting. Depends: E2, A5.
- [ ] **2B-E4** Implement incomplete-draft/no-partial-auto-set and enabled-completion Ready gate; keep disabled scopes/manual processing explicit, no silent failed-engine fallback. Depends: E3, A4.
- [ ] **2B-E5** Reuse approved nonfinancial initialization only once per genuinely new feature; make required failures visible/transactional or explicitly retry-safe under agreed boundary. Preserve explicit assignment or approved visible unassigned state. Depends: E4, A5.

Evidence: AF-016, AF-025-033; AFB-12-21, AFB-25, AFB-28.

## F. Future administration and FNOL UI

- [ ] **2B-F1** Add Administration -> Claims Rules -> Auto Feature Rules using existing administration workspace; server-authorized search/filter/paging and six required rule functions. Depends: C2, D3.
- [ ] **2B-F2** Add typed Create/Edit/Expire forms, multi-output PIP+BI, cause controls, fresh reasons, effective dates, stale conflicts and immutable-history diffs. Show staged versus released expiry explicitly. Depends: F1.
- [ ] **2B-F3** Add independent feature-release validation/review/approval panel with exact matrix diff, eligible loss windows and no other rule families. Depends: F2, C3.
- [ ] **2B-F4** Add step-5 candidate/existing/pending/blocked preview and output explanations; automatic outputs bypass manual reserve dialog, manual features retain existing UX with verified deduplication. Depends: F3, E5.
- [ ] **2B-F5** Update only directly dependent coverage displays/mappings for Collision/Comprehensive and visible no-financial-setup-on-creation metadata; no limit defaults or financial summary redesign. Depends: F4, A2.

Evidence: AF-034-036; AFB-22, AFB-26-28.

## G. Future testing and release

- [ ] **2B-G1** Add focused unit matrix/Unknown/alias/cause/program/date/union tests; assert exact feature counts and shapes. Depends: D4.
- [ ] **2B-G2** Run SQL Server save/reload/conversion/reference, rollback, parallel apply, operation replay, unique binding and immutable/audited-writer permission cases. Depends: E5, C2-C4.
- [ ] **2B-G3** Prove auto-only creation creates/changes zero reserve/history/payment/template/limit rows and preserves existing monetary values; run manual-reserve regressions separately. Depends: E3, G2.
- [ ] **2B-G4** Run rule administration/release/FNOL API/UI/authorization/antiforgery/accessibility tests and all AFB-01 through AFB-29. Depends: F5, G1-G3.
- [ ] **2B-G5** Rehearse additive migrations/verified legacy mapping and non-destructive rollback in an authorized SQL Server copy. No fabricated facts, approved actors or historical releases. Depends: G4, B2.
- [ ] **2B-G6** Run shadow comparison against approved complete fixtures; resolve every unexplained identity/count or side-effect discrepancy before reviewed auto-apply. Depends: G5.
- [ ] **2B-G7** Approve programme/loss-window pilot, independent release and operational failure/reconciliation monitoring; enable automatic creation only after owner acceptance. Numeric load/paging targets require representative-volume agreement. Depends: G6.
- [ ] **2B-G8** Exercise disabling new generation while retaining bindings/features/history and explicit manual processing; never restore destructive saves or silently hide engine failures. Depends: G7.

**Completion:** correct per-person/per-item matrix outputs, stable identities across saves/conversion, effective audited rule lifecycle, authorized independent release, zero generated financial effects, unchanged manual behavior and all AFB-01-29 passing.

## Deferred work

Reserve templates/setup, coverage amounts/split/CSL enforcement, APIP/OBEL/UM/SUM additions, payment validation/capacity holds, full four-family manifests, financial-feature rebind, policy administration and general party/workflow redesign remain outside Sprint 2B.
