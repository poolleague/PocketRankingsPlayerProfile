# Current release handoff

Verified date: 2026-12-23 (America/New_York)

## Repository state

- Product: Pocket Rankings Player Profile only.
- Working branch: `codex/dotnet10-upgrade` (stacked on `codex/postgres-least-privilege`).
- Version: `0.8.1-development`.
- No Production deployment, DNS record, tag, or GitHub Release exists.
- League was not changed. Tournament producer work is isolated on its separately approved `codex/player-profile-projection-v1` branch.

## Implemented

- Public directory and amateur-oriented player profile layout.
- Stable public UUID plus friendly slug; nullable future Account `PersonId`.
- Many League and Tournament source links per profile, with pending/verified/revoked states.
- Verified-result statistics calculated from active source projections only.
- Player-reported and community-endorsed provenance kept distinct from verified sources.
- Owner, ProfileAdmin, and assigned Player management boundaries.
- Draft/published/hidden lifecycle with required reasons and append-only audit records.
- Strict public Facebook/X URL storage and visitor-initiated embed loading.
- Isolated PostgreSQL schema, Docker network/database/volume, and Development fixtures.
- Complete Account-directed profile erasure, idempotent non-identifying receipts, and keyed rejection of future data for opted-out people.
- Disabled-by-default `/internal/privacy/player-data-erasure` receiver with local verification of the approved short-lived Account signature and exact Player Profile installation binding.
- Disabled-by-default Account sign-in with fixed Account origin, strict correlation cookie, locally verified RS256 issuer/audience/time claims, atomic one-time receipt, verified `PersonId` profile creation/reuse, and revocable product-local session.
- Account handoffs contain only `PersonId`, display name, audience, issuance/expiry, and token ID; Player Profile never receives email or credentials.
- Disabled-by-default Tournament result receiver with registered per-installation public keys, body-bound five-minute RS256 proofs, strict bounded payload validation, and exact event idempotency.
- Exact-PersonId staging before verified Account sign-in, automatic replay after sign-in, verified Tournament source-link creation, and monotonic source-revision result projection. Names and contacts never establish identity.
- Version 0.6.0 adds Production-mode configuration validation, mounted
  independent security/privacy keys, exact trusted proxy/hosts, encrypted
  persistent session key ring, no-host-port Production Compose and
  schema-aware database readiness. No schema changes.

## Intentionally deferred

- Production activation of Account authentication, actual approved persistent
  certificate custody and Account signing/public-key distribution.
- Actual private activation and monitoring of the implemented Account dispatch, signed receipts, bounded retries and exception recovery. The receiver requires the exact Account key, installation, receipt key and private hostname.
- Live Tournament activation, source/key registration, durable key rotation operations, private routing, monitoring, and Production delivery.
- League event contracts/producers and other result/achievement event families.
- Community endorser workflow, moderation tooling, player photo upload, and owner-provided launch symbol.
- Production infrastructure, secrets, backups, DNS, monitoring, and deployment certification.

## Next safe phase

Review the stacked draft candidate and its local Production-mode validation,
then approve exact private Sandbox and live routing, key/certificate custody,
Account privacy dispatch, monitoring and activation. Complete the full
deployment checklist before Production. League remains story-only.

## Validation evidence

- Version 0.6.0 Release tests: 48/48 passed. Encrypted key persistence,
  separate installation discriminators, required cryptographic configuration,
  exact ingress and certificate overlap were tested.
- Local Production-mode HTTPS: HSTS, non-root app, encrypted XML keys,
  no published app/database ports, spoofed HTTPS forwarding rejected from
  an untrusted peer, unlisted host rejected, actual Account handoff and
  existing authorized session preserved after app recreation.
- Database stopped independently: liveness 200, readiness 503, and restart
  restored readiness. A final mode-0600 backup restored with all 500
  projected results from two fixture runs and four migration ledger rows.
- The hardened Tournament worker delivered/applied all 250 signed events
  through private TLS in 125.8 seconds with zero failures on the final
  rebuilt images. Maximum sampled Profile directory response was 23 ms, Account readiness 65 ms and
  Tournament readiness 10 ms. These are local fixture measurements.
- The final 390×844 Profile public-directory Lighthouse run scored 100 on
  Performance, Accessibility, Best Practices and SEO.
