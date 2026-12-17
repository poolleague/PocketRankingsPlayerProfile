# Testing

Run:

```powershell
dotnet build PocketRankingsPlayerProfile.slnx -c Release
dotnet test PocketRankingsPlayerProfile.slnx -c Release
dotnet list src/PocketRankingsPlayerProfile/PocketRankingsPlayerProfile.csproj package --vulnerable --include-transitive
docker compose --env-file .env.example config
```

Current automated coverage checks verified-stat filtering, zero totals, unsafe Facebook/X URLs, tracking removal, slug safety, public draft exclusion, forced player-reported provenance, pending-link isolation, event idempotency, complete profile erasure, repeated-request idempotency, future-event privacy suppression, required schema safeguards, signed privacy directives, and Account identity signature/audience/expiry/tamper/correlation/replay/session-revocation behavior. The 0.4.0 suite passes 28 tests.

The 2026-12-17 disposable integration used separate Account and Player Profile PostgreSQL stacks and a disposable RSA pair. It proved the complete fixed-origin handoff, first profile creation, repeat profile reuse, hashed receipts/sessions, authorized management, migrations 1–3, health-gated restart, and data survival. Containers, volumes, and keys were removed afterward.

Before launch, add live dispatcher/acknowledgement/retry tests, event signature/replay tests, authorization negatives for every mutation, CSRF and security-header browser checks, keyboard/mobile/responsive checks, accessibility scan, Lighthouse, encrypted key persistence, backup/restore validation, load profiles, and the approved exact-candidate release gate.
