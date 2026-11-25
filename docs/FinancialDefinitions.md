# Financial Definitions

## Purpose and conventions

These are proposed Phase 1 business definitions for claim-level and feature-level financials. Finance must approve them before implementation or historical conversion. Amounts are currency-specific; examples use USD. Each financial amount belongs to exactly one category and one accounting event. SubClaim-level events roll into the claim once; claim-level events are added separately and are not copied onto every feature.

In the formulas below:

- **Beginning reserve** is outstanding reserve immediately before the period/event.
- **Reserve increase** is a positive change to outstanding reserve.
- **Reserve decrease** is a positive displayed magnitude but a negative ledger change.
- Recovery categories are mutually exclusive. Generic recovery excludes reimbursement, subrogation, and salvage.
- A `MonthEndSnapshot` stores as-of balances, not transaction flows, and is excluded from transaction aggregation.

## Definitions and formulas

| Term | Business definition | Calculation |
|---|---|---|
| **Outstanding Reserve** | The current estimate of future claim loss and expense not yet paid or otherwise released. It is an accounting balance, not the same as available payment authority. | `BeginningOutstandingReserve + SUM(ReserveChangeAmount)` through the effective cutoff. On issuance, reduce outstanding reserve by the approved payment amount in the same posting that records paid, subject to Finance approval. |
| **Available Reserve** | The portion of outstanding reserve still available for new approved payment commitments. Approved commitments reduce available capacity but do not by themselves change outstanding reserve or paid; pending requests do not hold capacity under the recommended Phase 1 rule. | `OutstandingReserve - ApprovedUnissuedCommitments - OtherApprovedEncumbrances`. Finance must approve any alternative hold timing and over-limit behavior. |
| **Net Paid** | Issued payment value recognized to date, net of valid posted payment voids/reversals. Pending, approved, cancelled, and rejected payments are not paid. | `SUM(PaidAmount)` across non-snapshot ledger events. Issue is positive; a valid void reversal is negative. |
| **Recovery** | A non-subrogation, non-salvage, non-reimbursement credit received or recognized against claim cost. A generic recovery is not a catch-all for amounts already classified in another recovery category. | `SUM(RecoveryAmount)` for non-snapshot events; normally positive when received/recognized. |
| **Reimbursement** | A separately identified repayment or reimbursement credit against previously paid or incurred claim costs. It is kept distinct from generic recovery and may not also be recorded as Recovery. | `SUM(ReimbursementAmount)` for non-snapshot events; normally positive when received/recognized. |
| **Subrogation** | A recovery attributed to the insured/carrier's subrogation rights, identified independently from generic recovery, reimbursement, and salvage. | `SUM(SubrogationAmount)` for non-snapshot events; normally positive when received/recognized. |
| **Salvage** | Proceeds or credit attributed to salvage of damaged property, identified independently from other recovery categories. | `SUM(SalvageAmount)` for non-snapshot events; normally positive when received/recognized. |
| **Total Recovery Credits** | All recognized credits applied against incurred cost. Each credit is in exactly one of the four categories above. | `Recovery + Reimbursement + Subrogation + Salvage`. |
| **Net Incurred** | The claim's/feature's remaining expected cost after recognizing net payments and recovery credits. It excludes unrelated policy limits, deductible/offset measures, and pending payment requests unless Finance defines otherwise. | `OutstandingReserve + NetPaid - Recovery - Reimbursement - Subrogation - Salvage`. Equivalently, `OutstandingReserve + NetPaid - TotalRecoveryCredits`. |
| **Month-End Snapshot** | An immutable point-in-time record of financial balances for a claim or feature at the approved accounting-period cutoff. It supports reproducible month-end reporting; it is not an additional posting. | As-of outstanding reserve, net paid, each recovery category, net incurred, and `AccountingPeriod` are calculated from non-snapshot events effective through cutoff. Re-running a period must not create another snapshot for the same scope/currency/period. |
| **Reserve Increase** | An approved change that raises the outstanding future-loss/expense estimate. | `ReserveChangeAmount > 0`; `EndingOutstandingReserve = BeginningOutstandingReserve + ReserveChangeAmount`. |
| **Reserve Decrease** | An approved change that lowers the outstanding future-loss/expense estimate, other than the reserve reduction paired with an issued payment. | `ReserveChangeAmount < 0`; the displayed decrease magnitude is `ABS(ReserveChangeAmount)`. `EndingOutstandingReserve = BeginningOutstandingReserve + ReserveChangeAmount`. |

