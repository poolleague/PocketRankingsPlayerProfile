# Changelog

## 0.7.0 — Unreleased

- Version 0.7.0 adds installation-signed non-identifying privacy receipts, exact private ingress, and receipt/person suppression binding. Erasure serializes with identity/projection writes, clears inbox source identifiers and prevents future profile reconstruction. Account and League are separately owned.
- No new schema objects. Existing 002 privacy erasure receipt and suppression tables and 003/004 session/inbox contracts are reused. Erasure clears prior source_entity_id, person_id, profile_id and payload; local session and handoff references cascade with aggregate deletion. A duplicate request requires matching keyed suppression evidence. Preserve suppression and receipts across image rollback and replay Account directives after restoring an older backup.

## 0.6.0-development — Unreleased

- Added fail-closed Production-mode startup, separate persistent configuration
  keys, encrypted application/installation-scoped session key ring, exact
  trusted proxy and hostname restrictions.
- Added standalone isolated Production Compose with mounted secret files,
  unprivileged read-only app filesystem and schema-aware database readiness.
- No schema changes or live provider, DNS or Production activation.

## 0.5.0-development — 2026-12-18

- Added a disabled-by-default Tournament `player.result.upsert` v1 receiver with per-installation public-key lookup and body-bound RS256 verification.
- Stages exact Account `PersonId` events until verified sign-in, then replays them without matching names or copying contact data.
- Projects verified Tournament source links and revisioned results through migration 004 while preserving privacy suppression and idempotency.
- Added signature, body/tenant/expiry negatives and staged-replay coverage. Production, DNS, live keys, and League remain unchanged.

## 0.4.0-development — 2026-12-17

- Added fixed-origin Account sign-in with correlation validation and local RS256 issuer/audience/time verification.
- Added atomic one-time handoff receipts, verified `PersonId` profile creation/reuse, and revocable product-local sessions.
- Kept email, Account credentials, and raw handoff/session values out of the Player Profile database.
- Added PostgreSQL migration 003, Docker database readiness gating, isolated test resource overrides, and a missing notices-file image fix.
- Expanded the Release suite from 21 to 28 tests and proved the complete Account-to-Player-Profile flow in disposable isolated stacks.

## 0.3.0-development — 2026-09-15

- Added a disabled-by-default internal privacy receiver for Account-signed erasure directives.
- Enforced RS256 signature, key ID, issuer, Player Profile audience, purpose, installation, issuance, two-minute expiry, and unique token ID before exposing identity to the erasure store.
- Added replay-resistant receipt schema and security-negative verification tests.
- Kept live Account dispatch, acknowledgement orchestration, DNS, deployment, and League changes out of scope.
- Updated test tooling and CI to scan the complete solution, including test dependencies.

## 0.2.0-development — 2026-09-15

- Added transactional deletion of the complete player-profile aggregate for irreversible Account opt-out.
- Added keyed, one-way future-data suppression without retaining raw Account identity.
- Added non-identifying append-only erasure receipts, ordered migration startup, tests, and synchronized deployment/restore documentation.
- Live signed Account delivery and acknowledgements remain separately gated and are not represented as active.

## 0.1.0-development — 2026-09-14

- Added an amateur-first public player directory and player profile.
- Added provenance-separated achievements and verified source statistics.
- Added durable profile identity with many League/Tournament local-record links.
- Added role-limited management, publication lifecycle, and append-only audit history.
- Added public Facebook/X links with visitor-initiated third-party loading.
- Added isolated PostgreSQL schema, container configuration, tests, and launch documentation.

## 0.8.0

- Separate one-shot database bootstrap/ownership and schema migration from the normal application runtime. Add migration-owned release marker, deny privileged runtime connections and enforce explicit grants.

## 0.8.1

- Upgrade application and test projects, Linux SDK/runtime images and CI to .NET 10 LTS. Pin the 10.0 SDK feature line; replace deprecated trusted-network and PKCS#12 certificate-loading APIs. Preserve product data and encrypted session-key compatibility.
