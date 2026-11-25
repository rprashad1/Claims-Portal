1. Business requirements

1.1 Purpose
The system shall manage claim reserves, payments, payment voids, recoveries, and salvage by claim and claim feature. It shall maintain a complete financial history and enforce reserve-increase approval limits based on user group, coverage, and financial category.



1.2 Financial definitions
The system shall track Expense and Indemnity amounts separately for each claim feature.

Reserve: The current authorized reserve amount.
Net payments: Posted payments less posted voids.(Net Paid = Payments − Voids − Negative Payment Adjustments)

&#x20; Where:

&#x20;    Payments increase Net Paid

&#x20;    Voids reduce Net Paid

&#x20;    Negative payment adjustments reduce Net Paid
Outstanding reserve: Reserve less net payments. Outstanding Reserve represents the unpaid portion of the authorized reserve.Outstanding Reserve = Authorized Reserve − Net Paid

Recoveries: Recoveries represent amounts collected from responsible third parties (such as Subrogation).

Recoveries shall be tracked separately for: Expense Recoveries and Indemnity Recoveries.

Salvage: Salvage Recoveries represent proceeds from damaged property disposition.

Salvage shall be maintained as a distinct transaction type.

Incurred amount: Incurred = Net Paid + Outstanding Reserve − Recoveries − Salvage Recoveries. This formula shall be configurable if organizational accounting standards require modification.



Reserve Management

&#x20; Reserve Setup

&#x20; Authorized users shall be able to create and modify reserves at the claim feature level.



Reserve Categories

Expense Reserve

Indemnity/Loss Reserve



Reserve User Interface

When the user selects the Reserve Setup function, the system shall display:

Claim Feature

Reserve Category

Current Reserve

Reserve Adjustment Amount

Resulting Reserve

Reason

&#x20;Button to Save

Button to Cancel



Reserve Business Rules

Positive values increase reserves.

Negative values decrease reserves.

Reason is mandatory.

Resulting reserve must be displayed before saving.

Cancel shall leave balances unchanged.

All reserve adjustments shall create separate financial transactions.



Reserve Adjustment Validation



The system shall:



Validate user authority limits.

Validate policy limits.

Validate concurrent transactions.

Maintain reserve transaction history.

Prevent modification of posted transactions.



Reserve Approval Workflow

Approval Limits



Approval authority shall be based on:



User Group

Coverage Type

Financial Category (Expense or Indemnity)



Approval limits apply to each individual reserve transaction, not to cumulative reserve balances.



Approval Processing

If a reserve adjustment exceeds a user's authority:

Reserve request shall be submitted for approval.

Reserve balance shall remain unchanged while pending.

Approved requests shall update reserve balances.

Rejected requests shall not update reserve balances.



Reserve Approval Tracking



The system shall capture:



Request Amount

Reason

Requestor

Approval Status

Approver

Approval Date/Time

Comments


A payment reduces outstanding reserve, not the authorized reserve. A void reverses a payment and restores the corresponding outstanding reserve. The system shall display Reserve and Outstanding reserve as separate values to avoid confusion.

1.3 Reserve-increase approval limits
Approval limits shall apply to the amount of each individual reserve-increase transaction, not to the total reserve on the feature. Reserve can be reverse if incorrectly set.

For example, if a feature has a $50,000 reserve target and Group 2’s applicable per-transaction limit is $5,000, a user in Group 2 may post increases of up to $5,000 each, subject to the policy limit and other controls. Ten $5,000 increases could bring the reserve to $50,000.

The system shall determine the applicable per-transaction limit using the user’s group, the claim coverage, and whether the increase is Expense or Indemnity. An increase above that limit shall require approval by the requestor’s supervisor or another configured approver. The increase shall not affect the reserve until approved.

Administrators shall be able to configure approval groups and limits. The system shall record each reserve increase as a separate transaction with its amount, reason, user, date and time, and approval details where applicable.

To prevent users from bypassing approval by splitting a single intended increase into several transactions, the business shall define whether cumulative-increase controls are required—for example, a threshold over a specified period or since the last review. If configured, the system shall route increases that exceed that threshold for approval.