### Reserve and payment distinction

An approved payment can encumber **Available Reserve** without changing **Outstanding Reserve** or creating a paid ledger entry. When it is issued, the approved commitment is released, the outstanding reserve is reduced, and Net Paid increases in one atomic ledger posting. Thus a payment does not reduce reserve once at creation and again at issue.

If Finance instead defines outstanding reserve as unreleased claim estimate that should not be reduced at payment issue, the accounting event must still post Paid once, but the reserve effect and net-incurred definition must be revised and approved before implementation. This guide recommends the first treatment so payment issue is a reserve-to-paid reclassification and does not inflate incurred.

### Event sign conventions

- Reserve setup/increase: positive `ReserveChangeAmount`.
- Reserve decrease: negative `ReserveChangeAmount`.
- Payment issue: positive `PaidAmount`; negative `ReserveChangeAmount` by the same canonical accounting amount.
- Valid payment void: negative `PaidAmount`; positive `ReserveChangeAmount` reversing the original issue, only if funds/instrument state permits the reversal.
- Recovery/reimbursement/subrogation/salvage receipt: positive amount in one category only. A correction reverses the original category with a negative signed amount and a reference to the original event.
- Snapshot component values are cumulative as of cutoff; do not sum them with transaction rows.

## Worked example

Assume a USD feature starts the month with a $100,000 outstanding reserve:

1. Approved reserve increase: $20,000.
2. Approved reserve decrease: $5,000.
3. Payment approved for $15,000: available capacity is encumbered, but outstanding reserve and paid do not change.
4. Payment issued for $15,000: one ledger row has `PaidAmount = +15,000` and `ReserveChangeAmount = -15,000`.
5. Recognized generic recovery: $3,000; reimbursement: $2,000; subrogation: $4,000; salvage: $1,000.

Calculations:

```text
Ending Outstanding Reserve = 100,000 + 20,000 - 5,000 - 15,000 = 100,000
Net Paid                   = 15,000
Total Recovery Credits     = 3,000 + 2,000 + 4,000 + 1,000 = 10,000
Net Incurred               = 100,000 + 15,000 - 10,000 = 105,000
```

If the approved $15,000 payment is fully voided before funds are disbursed/settled, a second, compensating ledger row has `PaidAmount = -15,000` and `ReserveChangeAmount = +15,000`. The original issue remains. Net paid returns to zero and the reserve is restored. If funds were disbursed and are not returned, the payment must not be marked void merely to reverse accounting; record any later returned funds as an appropriately classified recovery/reimbursement.

If the $15,000 approved payment is the only commitment against the $100,000 reserve:

```text
Available Reserve before approval = 100,000
Available Reserve after approval  = 100,000 - 15,000 = 85,000
Available Reserve after issue     = 85,000
```

At issue, the $15,000 commitment is released while outstanding reserve decreases by $15,000. The availability calculation therefore remains consistent.

## Reporting conventions

- **Claim level:** sum each claim-level event once plus all feature-level events belonging to that claim.
- **SubClaim level:** include only events for that stable `SubClaimId`, plus any explicitly assigned opening/baseline event.
- **Month-end:** report the stored snapshot and validate it against ledger aggregation through the approved cutoff.
- **Date range:** beginning balance is the ending balance immediately before the range; period increases/decreases/paid/recoveries are effective-dated movements in the range; ending balance is beginning plus those movements under the definitions above.
- Never add both a claim total and its feature totals in the same roll-up. Keep currency groups separate.

## Approvals required

Finance must approve reserve availability holds, the canonical payment accounting amount (including `Amount` versus `CheckAmount`), recovery recognition timing, void eligibility after instrument issuance, currency/rounding, and accounting-period cutoff/restatement rules. These definitions are implementation guidance until those decisions are recorded.
