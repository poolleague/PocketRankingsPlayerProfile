using System.Text.Json;
using Npgsql;
using PocketRankingsPlayerProfile.Models;

namespace PocketRankingsPlayerProfile.Services;

// Persists the profile-owned read model without reaching into League, Tournament, or Account databases.
public sealed class PostgresPlayerProfileStore(NpgsqlDataSource dataSource, PrivacySuppressionHasher suppressionHasher) : IPlayerProfileStore
{
    // Filters publication in SQL so an accidental view change cannot expose non-public profiles.
    public async Task<IReadOnlyList<PlayerProfile>> ListPublishedAsync(CancellationToken cancellationToken) =>
        await LoadProfilesAsync("WHERE p.profile_status = 'published' ORDER BY p.display_name", null, cancellationToken);

    // Returns lifecycle-visible records for authorized management callers.
    public async Task<IReadOnlyList<PlayerProfile>> ListAllAsync(CancellationToken cancellationToken) =>
        await LoadProfilesAsync("ORDER BY p.display_name", null, cancellationToken);

    // Combines a publication guard with a case-insensitive slug lookup.
    public async Task<PlayerProfile?> FindPublishedBySlugAsync(string slug, CancellationToken cancellationToken) =>
        (await LoadProfilesAsync("WHERE p.profile_status = 'published' AND lower(p.slug) = lower(@lookup)", slug, cancellationToken)).SingleOrDefault();

    // Retrieves drafts for management without changing their public visibility.
    public async Task<PlayerProfile?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        (await LoadProfilesAsync("WHERE p.profile_id = @profile_id", id, cancellationToken)).SingleOrDefault();

    // Creates an empty draft and its first audit entry in one transaction.
    public async Task<Guid> CreateProfileAsync(CreateProfileInput input, string actor, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("INSERT INTO profile.player_profiles(profile_id, public_id, slug, display_name, primary_discipline) VALUES (@id, @public, @slug, @name, @discipline)", connection, transaction);
        command.Parameters.AddWithValue("id", id); command.Parameters.AddWithValue("public", Guid.NewGuid()); command.Parameters.AddWithValue("slug", input.Slug); command.Parameters.AddWithValue("name", input.DisplayName.Trim()); command.Parameters.AddWithValue("discipline", input.PrimaryDiscipline.Trim());
        await command.ExecuteNonQueryAsync(cancellationToken);
        await InsertAuditAsync(connection, transaction, id, "profile_created", actor, "Draft profile created", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return id;
    }

    // Updates narrative data only and leaves every identity and source-owned field untouched.
    public async Task UpdateProfileAsync(Guid id, EditProfileInput input, string actor, CancellationToken cancellationToken)
    {
        await InTransactionAsync(async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand("UPDATE profile.player_profiles SET display_name=@name, headline=@headline, biography=@bio, home_room=@room, locality=@locality, region=@region, country_code=@country, primary_discipline=@discipline, updated_at=now() WHERE profile_id=@id", connection, transaction);
            command.Parameters.AddWithValue("id", id); command.Parameters.AddWithValue("name", input.DisplayName.Trim()); command.Parameters.AddWithValue("headline", input.Headline.Trim()); command.Parameters.AddWithValue("bio", input.Biography.Trim()); command.Parameters.AddWithValue("room", input.HomeRoom.Trim()); command.Parameters.AddWithValue("locality", input.Locality.Trim()); command.Parameters.AddWithValue("region", input.Region.Trim()); command.Parameters.AddWithValue("country", input.CountryCode.Trim().ToUpperInvariant()); command.Parameters.AddWithValue("discipline", input.PrimaryDiscipline.Trim());
            await RequireChangedAsync(command, cancellationToken);
            await InsertAuditAsync(connection, transaction, id, "profile_updated", actor, "Player-facing profile details updated", cancellationToken);
        }, cancellationToken);
    }

    // Hard-codes player_reported so request binding cannot manufacture a verified accomplishment.
    public async Task AddPlayerReportedAchievementAsync(Guid id, AddAchievementInput input, string actor, CancellationToken cancellationToken)
    {
        await InTransactionAsync(async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand("INSERT INTO profile.player_achievements(achievement_id, profile_id, title, description, discipline, achieved_on, source_kind, source_label, evidence_url) VALUES (@aid,@id,@title,@description,@discipline,@date,'player_reported',@label,@url)", connection, transaction);
            command.Parameters.AddWithValue("aid", Guid.NewGuid()); command.Parameters.AddWithValue("id", id); command.Parameters.AddWithValue("title", input.Title.Trim()); command.Parameters.AddWithValue("description", input.Description.Trim()); command.Parameters.AddWithValue("discipline", input.Discipline.Trim()); command.Parameters.AddWithValue("date", input.AchievedOn); command.Parameters.AddWithValue("label", string.IsNullOrWhiteSpace(input.SourceLabel) ? "Player reported" : input.SourceLabel.Trim()); command.Parameters.AddWithValue("url", (object?)input.EvidenceUrl?.Trim() ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
            await InsertAuditAsync(connection, transaction, id, "reported_achievement_added", actor, "Player-reported accomplishment added", cancellationToken);
        }, cancellationToken);
    }

