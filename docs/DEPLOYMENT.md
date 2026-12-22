# Deployment

## Local container validation

Copy `.env.example` to `.env`, set a local-only password, then run `docker compose config` and `docker compose up --build`. The stack binds the web service to loopback by default and uses uniquely named Player Profile services, network, volume, database, and credentials.

## Production prerequisites

Version 0.6.0 ships a separate Production-mode manifest and requires
explicit trusted ingress and encrypted persistent session keys. Follow
`PRODUCTION_HOSTING.md` for configuration, mounted secret files, recovery
and private Sandbox validation. Local Compose remains Development only.

Production must supply `ConnectionStrings__PlayerProfile` and separate base64-encoded random `Privacy__SuppressionHashKey` and `Security__FoundationHashKey` values with at least 32 decoded bytes apiece. Startup also requires the protected certificate/key ring and approved exact ingress settings. Before any Production deployment, separately approve and document the host, TLS/reverse proxy, random secrets, restricted configuration permissions, PostgreSQL backup/restore drill, privacy-directive replay after restore, persistent storage, migrations, monitoring, alerting, log retention, Account authentication, rate limits, abuse response, public hostname, and rollback image.

Tournament result reception remains disabled by default. Activation requires an approved private HTTPS route plus a registered active Tournament source and public key in this isolated database; the private signing key remains in Tournament. Backups must preserve source/key rotation state, inbox outcomes, source revisions, and privacy suppressions. Rollback must not delete migration 004 objects or staged/projected rows; use a forward correction and bounded replay.

No DNS or Production action is authorized by this document. Do not share League or Tournament databases, networks, queues, credentials, or backups.