- Validated local application image ID: `sha256:00d1d31e98c2f6895106e578d9a257bb3c84451c01739d4399cc444a9ee0122e`.

- Release build: passed with zero warnings.
- Release build and automated tests: 34 passed, zero failed, including Account identity negatives, prior privacy coverage, Tournament body/tenant/expiry signature negatives, schema privacy, exact-PersonId staging/replay, identity conflicts, and malformed required payload fields.
- Version 0.5.0 isolated PostgreSQL 16 validation: migrations 001–004 applied
  and reapplied. Signed events applied to verified accounts, a tampered body
  returned 401, and an unmatched third-place result staged until a verified
  Account sign-in automatically applied it. Owner requeue produced no duplicate
  result. The final 250-event run applied all 250, zero failed, in 125.7 seconds,
  with a maximum sampled directory response of 85 ms while Tournament readiness
  was at most 5 ms.
- Protected custom-format database backup (mode 0600) restored to a separately
  named disposable database, including the migration ledger and projected results.
- Browser: 390px directory and Help had no horizontal overflow. Keyboard
  skip navigation moves focus to main content. After correcting the initial
  contrast, accessible-name and missing-icon findings, the Profile public
  directory scored 100 in Performance, Accessibility, Best Practices and SEO
  on the local Lighthouse audit, including the final rebuilt candidate.
- Known-vulnerability scan: no vulnerable packages reported by configured NuGet sources.
- Browser smoke: directory, public profile, source provenance, and Development access page rendered successfully.
- Security response: CSP and `Referrer-Policy: no-referrer` verified locally.
- Docker Compose rendering: passed with isolated Player Profile resources and loopback binding.
- Docker image/runtime verification: passed after correcting the previously untested notices-file copy and adding PostgreSQL health-gated startup.
- Disposable isolated PostgreSQL stacks proved Account login 302, fixed connect form 200, Player Profile callback 302, authorized management 200, one profile reused across two handoffs, migrations 1–3, hashed receipts/sessions, and data survival after recreate. All test stacks, volumes, and RSA files were removed.
- Launch prerequisites: actual protected certificate/key custody and approved
  persistent signing/public keys remain pending. The minimal runtime image
  emitted a non-fatal optional GSSAPI library warning in earlier validation;
  password-authenticated PostgreSQL remained healthy.

## 0.7.0 privacy delivery candidate

Version 0.7.0 adds installation-signed non-identifying privacy receipts, exact private ingress, and receipt/person suppression binding. Erasure serializes with identity/projection writes, clears inbox source identifiers and prevents future profile reconstruction. Account and League are separately owned.

No new schema objects. Existing 002 privacy erasure receipt and suppression tables and 003/004 session/inbox contracts are reused. Erasure clears prior source_entity_id, person_id, profile_id and payload; local session and handoff references cascade with aggregate deletion. A duplicate request requires matching keyed suppression evidence. Preserve suppression and receipts across image rollback and replay Account directives after restoring an older backup.

Private Sandbox, public DNS, real email/payment and Production activation remain separately approved.

Verified 2026-12-22 in disposable Production-mode PostgreSQL/TLS fixtures for Account, one Player Profile and two independent Tournament installations.

