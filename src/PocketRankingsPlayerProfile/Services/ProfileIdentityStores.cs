using System.Data;
using System.Security.Cryptography;
using Npgsql;
using PocketRankingsPlayerProfile.Models;

namespace PocketRankingsPlayerProfile.Services;

// Gives Development the same replay, profile ownership, and session semantics without pretending to be persistent.
public sealed class DevelopmentProfileIdentityStore(DevelopmentPlayerProfileStore profiles) : IProfileIdentityStore
{
    private readonly object sync = new();
    private readonly Dictionary<string, Guid> consumedHandoffs = [];
    private readonly Dictionary<string, (ProfileSessionValidation Validation, DateTimeOffset ExpiresAt, bool Revoked)> sessions = [];

    public async Task<ProfileIdentityClaimResult> ClaimIdentityAsync(AccountIdentityClaim claim, string jtiHash, string sessionHash, DateTimeOffset now, DateTimeOffset sessionExpiresAt, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            if (consumedHandoffs.ContainsKey(jtiHash)) return new(ProfileIdentityClaimStatus.Replay, null);
        }

        var profile = await profiles.FindByPersonIdAsync(claim.PersonId, cancellationToken);
        var profileId = profile?.Id ?? await profiles.CreateClaimedProfileAsync(claim.PersonId, claim.DisplayName, cancellationToken);
        var validation = new ProfileSessionValidation(profileId, claim.PersonId, claim.DisplayName);
        lock (sync)
        {
            if (!consumedHandoffs.TryAdd(jtiHash, claim.PersonId)) return new(ProfileIdentityClaimStatus.Replay, null);
            sessions[sessionHash] = (validation, sessionExpiresAt, false);
        }
        return new(ProfileIdentityClaimStatus.Success, new(profileId, claim.PersonId, claim.DisplayName, ""));
    }

    public Task<ProfileSessionValidation?> ValidateSessionAsync(string sessionHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            if (!sessions.TryGetValue(sessionHash, out var session) || session.Revoked || session.ExpiresAt <= now)
                return Task.FromResult<ProfileSessionValidation?>(null);
            return Task.FromResult<ProfileSessionValidation?>(session.Validation);
        }
    }

    public Task RevokeSessionAsync(string sessionHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            if (sessions.TryGetValue(sessionHash, out var session)) sessions[sessionHash] = session with { Revoked = true };
        }
        return Task.CompletedTask;
    }
}

// Atomically consumes Account identity proofs, links one PersonId, and creates only product-local sessions.
public sealed class PostgresProfileIdentityStore(NpgsqlDataSource dataSource, PrivacySuppressionHasher suppressionHasher) : IProfileIdentityStore
{
    public async Task<ProfileIdentityClaimResult> ClaimIdentityAsync(AccountIdentityClaim claim, string jtiHash, string sessionHash, DateTimeOffset now, DateTimeOffset sessionExpiresAt, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        // Share the person lock with projection/erasure so a sign-in cannot miss a concurrently staged result.
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await PostgresPlayerProfileStore.LockProjectionPersonAsync(connection, transaction, claim.PersonId, cancellationToken);

        await using (var replay = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM profile.identity_handoff_receipts WHERE jti_hash=@hash)", connection, transaction))
        {
            replay.Parameters.AddWithValue("hash", jtiHash);
            if ((bool)(await replay.ExecuteScalarAsync(cancellationToken) ?? false)) return new(ProfileIdentityClaimStatus.Replay, null);
        }
        await using (var suppressed = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM profile.privacy_suppressions WHERE suppression_hash=@hash)", connection, transaction))
        {
            suppressed.Parameters.AddWithValue("hash", suppressionHasher.Hash(claim.PersonId));
            if ((bool)(await suppressed.ExecuteScalarAsync(cancellationToken) ?? false)) return new(ProfileIdentityClaimStatus.Suppressed, null);
        }

        Guid profileId;
        long generation;
        await using (var find = new NpgsqlCommand("SELECT profile_id,security_generation FROM profile.player_profiles WHERE person_id=@person FOR UPDATE", connection, transaction))
        {
            find.Parameters.AddWithValue("person", claim.PersonId);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                profileId = reader.GetGuid(0);
                generation = reader.GetInt64(1);
            }
            else
            {
                profileId = Guid.NewGuid();
                generation = 1;
            }
        }

