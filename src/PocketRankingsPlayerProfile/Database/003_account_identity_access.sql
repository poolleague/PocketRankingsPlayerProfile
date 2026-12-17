BEGIN;

ALTER TABLE profile.player_profiles
    ADD COLUMN IF NOT EXISTS security_generation bigint NOT NULL DEFAULT 1;

CREATE TABLE IF NOT EXISTS profile.identity_handoff_receipts (
    jti_hash char(64) PRIMARY KEY,
    person_id uuid NOT NULL,
    profile_id uuid NOT NULL REFERENCES profile.player_profiles(profile_id) ON DELETE CASCADE,
    consumed_at timestamptz NOT NULL,
    CONSTRAINT ck_identity_handoff_hash CHECK (jti_hash ~ '^[0-9a-f]{64}$')
);
CREATE INDEX IF NOT EXISTS ix_identity_handoff_person
    ON profile.identity_handoff_receipts(person_id, consumed_at DESC);

CREATE TABLE IF NOT EXISTS profile.player_sessions (
    session_id uuid PRIMARY KEY,
    profile_id uuid NOT NULL REFERENCES profile.player_profiles(profile_id) ON DELETE CASCADE,
    person_id uuid NOT NULL,
    session_hash char(64) NOT NULL UNIQUE,
    security_generation bigint NOT NULL CHECK (security_generation >= 1),
    created_at timestamptz NOT NULL,
    last_activity_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz,
    CONSTRAINT ck_player_session_hash CHECK (session_hash ~ '^[0-9a-f]{64}$'),
    CONSTRAINT ck_player_session_expiry CHECK (expires_at > created_at),
    CONSTRAINT ck_player_session_revocation CHECK (revoked_at IS NULL OR revoked_at >= created_at)
);
CREATE INDEX IF NOT EXISTS ix_player_sessions_profile
    ON profile.player_sessions(profile_id, last_activity_at DESC);

INSERT INTO profile.schema_migrations(version, description)
VALUES (3, 'Account identity handoff receipts and revocable local player sessions')
ON CONFLICT (version) DO NOTHING;

COMMIT;
