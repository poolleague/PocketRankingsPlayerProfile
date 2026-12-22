# Current release handoff

Verified date: 2026-12-21 (America/New_York)

## Repository state

- Product: Pocket Rankings Player Profile only.
- Working branch: `codex/production-security-hardening` (stacked on `codex/tournament-result-projection`).
- Version: `0.6.0-development`.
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
- Live Account dispatch, acknowledgement persistence, retries/dead-letter handling, and operational alerting. The receiver exists but remains fail-closed unless explicitly enabled with an approved Account public key and installation key.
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
