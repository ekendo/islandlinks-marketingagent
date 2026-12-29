# Architecture

```mermaid
flowchart LR
    User[Seller or approver] --> Web[Angular Peer dashboard]
    Web --> Api[ASP.NET Core REST API]
    Api --> Peer[Peer catalog and campaigns]
    Api --> Ledger[Vendor agreements and ledger]
    Peer --> Contracts[Versioned contracts]
    Input[SellReady selected export] --> Peer
    Peer --> Store[(SQLite MVP)]
    Ledger --> Store
    Peer --> Adapter[Apache-2.0 ManualAdapter and exports]
    Ledger --> Gateway[Isolated IslandLinks Vendor gateway]
    Gateway --> Listing[Marketplace listing adapters]
    Gateway --> Ads[Advertising adapters]
    Events[Approved summaries and performance events] --> Integrator[Integrator recommendations]
    Peer --> Events
    Ledger --> Events
    Integrator --> Api
```

Use a modular monolith initially. HTTP endpoints are thin and depend on
application services. Application services depend on domain rules and ports.
Infrastructure implements storage and adapter ports. The domain has no web,
database, SDK or browser references. Enforce module boundaries with build
references and architecture tests when implementations arrive. SQLite uses
foreign keys, transactions and explicit migrations. An EF Core PostgreSQL
provider is a later deployment option, backed by portability tests for
concurrency, indexes, numeric precision and migration behavior.

- Peer owns campaign workspace, immutable product projections, drafts,
  approval requests and export receipts. SellReady remains inventory authority.
- Integrator reads tenant-scoped aggregates and side-effect-free snapshots.
  Recommendations include data provenance, policy version and explanation.
  Sellers review suggestions before incorporating them into a draft.
- The Apache-2.0 core owns ManualAdapter, campaign preparation, immutable
  approval snapshots, profit calculation, the ledger and exports. The
  separate Vendor gateway owns external authorization, token storage and
  rotation, egress, spend checks, execution, reporting and accounting.
  Vendor writes normalized receipts through core ledger contracts. No token
  crosses into Peer or Integrator. An adapter cannot approve its own payload.

Proposed layout for M1

| Path | Responsibility |
|---|---|
| apps/web/ | Angular responsive client and translations |
| src/MarketingAgent.Api/ | ASP.NET Core REST endpoints under /api/v1 |
| src/MarketingAgent.{Peer,Integrator,Vendor}/ | Bounded modules with explicit interfaces |
| src/MarketingAgent.Infrastructure/ | SQLite migrations, export writers and deterministic mocks |
| tests/ | Domain, integration, contract and accessibility coverage |
| contracts/ | Checked-in versioned JSON Schema and fixtures |
| docs/ | Reviewable architecture and decisions |
| deploy/ | Future local Dockerfiles and Compose configuration |

Adapters declare channel, mode and supported operations. A draft export
request takes an immutable approved creative, channel and locale, and returns
descriptor, digest and status. A deterministic mock never calls a network.
Manual channel design order is eBay, Meta, Google Ads, Mercado Ads and
Huawei Petal Ads. `IMarketplaceListingAdapter` owns listing, inventory and
media capabilities (eBay Inventory/Media). `IAdvertisingAdapter` owns
campaign validation, execution, status, spend and reporting (eBay Marketing).
Never infer advertising permission from listing access.

Zernio is the first optional unified advertising adapter to evaluate for Meta
and Google Ads. Verify applicable API coverage, account access, OAuth grants,
rate limits, pricing and pause/status capabilities in provider documentation
and a sandbox before enabling it. Treat unavailable or unverified capabilities
as disabled. Keep direct native adapters replaceable behind the same port.
The manual core has no paid-service dependency.
Reserve future interfaces for validation, submit with idempotency key, lookup
and pause. Unknown external outcomes require lookup or manual reconciliation.
Channel capabilities and OAuth feasibility require review before implementation.

Use English (en), Spanish (es), French (fr), Haitian Creole (ht), Brazilian
Portuguese (pt-BR), Simplified Chinese (zh-Hans-CN), and Arabic (ar).
Separate UI locale from creative locale. Use Arabic RTL and bidirectional
isolation for prices and identifiers. Saved copy is versioned per locale.
Show fallback visibly and require approval of the exact exported text.
