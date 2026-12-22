# AGENTS.md — PocketRankingsPlayerProfile

This repo inherits every rule in `PLATFORM_AGENTS.md` (`PocketRankingsPlatform` repo). This file covers only what is specific to Player Profile.

## Scope of this product

- Player-facing profile data: stats, history, and cross-product identity in its own database, isolated from League and Tournament.
- References local League and Tournament player identities through explicit source links and versioned events, never by direct database access or name matching.

## Explicitly out of scope here

- Owning identity or entitlement state — that is Account's job.
- Tournament bracket/match logic — that is Tournament's job.
- League scheduling, scoring, standings, or administration — that is League's job.

## Current implementation

The runtime foundation, disabled-by-default signed Account identity handoff, and disabled-by-default signed Tournament result consumer are implemented. Version 0.6.0 requires encrypted persistent session protection, exact trusted proxy configuration and independent mounted keys in Production mode. Read `docs/CURRENT_RELEASE_HANDOFF.md` before changing code or proposing deployment. Public reads must remain operational when Account or Tournament is unavailable; only starting a new signed-in session may depend on Account.

## Player data privacy

An authenticated Account opt-out must delete the complete profile aggregate, including biography, social links, achievements, statistics/results, source links, lifecycle history, and profile audit tied to that person. Retain only a keyed one-way suppression and a non-identifying request receipt. Future events for the opted-out `PersonId` must be rejected as `suppressed_privacy`; a later opt-in starts from future data only. The signed receiver is disabled by default and must remain fail-closed until its exact private destination, installation binding, key distribution/rotation, dispatch, acknowledgements, retries, alerting, and activation are separately approved. Never claim an Account request completed from the receiver or store alone.
