# Domain and accounting

Every record is tenant-scoped. Use opaque UUIDs, UTC instants, immutable
versions and optimistic concurrency. Ledger writes and idempotency receipts
commit atomically. Monetary amounts use integer minor units and a verified
currency exponent. MVP calculations require one currency per settlement.

| Entity | Key fields and constraints |
|---|---|
| ProductProjection | Tenant, source instance, source item ID, source revision, product kind, marketing attributes. Immutable snapshot. No stock writes or authority over availability. |
| Campaign | Product projection reference, objective, participating channel, state, version and owner. |
| Creative | Campaign revision, locale, channel, copy and asset references. Immutable when submitted for approval. |
| Approval | Actor, scope, campaign revision, canonical payload hash, decision, expiration and reason. Append-only. |
| Budget | Currency, cap, period, reservations and actual cost events. Zero spend capability in manual/mock mode. |
| PerformanceObservation | Channel, period, measured values, provenance, verified status and deduplication key. Keep modeled and measured values distinct. |
| Sale | Source, stable external sale/line key, completed timestamp, amounts, evidence and adjustments. |
| Attribution | Sale line, credited campaign, attribution method, evidence and reviewer. One effective award per sale line in MVP. |
| Agreement | Seller, effective dates, disclosed basis and rate in basis points. Explicit opt-in and immutable version. |
| Commission | Sale and agreement version, credited revenue basis, rate, accrued amount and adjustment reference. |

Calculate actual net profit as recognized merchandise revenue plus credited
shipping less refunds, recognized item cost, channel fees, fulfillment, actual
campaign cost, third-party service fees and earned commission. Exclude collected pass-through taxes.
Allocate campaign cost once using a documented allocation rule. Missing
actual costs produce an incomplete result. Forecasts never stand in for
actuals. Round commission half-up to minor units on the eligible sale line
after attribution. Exclude shipping and taxes from the MVP commission basis.
A refund reverses the attributable portion with a linked correction. Record
settlement and payout separately. Pending, canceled, duplicate and unverified
sales never accrue commission.

Do not retry a possibly successful external operation blindly. Use a
tenant-scoped stable retry identity and reconcile against a provider receipt.

Record platform and third-party vendor fees separately from advertising spend,
channel fees and commission. Persist currency, exponent, original amount,
provider invoice or other evidence, allocation and normalized amount. Require
a dated exchange rate and source for cross-currency reporting. Missing or stale
FX or fees make totals incomplete. Preserve original amounts for reconciliation.
Record unavailable metrics as UNKNOWN with reason, source and last-observed time.
UNKNOWN cannot contribute a zero to totals or satisfy a budget check.
