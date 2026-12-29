# Local delivery

Docker Engine and Docker Compose v2 are required. The private CI images
target Linux x86-64. Build the source on other supported architectures.

## Build and run

From the source directory:

    docker compose build
    docker compose up -d --wait
    curl -fsS http://127.0.0.1:5089/health
    curl -fsS http://127.0.0.1:5089/ready
    docker compose logs --tail=50
    docker compose stop

Open http://127.0.0.1:5089 on the Docker host. Nginx and the API share
the API container's network namespace. Kestrel still listens on loopback
at port 5088. Nginx preserves Host and the API still requires its local
write header. No CORS policy is enabled. The published port binds to
IPv4 loopback. Keep it local.

With the extracted CI artifact, verify checksums and load the images once
before running offline:

    sha256sum -c SHA256SUMS
    mkdir -p marketing-agent
    tar -xzf marketing-agent-source.tar.gz -C marketing-agent
    gzip -dc marketing-agent-images.tar.gz | docker image load
    cd marketing-agent
    docker compose up -d --wait --no-build --pull never

The browser loads assets from the same origin as the API. The application
uses no external CDN, fonts, analytics or merchant calls at runtime.
SQLite stores projected listing media in the same database in the
customer-data volume, mounted at /data. Keep the Compose project name
stable across upgrades. Set COMPOSE_PROJECT_NAME explicitly when
moving directories.

## Back up, restore and recover an upgrade

Backups include customer data and media. Keep copies on private storage.
The backup uses SQLite's backup command and verifies integrity before
creating the output. It refuses to replace an existing backup file.

    ./scripts/data.sh backup ./marketing-agent.backup
    docker compose stop
    ./scripts/data.sh restore ./marketing-agent.backup
    docker compose up -d --wait

Restore checks SQLite and foreign-key integrity and retains a copy of the
displaced database in the volume. The Settings screen shows these commands.
There is no database restore API. Never restore an untrusted backup or
delete the customer-data volume in an ordinary upgrade.

Before upgrading, read the migration notes, take and verify a backup, and
keep the previous source package and images. Stop both services. Use the
same Compose project and volume. Build or load the new images, then run
docker compose up -d --wait --no-build. Inspect the startup logs and
verify catalog, campaigns and ledger. The API applies EF migrations on
startup. The 1.0.0 release candidate adds nullable sale identity columns and
a uniqueness index. See the [release candidate notes](release-candidate.md)
for legacy behavior and rollback checks.

If the upgrade fails, stop both services. If any post-upgrade writes
occurred, retain a separate backup of the upgraded database before
restoring the pre-upgrade backup. Load the previous images and use the
previous source package with the stable Compose project name. Restore the
pre-upgrade backup and run:

    docker compose up -d --wait --no-build --pull never --force-recreate

Compare a known sale and approved campaign with the pre-upgrade records.
Reconcile any post-upgrade writes separately.

## Manual smoke test

1. Import synthetic SellReady JSON or a manifest-backed ZIP. Select one
   item and keep the source UUID for subsequent exports from that catalog.
   Verify the projected image and listing copy.
2. Add a physical item priced in XAF and an e-book priced in XCD. Confirm
   the prices display with their original currencies and correct precision.
3. Create a campaign with Arabic copy, select images in order and review
   the saved revision. Confirm an unknown input remains unknown and a
   deduction-cap exception requires a reason.
4. Approve and download the ZIP. Verify its tracking reference and
   manifest. Edit and save the title, then check that export requires
   another approval.
5. Record a synthetic sale and partial refund. Compare actual profit and
   commission with the estimate. Check all seven languages and keyboard
   navigation on narrow and wide layouts.
6. Disconnect external network access while keeping loopback available.
   Reopen the app and restart the services. Verify that data survives.
   Try restore in a separate Compose project before using it on live data.

See the [dependency review](delivery-dependency-review.md) for evidence
and public-release decisions.