    // Replaces the two allowed provider rows after validating both URLs before opening the transaction.
    public async Task UpdateSocialLinksAsync(Guid id, UpdateSocialLinksInput input, string actor, CancellationToken cancellationToken)
    {
        var facebook = SocialLinkPolicy.Normalize(SocialProvider.Facebook, input.FacebookUrl);
        var x = SocialLinkPolicy.Normalize(SocialProvider.X, input.XUrl);
        await InTransactionAsync(async (connection, transaction) =>
        {
            await using (var delete = new NpgsqlCommand("DELETE FROM profile.player_social_links WHERE profile_id=@id", connection, transaction)) { delete.Parameters.AddWithValue("id", id); await delete.ExecuteNonQueryAsync(cancellationToken); }
            if (facebook is not null) await InsertSocialAsync(connection, transaction, id, "facebook", facebook, input.FacebookEmbedEnabled, cancellationToken);
            if (x is not null) await InsertSocialAsync(connection, transaction, id, "x", x, input.XEmbedEnabled, cancellationToken);
            await InsertAuditAsync(connection, transaction, id, "social_links_updated", actor, "Public social addresses updated", cancellationToken);
        }, cancellationToken);
    }

    // Captures both prior and new states before updating the public visibility decision.
    public async Task SetStatusAsync(Guid id, ProfileStatus status, string actor, string reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        await InTransactionAsync(async (connection, transaction) =>
        {
            string prior;
            await using (var read = new NpgsqlCommand("SELECT profile_status FROM profile.player_profiles WHERE profile_id=@id FOR UPDATE", connection, transaction)) { read.Parameters.AddWithValue("id", id); prior = (string?)await read.ExecuteScalarAsync(cancellationToken) ?? throw new KeyNotFoundException("Profile not found."); }
            var next = ToDb(status);
            await using (var update = new NpgsqlCommand("UPDATE profile.player_profiles SET profile_status=@status, updated_at=now() WHERE profile_id=@id", connection, transaction)) { update.Parameters.AddWithValue("status", next); update.Parameters.AddWithValue("id", id); await update.ExecuteNonQueryAsync(cancellationToken); }
            await using (var history = new NpgsqlCommand("INSERT INTO profile.profile_status_history(status_history_id,profile_id,prior_status,new_status,actor,reason) VALUES (@hid,@id,@prior,@next,@actor,@reason)", connection, transaction)) { history.Parameters.AddWithValue("hid", Guid.NewGuid()); history.Parameters.AddWithValue("id", id); history.Parameters.AddWithValue("prior", prior); history.Parameters.AddWithValue("next", next); history.Parameters.AddWithValue("actor", actor); history.Parameters.AddWithValue("reason", reason.Trim()); await history.ExecuteNonQueryAsync(cancellationToken); }
            await InsertAuditAsync(connection, transaction, id, $"profile_{next}", actor, reason.Trim(), cancellationToken);
        }, cancellationToken);
    }

    // Inserts pending state only; database uniqueness prevents competing active claims across profiles.
    public async Task AddPendingSourceLinkAsync(Guid id, SourceProduct product, string tenantKey, string sourceEntityId, string displayLabel, string actor, CancellationToken cancellationToken)
    {
        await InTransactionAsync(async (connection, transaction) =>
        {
            await using var command = new NpgsqlCommand("INSERT INTO profile.profile_source_links(source_link_id,profile_id,source_product,tenant_key,source_entity_id,display_label) VALUES (@lid,@id,@product,@tenant,@source,@label)", connection, transaction);
            command.Parameters.AddWithValue("lid", Guid.NewGuid()); command.Parameters.AddWithValue("id", id); command.Parameters.AddWithValue("product", ToDb(product)); command.Parameters.AddWithValue("tenant", tenantKey.Trim()); command.Parameters.AddWithValue("source", sourceEntityId.Trim()); command.Parameters.AddWithValue("label", displayLabel.Trim());
            await command.ExecuteNonQueryAsync(cancellationToken);
            await InsertAuditAsync(connection, transaction, id, "source_link_requested", actor, "Pending local player link added", cancellationToken);
        }, cancellationToken);
    }

