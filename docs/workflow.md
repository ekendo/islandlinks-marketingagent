# Screens and approval lifecycle

| Screen | Primary action and required states |
|---|---|
| Dashboard | See campaign states, alerts and estimated or actual results. Include empty, loading and error. |
| Product import | Select a saved SellReady export and view item, ownership and changes. Confirm application. Show duplicate, stale and rejected imports. |
| Campaign editor | Select product, objective, channel, locale and budget. Save draft and track unsaved edits. |
| Creative preview | Edit localized content and view layout and channel requirements. Mark missing localization and invalid assets. |
| Approval review | Inspect exact payload, scope, cap, expiry and currency. Approve, reject or request changes. |
| Export and receipts | Download approved manual file or run mock. Show error, validation and reconciliation states. |
| Performance and sales | Enter dated costs and a completed sale, review evidence, attribution, net profit and earned commission. |
| Settings | Language, tenant roles, retention and agreement status. Include RTL, keyboard navigation and focus checks. |

Draft → In review → Approved for export → Exported → Reconciled → Closed.
Review can be rejected or withdrawn. Errors return to the last confirmed state.
Material edit or expiry invalidates approval and requires a new review.

Manual export approval authorizes file preparation. Future spend approval
requires a separate capability, explicit approver, exact canonical payload,
channel, account, currency, cap, time window and nonce. Confirm authority
and a valid budget reservation atomically before execution. Automation may
pause or stop but cannot raise limits. An expired, missing or changed
approval cannot be executed. A failed or unknown outcome is reconciled
before retry; open reservations stay counted until resolution.

The Vendor gateway rechecks account permissions, channel capability, budget
currency and approval immediately before execution. Any budget or creative
modification invalidates approval, including a budget decrease. Bind a stable
execution key to the approved revision and reserve funds atomically. Reuse the
same key for eligible retries and reconcile the provider's status before
retrying unknown outcomes. Never release an unresolved reservation prematurely.

An independently authenticated emergency pause can block new executions even
if campaign approval or recommendation services are unavailable. Record the
pause request and its provider outcome independently. Where provider pause is
unconfirmed, keep execution blocked and retain open reservations. The pause
path cannot resume campaigns, increase a budget or grant spend permission.