- Release suite totals: Account 55/55, Player Profile 50/50, Tournament 102/102. NuGet advisory scans reported no known vulnerable packages from configured sources.
- Actual Account irreversible opt-out with current-password verification and CSRF; concurrent first submissions produced one request. Both separate Tournament registrations and Profile session/aggregate were created through real handoff flows. Erasure removed player links, sessions, aggregates, inbox source identifiers and queued result projections while retaining event/entrant records, anonymized label and independent organizer identity.
- One Tournament receiver was unavailable; the other two acknowledged before it recovered and retried. Invalid receipt key failed closed into Needs attention; controlled retry accepted a fresh signed duplicate. Private direct wrong-purpose/installation returned 401, conflicting request/person 409, valid duplicate 200. A signed future result was refused as suppressed_privacy. New player-only Account handoffs stopped immediately after opt-out.
- Recreated the application after an expired lease; a new fenced attempt recovered. The eighth failed attempt moved to Needs attention and audited operator requeue recovered it. New destination discovery materialized all known requests; an unconfigured third Tournament stayed pending and private status reported HTTP 503. League stayed pending throughout.
- Restored mode-0600 pre-erasure backups of Player Profile and one Tournament, then replayed durable completed Account directives before reopening the fixture. Suppression and non-identifying receipts were recreated.
- Bounded actual worker load: 20 requests, 60 matching signed acknowledgements, zero load failures, 40.4 seconds. Maximum sampled readiness: Account 32.8 ms, Profile 28.3 ms, Tournament installations 25.4 and 19.8 ms. Local observation only.
- Authenticated Account consent and status were checked at 1440x900, 390x844 and 844x390, including keyboard confirmation, wrong-password refusal and no document overflow/script errors. Both mobile Lighthouse audits scored Performance 100, Accessibility 100, Best Practices 100, Agentic Browsing 100, SEO 90 (missing meta description on private page). Back/forward cache is unavailable on authenticated no-store pages.
- Final protected restore matched all four database inventories. Account retained 24 fictional requests, 96 installation targets, 82 attempt rows and three destinations. Each consumer retained 24 suppressions/receipts; Profile retained zero profiles; each Tournament retained its original event and zero person links. Final private aggregate: 72 acknowledged, 24 unconfigured pending, 24 League pending; no in-flight or needs-attention targets. No app/database host port or detected sensitive/unhandled diagnostic markers. Disposable stacks, backups, networks and keys removed.

Final validated local profile image: `sha256:392a709a876953249fa34300ad719f4c27362a909b13283a96f87a6a1dcc7690`.

## 0.8.0 PostgreSQL role separation

The standalone deployment now uses the original product-local bootstrap database identity only in a protected one-shot role provisioner. It transfers existing known schemas and objects to the non-superuser migration owner, then the one-shot exact application image applies idempotent schema and grants. The normal app uses an independent non-owner, non-superuser runtime role and refuses incorrect roles, DDL-capable access or a missing release marker before hosting requests. Development retains its local bootstrap workflow. The dedicated migration connection file never enters the normal app.

The new pr_deployment.schema_contract table is migration-owned and runtime-readable only. Existing domain rows, IDs, privacy receipts and audit evidence are preserved. Runtime receives bounded product-specific write permissions, sequence usage and no DDL or truncate permission. Grant changes are repeated from the exact source on migration; direct operator-only functions remain inaccessible. Prepare protected backups and quiesce the app before any upgrade or rollback.

### Local acceptance

- Release tests 54/54; dependency advisory scan found no known vulnerable NuGet packages from configured sources. Production Compose validation and independent image build passed.
- Three predecessor products started with their original product-local database owner. Actual fictional Account signup and ready listing, Owner-created Tournament event, and Profile identity handoff/session were present before the protected upgrade. Each mode-0600 pre-migration dump restored separately. Explicit ownership transfer and role/migration one-shot services completed before opening the restricted app.
- Normal runtime identities denied CREATE SCHEMA, CREATE TEMP TABLE, ALTER, DROP, TRUNCATE, CREATE ROLE, SET ROLE migration owner and release-marker mutation. Each app refused a privileged legacy database connection. Operator privacy requeue, protected audit/receipt changes and direct catalog lifecycle edit were denied. Runtime cannot CONNECT to maintenance or separately restored databases.
- Verified actual Account signup and listing update, verified Owner session and Tournament event/competition/table/visibility/lifecycle updates, free-player phone registration, Profile session reuse, signed privacy erasure, two receiver acknowledgements and retained anonymous tournament history with the new roles. No fictional contact data was sent externally. Restored post-change dumps matched representative pre/post inventories and the release marker; migrations and roles reapplied idempotently.
- Four-product responsive checks passed 1440x900, 390x844 and 844x390. Local capped catalog test (60 requests, concurrency six) passed all responses: at the 192/160 MiB app/DB caps median 99 ms, p95 202 ms, max 655 ms; at smaller 160/128 MiB caps median 101 ms, p95 693 ms, max 885 ms. The second profile is the proposed shared-droplet reserve profile. Results are fictional local observations.
- Existing PostgreSQL maintenance databases are default-deny for runtime. Any later separately restored database in the same isolated cluster must revoke runtime/public CONNECT before the normal service starts. Recovery stacks remain private and applicable durable privacy directives must be replayed before reopening.