        try
        {
            if (generation == 1)
            {
                await using var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM profile.player_profiles WHERE profile_id=@profile)", connection, transaction);
                exists.Parameters.AddWithValue("profile", profileId);
                if (!(bool)(await exists.ExecuteScalarAsync(cancellationToken) ?? false))
                {
                    var slug = $"{ProfileSlug.FromDisplayName(claim.DisplayName)}-{RandomNumberGenerator.GetHexString(4).ToLowerInvariant()}";
                    await using var create = new NpgsqlCommand("INSERT INTO profile.player_profiles(profile_id,public_id,person_id,slug,display_name,primary_discipline,profile_status,security_generation) VALUES(@profile,@public,@person,@slug,@name,'8-ball','draft',1)", connection, transaction);
                    create.Parameters.AddWithValue("profile", profileId);
                    create.Parameters.AddWithValue("public", Guid.NewGuid());
                    create.Parameters.AddWithValue("person", claim.PersonId);
                    create.Parameters.AddWithValue("slug", slug);
                    create.Parameters.AddWithValue("name", claim.DisplayName);
                    await create.ExecuteNonQueryAsync(cancellationToken);
                    await InsertAuditAsync(connection, transaction, profileId, "account_identity_claimed", "player", "Profile created from verified Account identity", cancellationToken);
                }
            }

            await using (var receipt = new NpgsqlCommand("INSERT INTO profile.identity_handoff_receipts(jti_hash,person_id,profile_id,consumed_at) VALUES(@hash,@person,@profile,@now)", connection, transaction))
            {
                receipt.Parameters.AddWithValue("hash", jtiHash);
                receipt.Parameters.AddWithValue("person", claim.PersonId);
                receipt.Parameters.AddWithValue("profile", profileId);
                receipt.Parameters.AddWithValue("now", now);
                await receipt.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var session = new NpgsqlCommand("INSERT INTO profile.player_sessions(session_id,profile_id,person_id,session_hash,security_generation,created_at,last_activity_at,expires_at) VALUES(@session,@profile,@person,@hash,@generation,@now,@now,@expires)", connection, transaction))
            {
                session.Parameters.AddWithValue("session", Guid.NewGuid());
                session.Parameters.AddWithValue("profile", profileId);
                session.Parameters.AddWithValue("person", claim.PersonId);
                session.Parameters.AddWithValue("hash", sessionHash);
                session.Parameters.AddWithValue("generation", generation);
                session.Parameters.AddWithValue("now", now);
                session.Parameters.AddWithValue("expires", sessionExpiresAt);
                await session.ExecuteNonQueryAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
            return new(ProfileIdentityClaimStatus.Success, new(profileId, claim.PersonId, claim.DisplayName, ""));
        }
        catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new(ProfileIdentityClaimStatus.Conflict, null);
        }
    }

    // Revalidates generation and expiry on every request before sliding only the local activity timestamp.
    public async Task<ProfileSessionValidation?> ValidateSessionAsync(string sessionHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(@"
            UPDATE profile.player_sessions sessions SET last_activity_at=@now
            FROM profile.player_profiles profiles
            WHERE sessions.session_hash=@hash AND sessions.profile_id=profiles.profile_id
              AND sessions.security_generation=profiles.security_generation
              AND sessions.revoked_at IS NULL AND sessions.expires_at>@now
            RETURNING profiles.profile_id,profiles.person_id,profiles.display_name;");
        command.Parameters.AddWithValue("hash", sessionHash);
        command.Parameters.AddWithValue("now", now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2))
            : null;
    }

    public async Task RevokeSessionAsync(string sessionHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("UPDATE profile.player_sessions SET revoked_at=COALESCE(revoked_at,@now) WHERE session_hash=@hash");
        command.Parameters.AddWithValue("hash", sessionHash);
        command.Parameters.AddWithValue("now", now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertAuditAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid profileId, string action, string actor, string reason, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("INSERT INTO profile.profile_audit_log(audit_id,profile_id,action,actor,reason) VALUES(@audit,@profile,@action,@actor,@reason)", connection, transaction);
        command.Parameters.AddWithValue("audit", Guid.NewGuid());
        command.Parameters.AddWithValue("profile", profileId);
        command.Parameters.AddWithValue("action", action);
        command.Parameters.AddWithValue("actor", actor);
        command.Parameters.AddWithValue("reason", reason);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
