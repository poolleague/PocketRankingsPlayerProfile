# Pocket Rankings — Player Profile

Runtime and test projects target .NET 10 LTS. The repository pins the .NET 10 SDK feature line in `global.json`; the official .NET 10 container can build the product without a host SDK installation.

An amateur-first home for pool-player biographies, informal accomplishments, and verified results projected from separately operated Pocket Rankings League and Tournament products.

## Current shape

- Public player directory and stable `/players/{slug}` profile pages.
- Durable public `ProfileId`, verified Account-owned `PersonId`, and many local source links per player.
- Clear provenance: League verified, Tournament verified, Community endorsed, or Player reported.
- Role-limited profile management, publication lifecycle, and append-only history.
- Optional public Facebook/X links with visitor-initiated embeds; no social credentials or copied feeds.
- PostgreSQL schema and isolated Docker stack; deterministic in-memory fixtures for local development.
- Irreversible Account-directed profile erasure with keyed future-data suppression and non-identifying receipts.
- Disabled-by-default Account sign-in that verifies a short-lived signed identity proof locally, consumes it once, and establishes a revocable product-local session without copying email or credentials.
- Disabled-by-default Tournament result ingestion that verifies a per-installation public key, stages exact `PersonId` events until Account sign-in, and projects verified source links/results without name matching.
- Production-mode hosting requires an encrypted persistent session key ring,
  independently configured security/privacy keys, one trusted ingress proxy
  and an exact hostname allowlist. See `docs/PRODUCTION_HOSTING.md`.

## Run locally

```powershell
dotnet run --project src/PocketRankingsPlayerProfile
```

Development uses fictional in-memory data when no database connection is configured. To exercise PostgreSQL, copy `.env.example` to `.env`, choose a non-production password, and run `docker compose up --build`.

## Important paths

- `src/PocketRankingsPlayerProfile/Database/*.sql` — ordered idempotent PostgreSQL migrations
- `src/PocketRankingsPlayerProfile/Services/PlayerProfileStore.cs` — store contract and fictional development implementation
- `src/PocketRankingsPlayerProfile/Services/PostgresPlayerProfileStore.cs` — isolated persistent implementation
- `src/PocketRankingsPlayerProfile/Services/AccountIdentityAccess.cs` — Account proof validation and local session policy
- `src/PocketRankingsPlayerProfile/Services/ProfileIdentityStores.cs` — in-memory and PostgreSQL identity/session persistence
- `docs/CURRENT_RELEASE_HANDOFF.md` — verified current state and remaining launch work
- `docs/CROSS_PRODUCT_CONTRACT.md` — implemented Tournament result boundary and deferred event families
- `docker-compose.production.yml` — standalone private deployment manifest without published app/DB ports
- `docs/AUTHORIZATION_AND_HISTORY.md` — permissions, identity, and retention
- `docs/THIRD_PARTY_AND_ORIGINALITY.md` — licensing and design-risk record
- `docs/PLAYER_DATA_PRIVACY.md` — irreversible opt-out behavior, suppression, and restore rules

No Production deployment, DNS, real key activation, or League change is included in this development phase.

Version 0.7.0 adds installation-signed non-identifying privacy receipts, exact private ingress, and receipt/person suppression binding. Erasure serializes with identity/projection writes, clears inbox source identifiers and prevents future profile reconstruction. Account and League are separately owned.

Database hosting: the one-shot migration service reuses existing idempotent schema contracts and stamps its exact release marker. The normal application validates the restricted runtime identity and marker before startup. See docs/PRODUCTION_HOSTING.md.