1.4 Payments and voids
Users shall be able to create Expense and Indemnity payments against a claim feature.

A payment shall not exceed the available outstanding reserve unless the configured automatic reserve-increase process permits it.
A payment shall reduce outstanding reserve.
An eligible payment may be voided.
A void shall reverse the payment and restore outstanding reserve. It shall be linked to the original payment and shall not delete or alter it.
A void shall not automatically reverse a separate reserve increase unless the business explicitly configures that behavior.
1.5 Recoveries and salvage
The system shall support Expense and Indemnity recoveries. It shall support salvage as a separate transaction type if required by the organization’s accounting rules.

Recoveries and salvage shall be recorded separately, with their amounts, dates, references, and audit history. Their impact on incurred amounts and policy-limit checks shall follow business-approved rules.

1.6 Automatic reserve increase
Administrators shall be able to turn automatic reserve increase on or off using a configuration toggle and configure the automatic increase amount.

When automatic reserve increase is enabled and a payment exceeds outstanding reserve, the system shall:

Calculate the additional reserve needed to process the payment.
Validate the increase against the configured automatic amount, applicable approval rules, and policy limit.
If all validations pass, post the reserve increase and payment together.
If a validation fails, post neither transaction and submit the reserve request for approval where applicable.
The reserve increase and payment shall be processed atomically: both succeed, or neither is posted.

The business shall define whether the automatic increase amount is the maximum amount added per payment attempt or a fixed amount added each time, and how automatic increases interact with user approval limits.

1.7 Reserve history
The system shall retain a permanent, chronological history of financial activity by claim and feature. Users with appropriate permissions shall be able to view the balance after each transaction.

History shall include:

Transaction date and time
Claim and subclaim/feature
Transaction type: reserve increase, payment, payment void, recovery, or salvage
Financial category: Expense or Indemnity
Amount
Reserve, net payments, and outstanding reserve after the transaction
User or system process that created the transaction
Reason or description
Approval status and approver, where applicable
Link to the original payment for a void
Transactions shall not be deleted or overwritten. Corrections shall be recorded as new transactions.

2. System requirements
2.1 Financial data and calculations
SR-1. The system shall maintain separate Expense and Indemnity balances for each claim feature.

SR-2. The system shall store each financial transaction as an immutable ledger entry with a unique transaction ID.

SR-3. The system shall calculate and display reserve, net payments, outstanding reserve, recoveries, salvage, and incurred using the organization’s approved accounting definitions.

SR-4. The system shall calculate net payments as posted payments less posted voids linked to those payments.

SR-5. The system shall calculate outstanding reserve as reserve less net payments, subject to approved business rules.

SR-6. The system shall identify each transaction by its transaction type and amount; users shall not need to infer its meaning from the amount’s sign alone.

2.2 Reserve increases and approvals
SR-7. The system shall treat each approval limit as the maximum amount of an individual reserve-increase transaction that the user may post without approval.

SR-8. The system shall determine the applicable limit using the user’s group, claim coverage, and Expense or Indemnity category.

SR-9. The system shall allow a user to post an increase at or below the user’s applicable per-transaction limit, subject to the policy limit and other configured controls.

SR-10. The system shall route an increase above the user’s applicable limit to the configured supervisor or approver.

SR-11. The system shall not change the posted reserve while an increase request is pending or rejected.

SR-12. The system shall record the requested increase, reason, requestor, approver, decision, and decision date.

SR-13. Where cumulative-increase controls are configured, the system shall calculate the relevant cumulative amount and route the request for approval when the configured threshold is exceeded.

SR-14. The system shall validate the latest reserve and policy-limit balance when posting an increase, including when multiple users are processing increases concurrently.

2.3 Payment processing and voids
SR-15. The system shall allow authorized users to create Expense and Indemnity payments against a claim feature.

SR-16. Before posting a payment, the system shall validate permissions, claim and feature status, required payment information, payment category, and available outstanding reserve.

SR-17. The system shall reject a payment exceeding outstanding reserve unless the automatic reserve-increase process is enabled and all applicable conditions are satisfied.

