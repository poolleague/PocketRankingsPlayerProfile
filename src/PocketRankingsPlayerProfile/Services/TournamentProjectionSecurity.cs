using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using PocketRankingsPlayerProfile.Models;

namespace PocketRankingsPlayerProfile.Services;

// Keeps the receiver dark until its exact source registry and route are deliberately activated.
public sealed class TournamentProjectionReceiverOptions(IConfiguration configuration)
{
    public bool Enabled { get; } = configuration.GetValue<bool>("TournamentProjectionReceiver:Enabled");
    public const int MaximumBodyBytes = 32 * 1024;
}

public interface ITournamentProjectionSourceStore
{
    Task<TournamentProjectionSource?> FindActiveKeyAsync(string tenantKey, string keyId, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class DisabledTournamentProjectionSourceStore : ITournamentProjectionSourceStore
{
    public Task<TournamentProjectionSource?> FindActiveKeyAsync(string tenantKey, string keyId, DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult<TournamentProjectionSource?>(null);
}

// Selects only an active installation key inside its approved validity window, including bounded rotation overlap.
public sealed class PostgresTournamentProjectionSourceStore(NpgsqlDataSource dataSource) : ITournamentProjectionSourceStore
{
    public async Task<TournamentProjectionSource?> FindActiveKeyAsync(string tenantKey, string keyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT source.source_id,source.tenant_key,source.display_label,key.key_id,key.public_key_pem
            FROM profile.integration_sources source
            JOIN profile.integration_source_keys key ON key.source_id=source.source_id
            WHERE source.source_product='tournament' AND source.source_status='active'
              AND source.tenant_key=@tenant AND key.key_id=@key
              AND key.revoked_at IS NULL AND key.valid_from<=@now
              AND (key.valid_until IS NULL OR key.valid_until>@now)
            """);
        command.Parameters.AddWithValue("tenant", tenantKey); command.Parameters.AddWithValue("key", keyId); command.Parameters.AddWithValue("now", now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)) : null;
    }
}

// Verifies the detached body binding before any event can affect profile identity or statistics.
public sealed class TournamentProjectionProofVerifier(ITournamentProjectionSourceStore sources)
{
    public async Task<TournamentProjectionSource?> VerifyAsync(string token, TournamentResultProjectionEnvelope envelope, ReadOnlyMemory<byte> body, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3) return null;
            using var header = JsonDocument.Parse(Decode(parts[0]));
            var keyId = header.RootElement.GetProperty("kid").GetString() ?? "";
            if (header.RootElement.GetProperty("alg").GetString() != "RS256" || header.RootElement.GetProperty("typ").GetString() != "JWT" || keyId.Length is < 1 or > 80) return null;
            using var payload = JsonDocument.Parse(Decode(parts[1]));
            var root = payload.RootElement;
            var installation = root.GetProperty("installation").GetString() ?? "";
            var source = await sources.FindActiveKeyAsync(installation, keyId, now, cancellationToken);
            if (source is null || installation != envelope.TenantKey || source.TenantKey != installation || source.KeyId != keyId) return null;
            using var rsa = RSA.Create(); rsa.ImportFromPem(source.PublicKeyPem);
            if (!rsa.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), DecodeBytes(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return null;
            var issued = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("iat").GetInt64());
            var expires = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("exp").GetInt64());
            if (root.GetProperty("iss").GetString() != "pocketrankings-tournament"
                || root.GetProperty("aud").GetString() != "player-profile-events"
                || root.GetProperty("purpose").GetString() != "player_result_projection"
                || root.GetProperty("event_id").GetGuid() != envelope.EventId
                || root.GetProperty("jti").GetGuid() == Guid.Empty
                || issued > now.AddSeconds(30) || expires <= now || expires <= issued || expires - issued > TimeSpan.FromMinutes(5)) return null;
            var expectedHash = DecodeBytes(root.GetProperty("body_sha256").GetString() ?? "");
            return expectedHash.Length == 32 && CryptographicOperations.FixedTimeEquals(expectedHash, SHA256.HashData(body.Span)) ? source : null;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException or FormatException or JsonException or KeyNotFoundException or InvalidOperationException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static byte[] Decode(string value) => DecodeBytes(value);
    private static byte[] DecodeBytes(string value)
    {
        value = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(value.PadRight(value.Length + (4 - value.Length % 4) % 4, '='));
    }
}

// Rejects unsupported and unbounded source data before opening a projection transaction.
public static class TournamentResultProjectionValidator
{
    public static bool IsValid(TournamentResultProjectionEnvelope value) =>
        value.EventId != Guid.Empty && value.EventType == "player.result.upsert" && value.SchemaVersion == 1
        && value.SourceProduct == "tournament" && value.PersonId != Guid.Empty && value.SourceEntityId != Guid.Empty
        && System.Text.RegularExpressions.Regex.IsMatch(value.TenantKey ?? "", "^[a-z0-9](?:[a-z0-9-]{1,98}[a-z0-9])$")
        && value.OccurredAt != default && value.Payload is not null
        && value.Payload.SourceEventId != Guid.Empty && value.Payload.SourceRevision > 0 && value.Payload.PlayedOn != default
        && value.Payload.SourceLabel is { Length: >= 1 and <= 100 } && value.Payload.EventName is { Length: >= 1 and <= 160 }
        && value.Payload.Discipline is { Length: >= 1 and <= 40 } && value.Payload.Placement > 0
        && value.Payload.FieldSize >= value.Payload.Placement && value.Payload.FieldSize <= 10000
        && value.Payload.MatchesWon is >= 0 and <= 10000 && value.Payload.MatchesLost is >= 0 and <= 10000;
}
