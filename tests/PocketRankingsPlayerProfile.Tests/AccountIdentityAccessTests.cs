using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PocketRankingsPlayerProfile.Models;
using PocketRankingsPlayerProfile.Services;

namespace PocketRankingsPlayerProfile.Tests;

public sealed class AccountIdentityAccessTests
{
    [Fact]
    public void VerifierAcceptsExactAccountIdentityContract()
    {
        using var rsa = RSA.Create(2048);
        using var verifier = Verifier(rsa);
        var now = DateTimeOffset.UtcNow;

        Assert.True(verifier.TryVerify(Token(rsa, "player_profile", now, now.AddMinutes(5)), now, out var claim));
        Assert.NotNull(claim);
        Assert.Equal("Fictional Player", claim!.DisplayName);
    }

    [Theory]
    [InlineData("tournament", 0)]
    [InlineData("player_profile", -10)]
    public void VerifierRejectsWrongAudienceAndExpiredProof(string audience, int expiresMinutes)
    {
        using var rsa = RSA.Create(2048);
        using var verifier = Verifier(rsa);
        var now = DateTimeOffset.UtcNow;
        Assert.False(verifier.TryVerify(Token(rsa, audience, now.AddMinutes(-15), now.AddMinutes(expiresMinutes)), now, out _));
    }

    [Fact]
    public void VerifierRejectsTamperedProof()
    {
        using var rsa = RSA.Create(2048);
        using var verifier = Verifier(rsa);
        var now = DateTimeOffset.UtcNow;
        var token = Token(rsa, "player_profile", now, now.AddMinutes(5));
        var parts = token.Split('.');
        parts[1] = (parts[1][0] == 'e' ? 'f' : 'e') + parts[1][1..];
        Assert.False(verifier.TryVerify(string.Join('.', parts), now, out _));
    }

    [Fact]
    public async Task DevelopmentIdentityStoreRejectsReplayAndRevokedSession()
    {
        var profiles = new DevelopmentPlayerProfileStore();
        var store = new DevelopmentProfileIdentityStore(profiles);
        var configuration = Configuration(new Dictionary<string, string?>
        {
            ["Security:FoundationHashKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        });
        var access = new ProfileIdentityAccessService(store, profiles, NullLogger<ProfileIdentityAccessService>.Instance, configuration);
        var now = DateTimeOffset.UtcNow;
        var claim = new AccountIdentityClaim(Guid.NewGuid(), Guid.NewGuid(), "Fictional Player", now, now.AddMinutes(5));

        var first = await access.ClaimAsync(claim, now, CancellationToken.None);
        var replay = await access.ClaimAsync(claim, now, CancellationToken.None);

        Assert.Equal(ProfileIdentityClaimStatus.Success, first.Status);
        Assert.Equal(ProfileIdentityClaimStatus.Replay, replay.Status);
        Assert.NotNull(await access.ValidateSessionAsync(first.Grant!.SessionHandle, now, CancellationToken.None));
        await access.RevokeSessionAsync(first.Grant.SessionHandle, now, CancellationToken.None);
        Assert.Null(await access.ValidateSessionAsync(first.Grant.SessionHandle, now, CancellationToken.None));
    }

    [Fact]
    public void CorrelationRequiresExactSecret()
    {
        var profiles = new DevelopmentPlayerProfileStore();
        var access = new ProfileIdentityAccessService(new DevelopmentProfileIdentityStore(profiles), profiles, NullLogger<ProfileIdentityAccessService>.Instance, Configuration(new Dictionary<string, string?>
        {
            ["Security:FoundationHashKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        }));
        var state = access.CreateCorrelationSecret();
        Assert.True(access.CorrelationMatches(state, state));
        Assert.False(access.CorrelationMatches(state, state + "x"));
        Assert.False(access.CorrelationMatches("", state));
    }

    [Fact]
    public void SchemaContainsHashedHandoffAndSessionContracts()
    {
        var root = FindRoot();
        var schema = File.ReadAllText(Path.Combine(root, "src", "PocketRankingsPlayerProfile", "Database", "003_account_identity_access.sql"));
        Assert.Contains("identity_handoff_receipts", schema);
        Assert.Contains("jti_hash char(64)", schema);
        Assert.Contains("session_hash char(64)", schema);
        Assert.Contains("ON DELETE CASCADE", schema);
        Assert.DoesNotContain("email", schema, StringComparison.OrdinalIgnoreCase);
    }

    private static AccountIdentityHandoffVerifier Verifier(RSA rsa) => new(Configuration(new Dictionary<string, string?>
    {
        ["AccountSignIn:Enabled"] = "true",
        ["AccountSignIn:PublicKeyPem"] = rsa.ExportSubjectPublicKeyInfoPem()
    }));

    private static string Token(RSA rsa, string audience, DateTimeOffset issued, DateTimeOffset expires)
    {
        var header = Encode(JsonSerializer.Serialize(new { alg = "RS256", typ = "JWT", kid = "account-1" }));
        var payload = Encode(JsonSerializer.Serialize(new
        {
            iss = "pocketrankings-account",
            sub = Guid.NewGuid().ToString(),
            aud = audience,
            name = "Fictional Player",
            iat = issued.ToUnixTimeSeconds(),
            exp = expires.ToUnixTimeSeconds(),
            jti = Guid.NewGuid().ToString()
        }));
        var unsigned = $"{header}.{payload}";
        var signature = rsa.SignData(Encoding.UTF8.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{unsigned}.{Encode(signature)}";
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static string Encode(string value) => Encode(Encoding.UTF8.GetBytes(value));
    private static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PocketRankingsPlayerProfile.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException();
    }
}
