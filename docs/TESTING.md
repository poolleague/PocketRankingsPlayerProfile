# Testing

Run:

```powershell
dotnet build PocketRankingsPlayerProfile.slnx -c Release
dotnet test PocketRankingsPlayerProfile.slnx -c Release
dotnet list src/PocketRankingsPlayerProfile/PocketRankingsPlayerProfile.csproj package --vulnerable --include-transitive
docker compose --env-file .env.example config
```

Current automated coverage checks verified-stat filtering, zero totals, unsafe Facebook/X URLs, tracking removal, slug safety, public draft exclusion, forced player-reported provenance, pending-link isolation, event idempotency, complete profile erasure, repeated-request idempotency, future-event privacy suppression, required schema safeguards, signed privacy directives, Account identity signature/audience/expiry/tamper/correlation/replay/session-revocation behavior, Tournament body/tenant/expiry signature negatives, schema privacy, exact-PersonId staging/replay, conflicting identities, and malformed required payload fields. The 0.5.0 suite passes 34 tests.

The 2026-12-17 disposable integration used separate Account and Player Profile PostgreSQL stacks and a disposable RSA pair. It proved the complete fixed-origin handoff, first profile creation, repeat profile reuse, hashed receipts/sessions, authorized management, migrations 1–3, health-gated restart, and data survival. Containers, volumes, and keys were removed afterward.

Version 0.5.0 disposable PostgreSQL validation applied and reapplied migration
004, accepted the actual Tournament worker's signed deliveries, refused a
tampered body, replayed a staged result at Account sign-in, and retained only
one result on retry. A 250-event final run delivered and applied every event
in 125.7 seconds, with a maximum sampled directory response of 85 ms.
Protected backups restored successfully. At 390px the directory and Help had
no horizontal overflow, and the corrected keyboard skip link focused main.
The local public-directory Lighthouse audit scored 100 across Performance,
Accessibility, Best Practices and SEO.

Before launch, complete the full authorization, CSRF, security-header,
responsive, accessibility, load, encrypted key persistence, approved
deployment recovery, and exact-candidate release checklist.

Version 0.6.0 adds 14 automated hosting-security cases to the 34 prior
cases (48 total), covering required proxy/host settings, hash and RSA key
validation, encrypted session key persistence, installation separation,
overlapping certificates, and missing/plaintext key ring protection.

Version 0.7.0: Added two signed receipt/security configuration cases to the 48 existing tests. Verify complete aggregate erasure, session revocation, cleared inbox identity, duplicate receipt, future projection and identity suppression, wrong key/host and restore replay in the isolated integrated gate. Release suite: 50 cases.

Version 0.8.0 validates the migration-only entrypoint, protected migration/bootstrap mounts, explicit role ownership and runtime release-marker check. The integration gate must prove fresh provisioning and legacy ownership transfer, exact role ACLs, failed DDL/truncate/operator actions under the runtime identity, protected pre/post restoration and the normal cross-product product workflows with restricted roles. Test only fictional protected data and temporary certificates.

Version 0.8.1 targets `net10.0` in application and test projects and validates the pinned .NET 10 SDK, supported hosting-security APIs, Linux .NET 10 container, previous-candidate upgrade, encrypted session/antiforgery continuity, proxy spoofing, availability, responsive browser and protected recovery checks. Preserve the complete 54-case Release inventory.