SR-18. The system shall post an automatic reserve increase and its related payment together, or post neither.

SR-19. If an automatic increase is disabled or fails validation, the system shall not post the payment and shall provide the applicable next step, such as submitting a reserve request for approval.

SR-20. The system shall prevent a void from exceeding the remaining unvoided amount of the original payment.

SR-21. The system shall record a void as a new ledger entry linked to the original payment; it shall not delete or alter the original entry.

2.4 Administration, history, and access
SR-22. The system shall allow administrators to configure approval groups and per-transaction limits by coverage and Expense or Indemnity category.

SR-23. The system shall allow administrators to configure group membership, supervisor or approver relationships, the automatic-increase toggle, the automatic increase amount, policy-limit rules, and any cumulative-increase controls.

SR-24. The system shall record changes to administrative settings, including the administrator, timestamp, previous value, and new value.

SR-25. The system shall display a chronological financial history by claim and feature, with filters for date range, transaction type, and Expense or Indemnity category.

SR-26. The system shall show reserve, net payments, and outstanding reserve after each transaction.

SR-27. The system shall record who or what created each transaction and when it was created and posted.

SR-28. The system shall restrict payment, reserve, void, recovery, salvage, approval, and administration functions according to configured permissions.

SR-29. The system shall retain financial and approval history according to the organization’s record-retention policy.

3. Approval group example
These limits are maximum amounts for one reserve-increase transaction:

Group	 ||  Coverage	   ||Expense limit per increase	 ||Indemnity limit per increase
Group 1	 ||    BI, PD	   || $500	                 ||$1,000
Group 2	 ||    PIP, APIP   || $300	                 ||$5,000
For example, if a Group 2 user is authorized for Indemnity increases of up to $5,000 per transaction, the user could post ten separate $5,000 increases to reach a $50,000 reserve, provided the policy limit and any configured cumulative-increase controls permit them.

4. Example financial history
This example treats payments as positive amounts and voids as reversals. Reserve remains the authorized amount; outstanding reserve decreases as payments are made.

Date	       ||Claim	||Feature	||TransactionType	          ||Amount	||Reserve  ||Net paid	||Outstanding reserve
01/01/2026     ||C1	||01	        ||Reserve increase Expense        ||$200	||$200	   ||$0	        ||$200
01/10/2026     ||C1	||01	        ||Payment	Expense	          ||$50	        ||$200	   ||$50	||$150
01/15/2026     ||C1	||01	        ||Payment	Expense	          ||$25	        ||$200	   ||$75	||$125
01/15/2026     ||C1	||01	        ||Void payment Expense	          ||$25	        ||$200	   ||$50	||$150



Incurred Amount = Net Paid + Outstanding Reserve − Recoveries - Salvage Recoveries



Here, Net Paid means payments minus voids. “Outstanding reserve” means the remaining expected liability after payments—not the original authorized reserve. This paid-plus-outstanding-reserve approach, less recoveries such as subrogation and salvage, is commonly used for incurred claims costs.
Using your example after the $25 payment is voided:

Reserve: $200
Net paid: $50 ($50 + $25 − $25)
Outstanding reserve: $150
Recoveries and salvage: $0
Incurred: $50 + $150 = $200
One important distinction for your requirements: Reserve + Payment − Recovery − Salvage is not the usual formula if “Payment” means cumulative paid-to-date and “Reserve” means the original authorized reserve. In that case, payments are already reflected in the outstanding reserve, so adding them to the original reserve would double-count. Use net paid + outstanding reserve − recoveries for incurred, and keep authorized reserve as a separate field.



Policy Limits: We will revisit how policy limits is determine from the policy data set

BI limits looks like 100/300
PIP limits looks like 50,000
PD limits looks like 10,000

PIP: The total amount paid on a PIP coverage, subclaim, or feature shall not exceed $50,000.
PD: The total amount paid on a PD coverage, subclaim, or feature shall not exceed $10,000.
BI: The total amount paid on any one BI coverage, subclaim, or feature shall not exceed $100,000. In addition, total payments across the claim’s BI features shall not exceed $300,000.