Final candidate local image manifest sha256:e67b23e3cba600b4eee65fc3ce9d643946609ad76dcaf91ac7de9da368f84f79.

### Private remote Sandbox certification (2026-12-22/23)

The four-product private Sandbox used this exact runtime candidate (0e43f27) and the independent Website candidate, separate product PostgreSQL volumes, dedicated internal app ingress, exact temporary TLS and a separate loopback-only proxy. All role preparation/migration one-shot exits were zero after correcting the TCP readiness race. Fresh protected application/database credentials were separated. Account signup/catalog, first Organizer handoff, event/competition/table/lifecycle changes, Profile identity handoff, mobile player registration, signed privacy erasure and both receiver receipts passed. Public internal-path requests returned 404. Runtime identities were denied schema/role/marker/truncate operations and alternate maintenance/recovery database access.

Remote preflight had 2,448 MiB available with a 2,288 MiB admission threshold; minimum sampled headroom during the private rehearsal was 2,023 MiB. The four app limits were 160 MiB, the three database limits 128 MiB and the proxy 80 MiB (1,104 MiB total steady-state limit). The 60-request remote loopback directory load at concurrency six completed all responses (291 ms median, 1,397 ms p95, 1,596 ms max). A separate tunneled browser-client load completed 60/60 (327 ms median, 545 ms p95, 1,279 ms maximum). These are separate fictional workloads under intentionally constrained CPU quotas. The initial cold catalog request and first Organizer connection failed closed and worked after warm-up; validate both routes and capacity under the final public resource envelope before accepting real users.

Three actual mode-0600 post-migration remote backups restored with matching representative inventories and read-only release marker. Runtime could not connect to the recovery DBs. Account DB outage produced failed Account readiness and an explicit unavailable directory while the independent Website home/pricing, Tournament and Profile readiness remained available; restart recovered the catalog. Actual browser layout and keyboard checks covered 1440x900, 390x844 and 844x390. Representative mobile Lighthouse on Website directory, Account login, Profile directory and Tournament public home scored 100 in Performance, Accessibility, Best Practices and SEO. A Website label-in-name defect was corrected and re-audited.

All temporary local and remote volumes, containers, networks, credential/dump directories, private proxy and temporary remote image references were removed. After cleanup the shared host had 2,433 MiB available, the seven existing League containers were up, and the private path and listener were absent. This is evidence for the private certification only; public DNS, shared ingress, persistent Production keys, real email, live payments and public promotion require separate approval.

## 0.8.1 .NET 10 LTS runtime upgrade

- Release tests 54/54 passed on SDK 10.0.405. NuGet audit found no known vulnerable packages from configured sources. Both Compose manifests and the exact official Linux image build were validated. Final ASP.NET Core and .NET runtimes: 10.0.16; non-root UID 1654.
- Replaced obsolete proxy-network and password-protected PKCS#12 loading APIs. The isolated public proxy accepted valid TLS requests; an untrusted peer supplying spoofed HTTPS forwarding received a 307 redirect. Public internal-path requests were refused, and authenticated mutation with missing CSRF was rejected.
- Applied the existing migration entrypoint to advance the migration-owned release marker from 0.8.0 to 0.8.1. No data model or grant changes. Protected mode-0600 pre/post dumps restored to separate runtime-denied databases with matching representative record inventories. The predecessor image and marker rollback then forward migration passed in the fictional fixture.
- The actual signed Account handoff created the fictional profile before upgrade. Its authenticated management session and original profile survived.
- All four products passed 1440x900, 390x844 and 844x390 browser workflow checks. The bounded fictional Website catalog read test completed 60/60 at concurrency six (12.7 ms median, 28.1 ms p95, 29.6 ms maximum). Account database outage returned readiness/catalog 503 while independent Website pricing, Profile and Tournament remained available; restarting the database restored catalog access.
- Final local image ID: `sha256:f1c5324424bcc60b841dfbe6e3f4e3bdc1791391c7a8c8e2b59a15361f049e7e`. This upgrade has local Production-mode acceptance only. Actual remote certification and public promotion require approval of the changed candidate.

A fresh signed Account-to-Profile handoff on .NET 10 reused the same original profile. See the Platform readiness roadmap for the consolidated current audit evidence.