    // Deduplicates first, then stages unmatched events instead of guessing identity from payload content.
    public async Task<ProjectionApplyResult> ApplyProjectionAsync(ProfileProjectionEvent projectionEvent, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (projectionEvent.PersonId is Guid personId)
        {
            await LockProjectionPersonAsync(connection,transaction,personId,cancellationToken);
            await using var suppressed = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM profile.privacy_suppressions WHERE suppression_hash=@hash)", connection, transaction);
            suppressed.Parameters.AddWithValue("hash", suppressionHasher.Hash(personId));
            if ((bool)(await suppressed.ExecuteScalarAsync(cancellationToken) ?? false))
            {
                await transaction.CommitAsync(cancellationToken);
                return new(false, false, "suppressed_privacy", null);
            }
        }
        Guid? profileId = null;
        await using (var match = new NpgsqlCommand("SELECT p.profile_id FROM profile.player_profiles p WHERE (@person IS NOT NULL AND p.person_id=@person) OR EXISTS (SELECT 1 FROM profile.profile_source_links l WHERE l.profile_id=p.profile_id AND l.link_status='verified' AND l.source_product=@product AND l.tenant_key=@tenant AND l.source_entity_id=@source) LIMIT 1", connection, transaction))
        { match.Parameters.AddWithValue("person", (object?)projectionEvent.PersonId ?? DBNull.Value); match.Parameters.AddWithValue("product", ToDb(projectionEvent.Product)); match.Parameters.AddWithValue("tenant", projectionEvent.TenantKey); match.Parameters.AddWithValue("source", projectionEvent.SourceEntityId); profileId = (Guid?)await match.ExecuteScalarAsync(cancellationToken); }
        var outcome = profileId is null ? "staged_unmatched" : "received";
        await using var inbox = new NpgsqlCommand("INSERT INTO profile.integration_inbox(event_id,event_type,schema_version,source_product,tenant_key,source_entity_id,person_id,occurred_at,payload,processing_status,processing_reason,profile_id) VALUES (@event,@type,@version,@product,@tenant,@source,@person,@occurred,CAST(@payload AS jsonb),@status,@reason,@profile) ON CONFLICT (event_id) DO NOTHING", connection, transaction);
        inbox.Parameters.AddWithValue("event", projectionEvent.EventId); inbox.Parameters.AddWithValue("type", projectionEvent.EventType); inbox.Parameters.AddWithValue("version", projectionEvent.SchemaVersion); inbox.Parameters.AddWithValue("product", ToDb(projectionEvent.Product)); inbox.Parameters.AddWithValue("tenant", projectionEvent.TenantKey); inbox.Parameters.AddWithValue("source", projectionEvent.SourceEntityId); inbox.Parameters.AddWithValue("person", (object?)projectionEvent.PersonId ?? DBNull.Value); inbox.Parameters.AddWithValue("occurred", projectionEvent.OccurredAt); inbox.Parameters.AddWithValue("payload", projectionEvent.PayloadJson); inbox.Parameters.AddWithValue("status", outcome); inbox.Parameters.AddWithValue("reason", profileId is null ? "No verified identity link" : "Awaiting supported projection handler"); inbox.Parameters.AddWithValue("profile", (object?)profileId ?? DBNull.Value);
        try { JsonDocument.Parse(projectionEvent.PayloadJson); } catch (JsonException) { throw new ArgumentException("Projection payload must be valid JSON."); }
        var inserted = await inbox.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return inserted == 0 ? new(false, true, "duplicate", null) : new(false, false, profileId is null ? outcome : "accepted_for_projection", profileId);
    }

    // Applies one authenticated Tournament result or stages it until the exact Account PersonId owns a local profile.
    public Task<ProjectionApplyResult> ApplyTournamentResultAsync(Guid authenticatedSourceId, string authenticationKeyId, TournamentResultProjectionEnvelope projectionEvent, string payloadJson, CancellationToken cancellationToken) =>
        ApplyTournamentResultCoreAsync(authenticatedSourceId, authenticationKeyId, projectionEvent, payloadJson, false, cancellationToken);

    // Replays only previously authenticated rows for this PersonId after Account creates or reuses the profile.
    public async Task<int> ReprocessTournamentResultsAsync(Guid personId, CancellationToken cancellationToken)
    {
        var rows = new List<(Guid SourceId, string KeyId, TournamentResultProjectionEnvelope Event, string Payload)>();
        await using (var command = dataSource.CreateCommand("""
            SELECT inbox.authenticated_source_id,inbox.authentication_key_id,inbox.event_id,inbox.tenant_key,
              inbox.source_entity_id,inbox.person_id,inbox.occurred_at,inbox.payload::text
            FROM profile.integration_inbox inbox
            WHERE inbox.processing_status='staged_unmatched' AND inbox.event_type='player.result.upsert'
              AND inbox.schema_version=1 AND inbox.source_product='tournament' AND inbox.person_id=@person
              AND inbox.authenticated_source_id IS NOT NULL AND inbox.authentication_key_id IS NOT NULL
            ORDER BY inbox.received_at
            """))
        {
            command.Parameters.AddWithValue("person", personId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var payloadJson = reader.GetString(7);
                var payload = JsonSerializer.Deserialize<TournamentResultProjectionPayload>(payloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                if (payload is null || !Guid.TryParse(reader.GetString(4), out var participantId)) continue;
                rows.Add((reader.GetGuid(0), reader.GetString(1), new TournamentResultProjectionEnvelope(reader.GetGuid(2), "player.result.upsert", 1, "tournament", reader.GetString(3), participantId, reader.GetGuid(5), reader.GetFieldValue<DateTimeOffset>(6), payload), payloadJson));
            }
        }
        var applied = 0;
        foreach (var row in rows)
        {
            var result = await ApplyTournamentResultCoreAsync(row.SourceId, row.KeyId, row.Event, row.Payload, true, cancellationToken);
            if (result.Applied) applied++;
        }
        return applied;
    }

    // Keeps inbox state, verified source linking, result revision, and audit evidence in one local transaction.
    private async Task<ProjectionApplyResult> ApplyTournamentResultCoreAsync(Guid sourceId, string keyId, TournamentResultProjectionEnvelope projectionEvent, string payloadJson, bool existingInbox, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockProjectionPersonAsync(connection, transaction, projectionEvent.PersonId, cancellationToken);
        // The event lock makes simultaneous retries idempotent even when their profile does not exist yet.
        await using (var eventLock = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@event,1))", connection, transaction))
        {
            eventLock.Parameters.AddWithValue("event", projectionEvent.EventId.ToString());
            await eventLock.ExecuteNonQueryAsync(cancellationToken);
        }
        // Suppression takes precedence over duplicate event status, including delayed retries of erased inbox rows.
        await using (var suppressed = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM profile.privacy_suppressions WHERE suppression_hash=@hash)", connection, transaction))
        {
            suppressed.Parameters.AddWithValue("hash", suppressionHasher.Hash(projectionEvent.PersonId));
            if ((bool)(await suppressed.ExecuteScalarAsync(cancellationToken) ?? false)) { await transaction.CommitAsync(cancellationToken); return new(false, false, "suppressed_privacy", null); }
        }
        if (!existingInbox)
        {
            await using var duplicate = new NpgsqlCommand("SELECT processing_status,profile_id,processing_reason FROM profile.integration_inbox WHERE event_id=@event", connection, transaction);
            duplicate.Parameters.AddWithValue("event", projectionEvent.EventId);
            await using var reader = await duplicate.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                Guid? profile = reader.IsDBNull(1) ? null : reader.GetGuid(1);
                var outcome = reader.GetString(0) == "rejected" && !reader.IsDBNull(2) && reader.GetString(2) == "Verified source identity belongs to another profile"
                    ? "identity_conflict" : "duplicate";
                await reader.DisposeAsync(); await transaction.CommitAsync(cancellationToken);
                return new(false, true, outcome, profile);
            }
        }
        else
        {
            await using var pending = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM profile.integration_inbox WHERE event_id=@event AND processing_status='staged_unmatched')", connection, transaction);
            pending.Parameters.AddWithValue("event", projectionEvent.EventId);
            if (!(bool)(await pending.ExecuteScalarAsync(cancellationToken) ?? false))
            {
                await transaction.CommitAsync(cancellationToken);
                return new(false, true, "duplicate", null);
            }
        }
        Guid? profileId;
        await using (var match = new NpgsqlCommand("""
            SELECT profile.profile_id FROM profile.player_profiles profile
            WHERE profile.person_id=@person
            LIMIT 1 FOR UPDATE
            """, connection, transaction))
        {
            match.Parameters.AddWithValue("person", projectionEvent.PersonId);
            profileId = (Guid?)await match.ExecuteScalarAsync(cancellationToken);
        }
        if (profileId is null)
        {
            if (!existingInbox)
            {
                await using var stage = new NpgsqlCommand("""
                    INSERT INTO profile.integration_inbox(event_id,event_type,schema_version,source_product,tenant_key,source_entity_id,person_id,occurred_at,payload,processing_status,processing_reason,authenticated_source_id,authentication_key_id)
                    VALUES(@event,'player.result.upsert',1,'tournament',@tenant,@entity,@person,@occurred,CAST(@payload AS jsonb),'staged_unmatched','Awaiting verified Account profile',@source,@key)
                    """, connection, transaction);
                AddInboxParameters(stage, sourceId, keyId, projectionEvent, payloadJson); await stage.ExecuteNonQueryAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
            return new(false, false, "staged_unmatched", null);
        }
        Guid? conflictingProfile;
        await using (var conflict = new NpgsqlCommand("SELECT profile_id FROM profile.profile_source_links WHERE source_product='tournament' AND tenant_key=@tenant AND source_entity_id=@entity AND link_status<>'revoked' FOR UPDATE", connection, transaction))
        {
            conflict.Parameters.AddWithValue("tenant", projectionEvent.TenantKey); conflict.Parameters.AddWithValue("entity", projectionEvent.SourceEntityId.ToString());
            conflictingProfile = (Guid?)await conflict.ExecuteScalarAsync(cancellationToken);
        }
        if (conflictingProfile is not null && conflictingProfile != profileId)
        {
            await SetInboxOutcomeAsync(connection, transaction, sourceId, keyId, projectionEvent, payloadJson, existingInbox, "rejected", "Verified source identity belongs to another profile", profileId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(false, false, "identity_conflict", profileId);
        }
        await using (var link = new NpgsqlCommand("""
            INSERT INTO profile.profile_source_links(source_link_id,profile_id,source_product,tenant_key,source_entity_id,display_label,link_status,verified_at)
            VALUES(@link,@profile,'tournament',@tenant,@entity,@label,'verified',CURRENT_TIMESTAMP)
            ON CONFLICT (source_product,tenant_key,source_entity_id) WHERE link_status<>'revoked'
            DO UPDATE SET display_label=EXCLUDED.display_label,link_status='verified',verified_at=COALESCE(profile.profile_source_links.verified_at,CURRENT_TIMESTAMP),revoked_at=NULL
            WHERE profile.profile_source_links.profile_id=EXCLUDED.profile_id
            """, connection, transaction))
        {
            link.Parameters.AddWithValue("link", Guid.NewGuid());
            link.Parameters.AddWithValue("profile", profileId.Value);
            link.Parameters.AddWithValue("tenant", projectionEvent.TenantKey);
            link.Parameters.AddWithValue("entity", projectionEvent.SourceEntityId.ToString());
            link.Parameters.AddWithValue("label", projectionEvent.Payload.SourceLabel);
            if (await link.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                await SetInboxOutcomeAsync(connection, transaction, sourceId, keyId, projectionEvent, payloadJson, existingInbox, "rejected", "Verified source identity belongs to another profile", profileId, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return new(false, false, "identity_conflict", profileId);
            }
        }
        int? currentRevision;
        await using (var revision = new NpgsqlCommand("SELECT source_revision FROM profile.player_results WHERE source_product='tournament' AND tenant_key=@tenant AND source_event_id=@source_event AND profile_id=@profile FOR UPDATE", connection, transaction))
        {
            revision.Parameters.AddWithValue("tenant", projectionEvent.TenantKey); revision.Parameters.AddWithValue("source_event", projectionEvent.Payload.SourceEventId.ToString()); revision.Parameters.AddWithValue("profile", profileId.Value);
            currentRevision = (int?)await revision.ExecuteScalarAsync(cancellationToken);
        }
        if (currentRevision is not null && currentRevision >= projectionEvent.Payload.SourceRevision)
        {
            await SetInboxOutcomeAsync(connection, transaction, sourceId, keyId, projectionEvent, payloadJson, existingInbox, "rejected", "Source revision is not newer", profileId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(false, false, "stale_revision", profileId);
        }
        await using (var result = new NpgsqlCommand("""
            INSERT INTO profile.player_results(result_id,profile_id,source_product,tenant_key,source_event_id,event_name,discipline,played_on,placement,field_size,matches_won,matches_lost,source_revision,source_occurred_at,last_projection_event_id)
            VALUES(@result,@profile,'tournament',@tenant,@source_event,@name,@discipline,@played,@place,@field,@wins,@losses,@revision,@occurred,@projection)
            ON CONFLICT (source_product,tenant_key,source_event_id,profile_id) DO UPDATE SET
              event_name=EXCLUDED.event_name,discipline=EXCLUDED.discipline,played_on=EXCLUDED.played_on,
              placement=EXCLUDED.placement,field_size=EXCLUDED.field_size,matches_won=EXCLUDED.matches_won,matches_lost=EXCLUDED.matches_lost,
              source_revision=EXCLUDED.source_revision,source_occurred_at=EXCLUDED.source_occurred_at,last_projection_event_id=EXCLUDED.last_projection_event_id,retracted_at=NULL
            """, connection, transaction))
        {
            result.Parameters.AddWithValue("result", Guid.NewGuid()); result.Parameters.AddWithValue("profile", profileId.Value); result.Parameters.AddWithValue("tenant", projectionEvent.TenantKey); result.Parameters.AddWithValue("source_event", projectionEvent.Payload.SourceEventId.ToString()); result.Parameters.AddWithValue("name", projectionEvent.Payload.EventName); result.Parameters.AddWithValue("discipline", projectionEvent.Payload.Discipline); result.Parameters.AddWithValue("played", projectionEvent.Payload.PlayedOn); result.Parameters.AddWithValue("place", projectionEvent.Payload.Placement); result.Parameters.AddWithValue("field", projectionEvent.Payload.FieldSize); result.Parameters.AddWithValue("wins", projectionEvent.Payload.MatchesWon); result.Parameters.AddWithValue("losses", projectionEvent.Payload.MatchesLost); result.Parameters.AddWithValue("revision", projectionEvent.Payload.SourceRevision); result.Parameters.AddWithValue("occurred", projectionEvent.OccurredAt); result.Parameters.AddWithValue("projection", projectionEvent.EventId); await result.ExecuteNonQueryAsync(cancellationToken);
        }
        await SetInboxOutcomeAsync(connection, transaction, sourceId, keyId, projectionEvent, payloadJson, existingInbox, "applied", "Verified Tournament result applied", profileId, cancellationToken);
        await InsertAuditAsync(connection, transaction, profileId.Value, "tournament_result_projected", $"tournament:{projectionEvent.TenantKey}", "Verified Tournament result applied", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(true, false, "applied", profileId);
    }

    // Prevent simultaneous erasure from missing an incoming identity-bearing event.
    internal static async Task LockProjectionPersonAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid personId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@person,0))", connection, transaction);
        command.Parameters.AddWithValue("person", personId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddInboxParameters(NpgsqlCommand command, Guid sourceId, string keyId, TournamentResultProjectionEnvelope projectionEvent, string payloadJson)
    {
        command.Parameters.AddWithValue("event", projectionEvent.EventId); command.Parameters.AddWithValue("tenant", projectionEvent.TenantKey); command.Parameters.AddWithValue("entity", projectionEvent.SourceEntityId.ToString()); command.Parameters.AddWithValue("person", projectionEvent.PersonId); command.Parameters.AddWithValue("occurred", projectionEvent.OccurredAt); command.Parameters.AddWithValue("payload", payloadJson); command.Parameters.AddWithValue("source", sourceId); command.Parameters.AddWithValue("key", keyId);
    }

    private static async Task SetInboxOutcomeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid sourceId, string keyId, TournamentResultProjectionEnvelope projectionEvent, string payloadJson, bool existingInbox, string status, string reason, Guid? profileId, CancellationToken cancellationToken)
    {
        var sql = existingInbox
            ? "UPDATE profile.integration_inbox SET processing_status=@status,processing_reason=@reason,profile_id=@profile WHERE event_id=@event"
            : "INSERT INTO profile.integration_inbox(event_id,event_type,schema_version,source_product,tenant_key,source_entity_id,person_id,occurred_at,payload,processing_status,processing_reason,profile_id,authenticated_source_id,authentication_key_id) VALUES(@event,'player.result.upsert',1,'tournament',@tenant,@entity,@person,@occurred,CAST(@payload AS jsonb),@status,@reason,@profile,@source,@key)";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        AddInboxParameters(command, sourceId, keyId, projectionEvent, payloadJson); command.Parameters.AddWithValue("status", status); command.Parameters.AddWithValue("reason", reason); command.Parameters.AddWithValue("profile", (object?)profileId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Removes all profile-owned personal data transactionally, leaving only keyed suppression and receipt evidence.
    public async Task<PlayerDataErasureResult> ErasePlayerDataAsync(PlayerDataErasureDirective directive, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockProjectionPersonAsync(connection, transaction, directive.PersonId, cancellationToken);
        await using (var allowAuditRemoval = new NpgsqlCommand("SELECT set_config('pocketrankings.privacy_erasure','on',true)", connection, transaction))
            await allowAuditRemoval.ExecuteNonQueryAsync(cancellationToken);
        await using (var duplicate = new NpgsqlCommand("""
            SELECT r.profiles_deleted,EXISTS(SELECT 1 FROM profile.privacy_suppressions s
                WHERE s.first_request_id=r.request_id AND s.suppression_hash=@hash)
            FROM profile.privacy_erasure_receipts r WHERE r.request_id=@request
            """,connection,transaction))
        {
            duplicate.Parameters.AddWithValue("request",directive.RequestId);
            duplicate.Parameters.AddWithValue("hash",suppressionHasher.Hash(directive.PersonId));
            await using var reader=await duplicate.ExecuteReaderAsync(cancellationToken);
            if(await reader.ReadAsync(cancellationToken))
            {
                var count=reader.GetInt32(0);
                var matchingSuppression=reader.GetBoolean(1);
                await reader.DisposeAsync();
                await transaction.CommitAsync(cancellationToken);
                return new(directive.RequestId,matchingSuppression,true,count);
            }
        }

        var profileIds = new List<Guid>();
        await using (var find = new NpgsqlCommand("SELECT profile_id FROM profile.player_profiles WHERE person_id=@person FOR UPDATE", connection, transaction))
        {
            find.Parameters.AddWithValue("person", directive.PersonId);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) profileIds.Add(reader.GetGuid(0));
        }

        // Clears inbox identity and payload before profile deletion so its foreign key cannot retain or block erasure.
        await using (var clearInbox = new NpgsqlCommand("UPDATE profile.integration_inbox SET person_id=NULL, profile_id=NULL, source_entity_id='', payload='{}'::jsonb, processing_status='rejected', processing_reason='Removed by irreversible privacy request' WHERE person_id=@person OR profile_id = ANY(@profiles)", connection, transaction))
        {
            clearInbox.Parameters.AddWithValue("person", directive.PersonId);
            clearInbox.Parameters.AddWithValue("profiles", profileIds.ToArray());
            await clearInbox.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var profileId in profileIds)
        {
            foreach (var table in new[] { "player_social_links", "player_results", "player_achievements", "profile_source_links", "profile_status_history", "profile_audit_log" })
            {
                await using var deleteChild = new NpgsqlCommand($"DELETE FROM profile.{table} WHERE profile_id=@profile", connection, transaction);
                deleteChild.Parameters.AddWithValue("profile", profileId);
                await deleteChild.ExecuteNonQueryAsync(cancellationToken);
            }
            await using var deleteProfile = new NpgsqlCommand("DELETE FROM profile.player_profiles WHERE profile_id=@profile", connection, transaction);
            deleteProfile.Parameters.AddWithValue("profile", profileId);
            await deleteProfile.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var suppression = new NpgsqlCommand("INSERT INTO profile.privacy_suppressions(suppression_hash,first_request_id) VALUES (@hash,@request) ON CONFLICT (suppression_hash) DO NOTHING", connection, transaction))
        {
            suppression.Parameters.AddWithValue("hash", suppressionHasher.Hash(directive.PersonId));
            suppression.Parameters.AddWithValue("request", directive.RequestId);
            await suppression.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var receipt = new NpgsqlCommand("INSERT INTO profile.privacy_erasure_receipts(request_id,token_id,profiles_deleted) VALUES (@request,@token,@count)", connection, transaction))
        {
            receipt.Parameters.AddWithValue("request", directive.RequestId);
            receipt.Parameters.AddWithValue("token", directive.TokenId);
            receipt.Parameters.AddWithValue("count", profileIds.Count);
            await receipt.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(directive.RequestId, true, false, profileIds.Count);
    }

    // Reads append-only audit history newest first for management review.
    public async Task<IReadOnlyList<ProfileAuditEntry>> ListAuditAsync(Guid id, CancellationToken cancellationToken)
    {
        var entries = new List<ProfileAuditEntry>();
        await using var command = dataSource.CreateCommand("SELECT audit_id,profile_id,action,actor,reason,occurred_at FROM profile.profile_audit_log WHERE profile_id=@id ORDER BY occurred_at DESC"); command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) entries.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetFieldValue<DateTimeOffset>(5)));
        return entries;
    }

    // Builds complete immutable aggregate records from product-owned tables, avoiding mutable navigation state.
    private async Task<IReadOnlyList<PlayerProfile>> LoadProfilesAsync(string filter, object? lookup, CancellationToken cancellationToken)
    {
        var profiles = new List<PlayerProfile>();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"SELECT profile_id,public_id,person_id,slug,display_name,headline,biography,home_room,locality,region,country_code,primary_discipline,profile_status,created_at,updated_at FROM profile.player_profiles p {filter}", connection);
        if (lookup is Guid id) command.Parameters.AddWithValue("profile_id", id); else if (lookup is string slug) command.Parameters.AddWithValue("lookup", slug);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<(Guid Id, Guid PublicId, Guid? PersonId, string Slug, string Name, string Headline, string Bio, string Room, string Locality, string Region, string Country, string Discipline, ProfileStatus Status, DateTimeOffset Created, DateTimeOffset Updated)>();
        while (await reader.ReadAsync(cancellationToken)) rows.Add((reader.GetGuid(0),reader.GetGuid(1),reader.IsDBNull(2)?null:reader.GetGuid(2),reader.GetString(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetString(7),reader.GetString(8),reader.GetString(9),reader.GetString(10),reader.GetString(11),ParseStatus(reader.GetString(12)),reader.GetFieldValue<DateTimeOffset>(13),reader.GetFieldValue<DateTimeOffset>(14)));
        await reader.CloseAsync();
        foreach (var row in rows) profiles.Add(new PlayerProfile(row.Id,row.PublicId,row.PersonId,row.Slug,row.Name,row.Headline,row.Bio,row.Room,row.Locality,row.Region,row.Country,row.Discipline,row.Status,row.Created,row.Updated,await LoadLinksAsync(connection,row.Id,cancellationToken),await LoadAchievementsAsync(connection,row.Id,cancellationToken),await LoadResultsAsync(connection,row.Id,cancellationToken),await LoadSocialAsync(connection,row.Id,cancellationToken)));
        return profiles;
    }

    // Loads every local identity claim so public and management views can show its exact verification state.
    private static async Task<IReadOnlyList<ProfileSourceLink>> LoadLinksAsync(NpgsqlConnection connection, Guid id, CancellationToken token) { var list=new List<ProfileSourceLink>(); await using var c=new NpgsqlCommand("SELECT source_link_id,source_product,tenant_key,source_entity_id,display_label,link_status,linked_at,verified_at,revoked_at FROM profile.profile_source_links WHERE profile_id=@id",connection);c.Parameters.AddWithValue("id",id);await using var r=await c.ExecuteReaderAsync(token);while(await r.ReadAsync(token))list.Add(new(r.GetGuid(0),ParseProduct(r.GetString(1)),r.GetString(2),r.GetString(3),r.GetString(4),Enum.Parse<SourceLinkStatus>(r.GetString(5),true),r.GetFieldValue<DateTimeOffset>(6),r.IsDBNull(7)?null:r.GetFieldValue<DateTimeOffset>(7),r.IsDBNull(8)?null:r.GetFieldValue<DateTimeOffset>(8)));return list; }
    // Omits retracted accomplishments from the current profile while retaining their database history.
    private static async Task<IReadOnlyList<PlayerAchievement>> LoadAchievementsAsync(NpgsqlConnection connection, Guid id, CancellationToken token) { var list=new List<PlayerAchievement>();await using var c=new NpgsqlCommand("SELECT achievement_id,title,description,discipline,achieved_on,source_kind,source_label,evidence_url,recorded_at FROM profile.player_achievements WHERE profile_id=@id AND retracted_at IS NULL ORDER BY achieved_on DESC",connection);c.Parameters.AddWithValue("id",id);await using var r=await c.ExecuteReaderAsync(token);while(await r.ReadAsync(token))list.Add(new(r.GetGuid(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetFieldValue<DateOnly>(4),ParseAchievementSource(r.GetString(5)),r.GetString(6),r.IsDBNull(7)?null:r.GetString(7),r.GetFieldValue<DateTimeOffset>(8)));return list; }
    // Includes retraction timestamps because the statistics calculator is the single active-result filter.
    private static async Task<IReadOnlyList<PlayerResult>> LoadResultsAsync(NpgsqlConnection connection, Guid id, CancellationToken token) { var list=new List<PlayerResult>();await using var c=new NpgsqlCommand("SELECT result_id,source_product,tenant_key,source_event_id,event_name,discipline,played_on,placement,field_size,matches_won,matches_lost,recorded_at,retracted_at FROM profile.player_results WHERE profile_id=@id ORDER BY played_on DESC",connection);c.Parameters.AddWithValue("id",id);await using var r=await c.ExecuteReaderAsync(token);while(await r.ReadAsync(token))list.Add(new(r.GetGuid(0),ParseProduct(r.GetString(1)),r.GetString(2),r.GetString(3),r.GetString(4),r.GetString(5),r.GetFieldValue<DateOnly>(6),r.GetInt32(7),r.GetInt32(8),r.GetInt32(9),r.GetInt32(10),r.GetFieldValue<DateTimeOffset>(11),r.IsDBNull(12)?null:r.GetFieldValue<DateTimeOffset>(12)));return list; }
    // Loads only the two allowlisted providers represented by the database constraint.
    private static async Task<IReadOnlyList<PlayerSocialLink>> LoadSocialAsync(NpgsqlConnection connection, Guid id, CancellationToken token) { var list=new List<PlayerSocialLink>();await using var c=new NpgsqlCommand("SELECT social_link_id,provider,public_url,embed_enabled,updated_at FROM profile.player_social_links WHERE profile_id=@id ORDER BY provider",connection);c.Parameters.AddWithValue("id",id);await using var r=await c.ExecuteReaderAsync(token);while(await r.ReadAsync(token))list.Add(new(r.GetGuid(0),r.GetString(1)=="facebook"?SocialProvider.Facebook:SocialProvider.X,r.GetString(2),r.GetBoolean(3),r.GetFieldValue<DateTimeOffset>(4)));return list; }

    // Ensures every multi-row mutation either records its audit evidence or makes no change.
    private async Task InTransactionAsync(Func<NpgsqlConnection,NpgsqlTransaction,Task> action, CancellationToken token) { await using var connection=await dataSource.OpenConnectionAsync(token);await using var transaction=await connection.BeginTransactionAsync(token);await action(connection,transaction);await transaction.CommitAsync(token); }
    // Uses one audit insertion path so every mutation records the same minimum evidence.
    private static async Task InsertAuditAsync(NpgsqlConnection connection,NpgsqlTransaction transaction,Guid id,string action,string actor,string reason,CancellationToken token) { await using var command=new NpgsqlCommand("INSERT INTO profile.profile_audit_log(audit_id,profile_id,action,actor,reason) VALUES (@audit,@id,@action,@actor,@reason)",connection,transaction);command.Parameters.AddWithValue("audit",Guid.NewGuid());command.Parameters.AddWithValue("id",id);command.Parameters.AddWithValue("action",action);command.Parameters.AddWithValue("actor",actor);command.Parameters.AddWithValue("reason",reason);await command.ExecuteNonQueryAsync(token); }
    // Persists normalized URLs only after the shared provider policy succeeds.
    private static async Task InsertSocialAsync(NpgsqlConnection connection,NpgsqlTransaction transaction,Guid id,string provider,string url,bool enabled,CancellationToken token) { await using var command=new NpgsqlCommand("INSERT INTO profile.player_social_links(social_link_id,profile_id,provider,public_url,embed_enabled) VALUES (@social,@id,@provider,@url,@enabled)",connection,transaction);command.Parameters.AddWithValue("social",Guid.NewGuid());command.Parameters.AddWithValue("id",id);command.Parameters.AddWithValue("provider",provider);command.Parameters.AddWithValue("url",url);command.Parameters.AddWithValue("enabled",enabled);await command.ExecuteNonQueryAsync(token); }
    // Converts a zero-row update into an explicit missing-profile failure rather than a false success.
    private static async Task RequireChangedAsync(NpgsqlCommand command,CancellationToken token) { if(await command.ExecuteNonQueryAsync(token)==0)throw new KeyNotFoundException("Profile not found."); }
    // Keeps enum persistence stable and independent of CLR casing.
    private static string ToDb(ProfileStatus value)=>value.ToString().ToLowerInvariant();
    // Uses the same stable lowercase representation for producer names.
    private static string ToDb(SourceProduct value)=>value.ToString().ToLowerInvariant();
    // Restores database lifecycle values to the public model.
    private static ProfileStatus ParseStatus(string value)=>Enum.Parse<ProfileStatus>(value,true);
    // Restores the constrained source-product token to the public model.
    private static SourceProduct ParseProduct(string value)=>Enum.Parse<SourceProduct>(value,true);
    // Maps underscore-delimited provenance values without presenting them as raw UI terms.
    private static AchievementSource ParseAchievementSource(string value)=>value switch{"league_verified"=>AchievementSource.LeagueVerified,"tournament_verified"=>AchievementSource.TournamentVerified,"community_endorsed"=>AchievementSource.CommunityEndorsed,_=>AchievementSource.PlayerReported};
}

// Applies the checked-in idempotent schema in the separate migration command, or Development startup.
public sealed class PostgresSchemaInitializer(NpgsqlDataSource dataSource, IWebHostEnvironment environment)
{
    internal static async Task ApplyAsync(string connectionString, string contentRoot, CancellationToken cancellationToken)
    {
        await using var source = NpgsqlDataSource.Create(connectionString);
        await ApplyFilesAsync(source,contentRoot,cancellationToken);
    }

    // Reads the deployed migration artifact so the running image and repository share one source of truth.
    public Task InitializeAsync(CancellationToken cancellationToken) => ApplyFilesAsync(dataSource,environment.ContentRootPath,cancellationToken);

    private static async Task ApplyFilesAsync(NpgsqlDataSource dataSource,string contentRoot,CancellationToken cancellationToken)
    {
        foreach (var path in Directory.GetFiles(Path.Combine(contentRoot, "Database"), "*.sql").OrderBy(path => path, StringComparer.Ordinal))
        {
            await using var command = dataSource.CreateCommand(await File.ReadAllTextAsync(path, cancellationToken));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
