# Cross-product contract

Player Profile is a consumer, never a reader of League or Tournament databases.

## Account identity handoff

Player Profile starts only at its configured Account origin. Account returns a five-minute RS256 proof in an HTTPS form POST, never a query-string token. The callback requires the original strict correlation cookie and verifies key ID `account-1`, issuer `pocketrankings-account`, audience `player_profile`, issuance/expiry, `PersonId`, display name, and token ID. The token ID is consumed once through a keyed hash. A successful exchange creates a separate Player Profile session; Account email and credentials are never copied. Public profile reads have no runtime Account dependency.

## Tournament result version 1

The canonical contract is `TOURNAMENT_PLAYER_PROFILE_EVENT_V1.md` in the owner-controlled PocketRankingsPlatform repository. Each `player.result.upsert` delivery carries immutable `eventId`, `eventType`, `schemaVersion`, `sourceProduct`, product-local `tenantKey`, participant `sourceEntityId`, required Account-owned `personId`, `occurredAt`, and a bounded result payload.

Each attempt uses a five-minute body-bound RS256 proof with exact issuer, audience, purpose, installation, event, key ID, and SHA-256 body claims. Player Profile selects only an active public key for that Tournament installation. The inbox uses `eventId` for idempotency and requires an exact `personId` profile. Any existing `(sourceProduct, tenantKey, sourceEntityId)` link must agree with that profile. Unmatched events remain `staged_unmatched` until that PersonId completes verified Account sign-in; names are ignored. Unsupported, expired, tampered, unregistered, conflicting, or privacy-suppressed input fails closed.

The retained payload is limited to source event/revision/label, event name, discipline, played date, placement, field size, and match win/loss totals. It contains no email, phone, credential, Account session, payment, payout, bracket, score-sheet, or free-text message content. Tournament remains operational when this receiver is unavailable.

## Deferred event families

- `player.result.retracted` version 1
- `player.achievement.upsert` version 1
- `player.achievement.retracted` version 1

Live activation still requires separate approval for the exact private HTTPS destination, key generation/storage/distribution/rotation, source registry, monitoring, backup/restore handling, and operational ownership. League producer work remains story-only.
