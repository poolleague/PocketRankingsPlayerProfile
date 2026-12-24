# PostgreSQL database layout

Schema: `profile`; introduced in `0.1.0-development` by `Database/001_initial_schema.sql`, extended with erasure/privacy receipts by `002_player_data_erasure.sql`, Account identity access in 0.4.0 by `003_account_identity_access.sql`, and Tournament result projection in 0.5.0 by `004_tournament_result_projection.sql`.

| Object | Purpose |
|---|---|
| `schema_migrations` | Applied migration ledger |
| `player_profiles` | Durable public identity, narrative fields, and lifecycle |
| `profile_source_links` | Many exact local identities linked to one profile |
| `player_achievements` | Provenance-labeled accomplishments and retractions |
| `player_results` | Source-owned results used to derive verified totals |
| `player_social_links` | Public Facebook/X URLs and embed preference only |
| `profile_status_history` | Lifecycle transitions with actor and reason |
| `integration_inbox` | Deduplicated source events and unmatched staging |
| `profile_audit_log` | Append-only management evidence |
| `reject_audit_mutation()` | Trigger function preventing audit update/delete |
| `privacy_suppressions` | Keyed one-way PersonId suppressions; contains no raw PersonId |
| `privacy_erasure_receipts` | Non-identifying, append-only completion evidence with a unique directive token ID |
| `identity_handoff_receipts` | One-time keyed hashes of consumed Account token IDs, linked to the local profile for privacy erasure |
| `player_sessions` | Product-local session hashes, expiry, activity, revocation, and security generation; never raw cookie values |
| `integration_sources` | Registered Tournament installation labels and lifecycle only |
| `integration_source_keys` | Active/rotating public verification keys; never private keys |

The migration is transactional and idempotent. Active local source identities are globally unique within this product. It creates no foreign keys, connections, credentials, or dependencies to another product database.

During an approved erasure transaction, the audit trigger permits deletion of profile-bound audit entries through a transaction-local flag. All other audit changes remain rejected. The unique token ID rejects replay independently from request idempotency; it is not a person identifier. Code rollback must preserve suppressions and receipts; backup restore must replay erasure directives before normal traffic resumes.

Migration 003 adds `security_generation` to `player_profiles`. An Account proof is consumed, a PersonId is linked or a draft profile is created, an audit entry is appended, and a local session hash is inserted in one transaction. Version 0.5.0 shares a transaction-scoped person lock across identity claim, event staging/replay, and erasure. Both access tables cascade with profile erasure, so the privacy transaction does not retain identifying session or handoff history.

Migration 004 authenticates inbox rows to a registered source/key, adds monotonic source revisions and projection event evidence to results, and indexes unmatched PersonId staging. A verified Account sign-in reprocesses exact-PersonId rows; no name or contact participates. Application rollback must preserve migration 004 data, source keys, inbox evidence, privacy suppressions, and projected results; forward correction is preferred.

## 0.7.0 privacy delivery

No new schema objects. Existing 002 privacy erasure receipt and suppression tables and 003/004 session/inbox contracts are reused. Erasure clears prior source_entity_id, person_id, profile_id and payload; local session and handoff references cascade with aggregate deletion. A duplicate request requires matching keyed suppression evidence. Preserve suppression and receipts across image rollback and replay Account directives after restoring an older backup.

## 0.8.0 database security contract

New schema pr_deployment and table pr_deployment.schema_contract (product text primary key, version text required, migrated_at timestamptz required default CURRENT_TIMESTAMP). Introduced in 0.8.0; migration role owns schema/table; application runtime receives USAGE and SELECT only. Product schemas profile and their existing relations, sequences and routines transfer to pocketrankings_migrator; existing IDs/data and prior documented constraints remain. pocketrankings_runtime receives explicit per-table and column writes described by DatabaseRoleSecurity.cs, schema usage and sequence usage, with no ownership, elevated role attributes, DDL, truncate, or operator-only function access. Bootstrap and deployment roles are scoped to the private PostgreSQL installation. No cross-product database access.

Version 0.8.1 preserves the existing schema and grants. The one-shot migration advances only the release marker in `pr_deployment.schema_contract`; the runtime remains read-only for this contract.
