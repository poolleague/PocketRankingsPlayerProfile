BEGIN;

CREATE TABLE IF NOT EXISTS profile.integration_sources (
    source_id uuid PRIMARY KEY,
    source_product varchar(16) NOT NULL CHECK (source_product='tournament'),
    tenant_key varchar(100) NOT NULL,
    display_label varchar(100) NOT NULL,
    source_status varchar(16) NOT NULL DEFAULT 'active' CHECK (source_status IN ('active','disabled')),
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UNIQUE (source_product, tenant_key)
);

CREATE TABLE IF NOT EXISTS profile.integration_source_keys (
    source_id uuid NOT NULL REFERENCES profile.integration_sources(source_id) ON DELETE CASCADE,
    key_id varchar(80) NOT NULL,
    public_key_pem text NOT NULL,
    valid_from timestamptz NOT NULL,
    valid_until timestamptz,
    revoked_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (source_id, key_id),
    CHECK (valid_until IS NULL OR valid_until > valid_from)
);

ALTER TABLE profile.integration_inbox
    ADD COLUMN IF NOT EXISTS authenticated_source_id uuid REFERENCES profile.integration_sources(source_id),
    ADD COLUMN IF NOT EXISTS authentication_key_id varchar(80);

ALTER TABLE profile.player_results
    ADD COLUMN IF NOT EXISTS source_revision integer NOT NULL DEFAULT 1 CHECK (source_revision > 0),
    ADD COLUMN IF NOT EXISTS source_occurred_at timestamptz,
    ADD COLUMN IF NOT EXISTS last_projection_event_id uuid;

CREATE INDEX IF NOT EXISTS ix_integration_source_active_key
    ON profile.integration_source_keys(source_id, key_id, valid_from, valid_until)
    WHERE revoked_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_integration_inbox_staged_person
    ON profile.integration_inbox(person_id, received_at)
    WHERE processing_status='staged_unmatched' AND person_id IS NOT NULL;

INSERT INTO profile.schema_migrations(version, description)
VALUES (4, 'Authenticated Tournament result source registry, revision tracking, and staged replay')
ON CONFLICT (version) DO NOTHING;

COMMIT;
