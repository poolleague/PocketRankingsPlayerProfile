# Code outline

- `Controllers/PlayersController.cs`: published directory and stable public profile routes.
- `Controllers/ManageProfilesController.cs`: authorized narrative, accomplishment, social, source-request, and lifecycle actions.
- `Controllers/DevelopmentAccessController.cs`: Development-only fictional role sessions.
- `Controllers/ProfileAccessController.cs`: fixed-origin Account start/callback, correlation validation, local sign-in, and revocation.
- `Controllers/TournamentProjectionController.cs`: disabled-by-default internal Tournament result receiver with bounded body parsing and neutral authentication failure.
- `Models/ProfileModels.cs`: public identity, source, result, achievement, social, and form contracts.
- `Services/PlayerProfileStore.cs`: storage boundary and deterministic Development implementation.
- `Services/PostgresPlayerProfileStore.cs`: PostgreSQL persistence and migration initialization.
- `Services/AccountIdentityAccess.cs`: Account JWT verification, correlation, keyed hashes, and session service.
- `Services/TournamentProjectionSecurity.cs`: per-installation public-key registry lookup, body-bound RS256 proof verification, and envelope validation.
- `Services/ProductionHostingSecurity.cs`: mounted secret loading, exact ingress trust and encrypted persistent session-key protection.
- `Services/PlayerProfileReadinessCheck.cs`: bounded PostgreSQL schema/readiness check.
- `Services/ProfileIdentityStores.cs`: Development and PostgreSQL one-time handoff/session stores.
- `Services/ProfileStatisticsCalculator.cs`: verified-result-only derived totals.
- `Services/SocialLinkPolicy.cs`: strict public-provider URL allowlist and normalization.
- `Views/Players`: public amateur player experience.
- `Views/ManageProfiles`: role-limited profile administration and history.
- `Database/001_initial_schema.sql`: versioned Player Profile-owned PostgreSQL objects.
- `Database/004_tournament_result_projection.sql`: source/key registry and revisioned Tournament result projection contracts.
- `Database/002_player_data_erasure.sql`: irreversible privacy suppression and receipts.
- `Database/003_account_identity_access.sql`: hashed identity receipts and revocable local sessions.

- Signed privacy acknowledgement: `Services/PrivacyReceiptSigner.cs`, `Controllers/InternalPrivacyController.cs`, existing `PrivacyDirectiveVerifier` and privacy erasure store.

Production database separation: Services/DatabaseRoleSecurity.cs verifies the migration and runtime identities, applies exact grants and publishes the migration-owned schema contract. deployment/postgres/roles.sql and bootstrap.sh run only in the protected one-shot role provisioner; the normal app verifies the contract without startup DDL.
