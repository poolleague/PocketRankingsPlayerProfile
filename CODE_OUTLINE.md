# Code outline

- `Controllers/PlayersController.cs`: published directory and stable public profile routes.
- `Controllers/ManageProfilesController.cs`: authorized narrative, accomplishment, social, source-request, and lifecycle actions.
- `Controllers/DevelopmentAccessController.cs`: Development-only fictional role sessions.
- `Controllers/ProfileAccessController.cs`: fixed-origin Account start/callback, correlation validation, local sign-in, and revocation.
- `Models/ProfileModels.cs`: public identity, source, result, achievement, social, and form contracts.
- `Services/PlayerProfileStore.cs`: storage boundary and deterministic Development implementation.
- `Services/PostgresPlayerProfileStore.cs`: PostgreSQL persistence and migration initialization.
- `Services/AccountIdentityAccess.cs`: Account JWT verification, correlation, keyed hashes, and session service.
- `Services/ProfileIdentityStores.cs`: Development and PostgreSQL one-time handoff/session stores.
- `Services/ProfileStatisticsCalculator.cs`: verified-result-only derived totals.
- `Services/SocialLinkPolicy.cs`: strict public-provider URL allowlist and normalization.
- `Views/Players`: public amateur player experience.
- `Views/ManageProfiles`: role-limited profile administration and history.
- `Database/001_initial_schema.sql`: versioned Player Profile-owned PostgreSQL objects.
- `Database/002_player_data_erasure.sql`: irreversible privacy suppression and receipts.
- `Database/003_account_identity_access.sql`: hashed identity receipts and revocable local sessions.
