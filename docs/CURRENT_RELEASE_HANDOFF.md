# Current release handoff

Verified date: 2026-12-17

## Repository state

- Product: Pocket Rankings Player Profile only.
- Working branch: `codex/account-player-profile-handoff`.
- Version: `0.4.0-development`.
- No Production deployment, DNS record, tag, or GitHub Release exists.
- League and Tournament repositories were not changed by this phase.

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

## Intentionally deferred

- Production activation of Account authentication, durable encrypted ASP.NET Data Protection keys, and approved persistent Account signing/public-key distribution.
- Live Account dispatch, acknowledgement persistence, retries/dead-letter handling, and operational alerting. The receiver exists but remains fail-closed unless explicitly enabled with an approved Account public key and installation key.
- League/Tournament producer changes and live event delivery.
- A supported handler that converts accepted inbox payloads into result/achievement rows. The inbox currently deduplicates and stages safely.
- Community endorser workflow, moderation tooling, player photo upload, and owner-provided launch symbol.
- Production infrastructure, secrets, backups, DNS, monitoring, and deployment certification.

## Next safe phase

Define and approve signed Tournament source events and registration identity consumption, then implement the isolated Tournament producer/consumer phase. League remains story-only while its separate agent is active. Do not infer identity from names or copy source databases.

## Validation evidence

- Release build: passed with zero warnings.
- Release build and automated tests: 28 passed, zero failed, including identity signature/audience/expiry/tamper/correlation/replay/session-revocation negatives and the prior privacy suite.
- Known-vulnerability scan: no vulnerable packages reported by configured NuGet sources.
- Browser smoke: directory, public profile, source provenance, and Development access page rendered successfully.
- Security response: CSP and `Referrer-Policy: no-referrer` verified locally.
- Docker Compose rendering: passed with isolated Player Profile resources and loopback binding.
- Docker image/runtime verification: passed after correcting the previously untested notices-file copy and adding PostgreSQL health-gated startup.
- Disposable isolated PostgreSQL stacks proved Account login 302, fixed connect form 200, Player Profile callback 302, authorized management 200, one profile reused across two handoffs, migrations 1–3, hashed receipts/sessions, and data survival after recreate. All test stacks, volumes, and RSA files were removed.
- Known launch warnings: Production still needs a durable encrypted Data Protection key ring and approved persistent signing/public keys. The minimal runtime image emits a non-fatal missing optional GSSAPI library warning; password-authenticated PostgreSQL remained healthy, but deployment should either install/document the library or explicitly validate the final connection configuration.
