using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PocketRankingsPlayerProfile.Models;

namespace PocketRankingsPlayerProfile.Services;

// Verifies Account's short-lived RS256 proof locally so public profile reads never depend on Account availability.
public sealed class AccountIdentityHandoffVerifier : IDisposable
{
    private readonly RSA? publicKey;

    public AccountIdentityHandoffVerifier(IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("AccountSignIn:Enabled")) return;
        var pem = configuration["AccountSignIn:PublicKeyPem"];
        if (string.IsNullOrWhiteSpace(pem)) return;
        publicKey = RSA.Create();
        publicKey.ImportFromPem(pem);
    }

    public bool IsConfigured => publicKey is not null;

    // Rejects every unrecognized claim or time shape and never returns partially trusted data.
    public bool TryVerify(string token, DateTimeOffset now, out AccountIdentityClaim? claim)
    {
        claim = null;
        if (publicKey is null || string.IsNullOrWhiteSpace(token)) return false;
        try
        {
            var parts = token.Split('.');
            if (parts.Length != 3) return false;
            using var header = JsonDocument.Parse(Decode(parts[0]));
            var headerRoot = header.RootElement;
            if (headerRoot.GetProperty("alg").GetString() != "RS256" ||
                headerRoot.GetProperty("kid").GetString() != "account-1") return false;
            if (!publicKey.VerifyData(
                    Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}"),
                    DecodeBytes(parts[2]),
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pkcs1)) return false;

            using var payload = JsonDocument.Parse(Decode(parts[1]));
            var root = payload.RootElement;
            if (root.GetProperty("iss").GetString() != "pocketrankings-account" ||
                root.GetProperty("aud").GetString() != "player_profile") return false;
            var issued = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("iat").GetInt64());
            var expires = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("exp").GetInt64());
            if (issued > now.AddSeconds(30) || expires <= now || expires <= issued || expires - issued > TimeSpan.FromMinutes(5)) return false;
            var personId = Guid.Parse(root.GetProperty("sub").GetString() ?? "");
            var tokenId = Guid.Parse(root.GetProperty("jti").GetString() ?? "");
            var displayName = root.GetProperty("name").GetString()?.Trim() ?? "";
            if (displayName.Length is < 1 or > 80) return false;
            claim = new(personId, tokenId, displayName, issued, expires);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or KeyNotFoundException or InvalidOperationException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static string Decode(string value) => Encoding.UTF8.GetString(DecodeBytes(value));
    private static byte[] DecodeBytes(string value)
    {
        value = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(value.PadRight(value.Length + (4 - value.Length % 4) % 4, '='));
    }

    public void Dispose() => publicKey?.Dispose();
}

public interface IProfileIdentityStore
{
    Task<ProfileIdentityClaimResult> ClaimIdentityAsync(AccountIdentityClaim claim, string jtiHash, string sessionHash, DateTimeOffset now, DateTimeOffset sessionExpiresAt, CancellationToken cancellationToken);
    Task<ProfileSessionValidation?> ValidateSessionAsync(string sessionHash, DateTimeOffset now, CancellationToken cancellationToken);
    Task RevokeSessionAsync(string sessionHash, DateTimeOffset now, CancellationToken cancellationToken);
}

// Owns correlation secrets, keyed hashes, and local session lifecycles outside MVC controllers.
public sealed class ProfileIdentityAccessService
{
    public const string SessionClaim = "player_profile_session";
    public const string CorrelationCookie = "PocketRankings.PlayerProfile.Correlation";
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(24);
    private readonly IProfileIdentityStore store;
    private readonly IPlayerProfileStore profiles;
    private readonly ILogger<ProfileIdentityAccessService> logger;
    private readonly byte[]? hashKey;

    public ProfileIdentityAccessService(IProfileIdentityStore store, IPlayerProfileStore profiles, ILogger<ProfileIdentityAccessService> logger, IConfiguration configuration)
    {
        this.store = store;
        this.profiles = profiles;
        this.logger = logger;
        try
        {
            var decoded = Convert.FromBase64String(configuration["Security:FoundationHashKey"] ?? "");
            hashKey = decoded.Length >= 32 ? decoded : null;
        }
        catch (FormatException) { hashKey = null; }
    }

    public bool IsConfigured => hashKey is not null;
    public string CreateCorrelationSecret() => CreateSecret();

    public bool CorrelationMatches(string expected, string returned) =>
        !string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(returned) &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(returned));

    public async Task<ProfileIdentityClaimResult> ClaimAsync(AccountIdentityClaim claim, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (hashKey is null) return new(ProfileIdentityClaimStatus.Conflict, null);
        var sessionHandle = CreateSecret();
        var result = await store.ClaimIdentityAsync(
            claim,
            Hash("identity-handoff-jti", claim.TokenId.ToString("N")),
            Hash("player-session", sessionHandle),
            now,
            now.Add(SessionLifetime),
            cancellationToken);
        if (result is not { Status: ProfileIdentityClaimStatus.Success, Grant: { } grant }) return result;
        try { await profiles.ReprocessTournamentResultsAsync(claim.PersonId, cancellationToken); }
        catch (Exception) { logger.LogWarning("Staged Tournament result replay will be retried after a later verified sign-in."); }
        return new(ProfileIdentityClaimStatus.Success, grant with { SessionHandle = sessionHandle });
    }

    public Task<ProfileSessionValidation?> ValidateSessionAsync(string handle, DateTimeOffset now, CancellationToken cancellationToken) =>
        hashKey is null || string.IsNullOrWhiteSpace(handle)
            ? Task.FromResult<ProfileSessionValidation?>(null)
            : store.ValidateSessionAsync(Hash("player-session", handle), now, cancellationToken);

    public Task RevokeSessionAsync(string handle, DateTimeOffset now, CancellationToken cancellationToken) =>
        hashKey is null || string.IsNullOrWhiteSpace(handle)
            ? Task.CompletedTask
            : store.RevokeSessionAsync(Hash("player-session", handle), now, cancellationToken);

    private string Hash(string domain, string value)
    {
        using var hmac = new HMACSHA256(hashKey!);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{domain}\n{value}"))).ToLowerInvariant();
    }

    private static string CreateSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
