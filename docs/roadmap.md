# Requirements and roadmap

| Milestone | Scope | Acceptance |
|---|---|---|
| M0 | Design, schema and CI | Review diagrams, decisions, synthetic fixtures and positive and negative contract checks. |
| M1 | Seller dashboard, SellReady import, editable creative, approval, manual export, mock eBay, cost and sale ledger | One seller imports a product, prepares and approves its campaign, logs costs and one completed sale, and reconciles net profit and commission. |
| M2 | Manual channel exports and Integrator recommendations | Add Meta, Google Ads, Mercado Ads and Huawei Petal Ads exports and mock capability declarations in that order. Show recommendation evidence with timestamps and disclose incomplete data. |
| M3 | Vendor feasibility and managed selling | Evaluate optional Zernio coverage for Meta and Google Ads first. Verify eBay Inventory/Media and eBay Marketing separately, and keep native adapters replaceable. Review OAuth, consent, agreements, accounting and budget limits before authorizing any real spend. |

The free workflow supports product snapshots, campaign briefs, editable
creative, approvals, export and manual results. A managed-selling agreement is
opt-in and versioned. Commission accrues only on a verified eligible completed
sale with approved attribution. Manual records can reflect real external sales
and costs without connecting a seller account.

Support physical products and software offers. Physical items have shipping
and acquisition inputs. Software offers have fulfillment and optional license
or distribution cost inputs. Both use the same campaign lifecycle.

Pilot with synthetic SellReady SKU SYN-MUG-01. Import the selected product,
draft localized eBay copy, approve the version and manually export it. Enter a
completed USD 25.00 sale, USD 8.00 cost, USD 3.00 fees, USD 4.00 fulfillment
and USD 2.00 attributable campaign cost. With an accepted 10% agreement on
USD 25.00 eligible merchandise revenue, report USD 2.50 commission and USD
5.50 actual net profit. With no agreement, commission is zero. Repeating the
same import and sale must not duplicate records or accrue commission twice.

Third-party service fees are separate actual costs. The synthetic pilot adds a
USD 0.50 provider fee to the original example, reducing USD 5.50 actual net
profit to USD 5.00 and leaving the USD 2.50 commission unchanged. A no-provider
run explicitly records zero service fees. A missing fee leaves profit incomplete.
