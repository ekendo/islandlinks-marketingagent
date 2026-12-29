# Marketing Agent

Marketing Agent is an IslandLinks Peer from Your Nerds, LLC. It helps independent
sellers prepare multilingual campaigns, reconcile campaign costs and completed
sales, and measure net profit. Your Nerds is the first customer.

M0 is a design and contract-validation foundation. The MVP uses manual exports
and deterministic channel mocks. Managed selling and commissions on attributable,
completed sales are optional and require a separate agreement.

- [Requirements and roadmap](docs/roadmap.md)
- [Architecture and repository layout](docs/architecture.md)
- [Domain and financial rules](docs/domain.md)
- [Screens and approval lifecycle](docs/workflow.md)
- [Security, testing and release](docs/release.md)
- [Versioned contracts](contracts/README.md)

Run the foundation checks with Python 3.12.

```sh
python3 -m venv .venv
.venv/bin/python -m pip install -r ci/requirements.txt
.venv/bin/python ci/check.py
```

Licensed under [Apache-2.0](LICENSE).

## M1 core checks

Run from the repository root with the versions in `global.json` and
`.node-version`.

```sh
dotnet restore tests/MarketingAgent.Core.Tests --locked-mode
dotnet run --project tests/MarketingAgent.Core.Tests --no-restore
node tests/approval.test.mjs
```

These commands run the core tests. See [ADR 0002](docs/adr/0002-mobile-first-web.md)
for the remaining application and deployment work.

## Start the local API

On Linux install the system SQLite runtime (`libsqlite3-0` on Ubuntu). Use
the pinned .NET SDK in `global.json`. Run from the repository root:

```sh
./scripts/build-json-dependencies.sh
dotnet restore src/MarketingAgent.Api --locked-mode
DatabasePath="$PWD/marketingagent.sqlite" dotnet run --project src/MarketingAgent.Api --no-restore
```

The API listens at `http://127.0.0.1:5088`. Check `/health` and `/ready`.
See [persistence and import](docs/persistence-import.md) for request examples,
the integration test and remaining boundaries.

See [campaign approval and export](docs/campaign-approval-export.md) for
the draft contract, local review and export commands, migration checks
and dependency notice review.

## Run the full local MVP

    docker compose build
    docker compose up -d --wait

Open http://127.0.0.1:5089 on the Docker host. See
[local delivery](docs/local-delivery.md) for offline installation, smoke
tests, backup, restore and rollback.
