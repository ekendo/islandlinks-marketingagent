# ADR 0002 · Mobile-first web delivery

**Status** Accepted.

Use Angular 20 and TypeScript with PrimeNG 20. Keep the PrimeNG Theme Builder
preset in typed configuration owned by the web client. Prefer native form
labels, focus restoration after dialogs, accessible error announcements,
keyboard navigation and WCAG contrast checks. Use phone-first single-column
forms with responsive tablet and desktop layouts. Support en, es, fr, ht,
pt-BR, zh-CN and ar. Map SellReady's zh-Hans-CN to zh-CN explicitly at the
translation boundary. Switch direction at the document level and isolate
currency, SKU and URLs in Arabic. Keep UI and creative language independent.

Use a single coordinated Compose application with the responsive web client,
ASP.NET Core REST API and persistent SQLite and media volumes. Bind local
development to loopback. Keep EF Core migrations in the infrastructure layer.
Use portable database types, transactional writes and path-safe content hashes
to make PostgreSQL a supported later migration. Peer prepares campaigns,
Integrator recommends, and Vendor owns authorized execution. Deploy these
boundaries as one modular application for this milestone. Do not introduce
network connections to advertising vendors or merchant accounts.

After release approval, distribute reviewed versioned GitHub Release assets and
digest-pinned container images. Validate clean repeat builds, restore both
volumes during a smoke test and publish an SBOM and notices with any release.
Native apps, PWA packaging and public hosting are deferred.

## Implementation checkpoint

This PR starts the core with integer settlement calculations and shared approval
digest tests. It does not include the runnable application. Full completion
requires the following, in order:

1. Add API, EF Core SQLite migrations and restart-tested persistence with
   idempotent append-only ledger transactions and validated compensating events.
2. Validate actual SellReady JSON and ZIP fixtures. Implement bounded streaming
   extraction, a file and checksum allowlist, MIME signature verification,
   stable import identity and approved copy/media projection. Drop originals,
   sale data, and unrelated private records. Add manual software products.
3. Add server-validated campaign snapshots covering every approved creative,
   ordered media, targeting, timing and commercial field. Bind actor, timestamp
   and agreement version to the approval record and invalidate it after changes.
   Gate ManualAdapter exports on the current approved digest, including
   checksum manifests and non-executing tracking references.
4. Add the Angular/PrimeNG screens and translations, accessibility and RTL
   checks, locked npm restore and visual and end-to-end pilot tests.
5. Add Dockerfiles, Compose, persistent volumes and restart smoke tests. Run
   independent reproducibility checks, secret and vulnerability scanning,
   dependency licensing, SBOM and third-party notices against real deliverables.

The finance library computes results and re-evaluates cumulative recoveries.
A persistence service must still store append-only deltas, enforce event
idempotency, and reverse prior allocations and commission exactly once. The
2,500 bps cap flags actual deductions without preventing their recording.
Approval of forecast exceptions must be enforced at the service boundary.
An allocation authorization is supplied by the agreement owner. Never use
this calculator to distribute third-party proceeds without verified consent.

The digest helpers implement RFC 8785 serialization for valid Unicode and
integer-valued campaign fields in JavaScript's safe range. Use integer tokens
in incoming JSON. TypeScript operates on already validated data and cannot
recover duplicate members after JSON parsing. Validate raw inbound JSON on
the API and reject duplicate fields before accepting approvals.
