using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PocketRankingsPlayerProfile.Models;
using PocketRankingsPlayerProfile.Services;

namespace PocketRankingsPlayerProfile.Tests;

public sealed class TournamentProjectionTests
{
    [Fact]
    public async Task ProofVerifierAcceptsExactSignedBodyAndRejectsTampering()
    {
        using var rsa = RSA.Create(2048);
        var source = new TournamentProjectionSource(Guid.NewGuid(), "fictional-open", "Fictional Open", "key-1", rsa.ExportSubjectPublicKeyInfoPem());
        var verifier = new TournamentProjectionProofVerifier(new FixedSourceStore(source));
        var value = Event(Guid.NewGuid());
        var body = JsonSerializer.SerializeToUtf8Bytes(value);
        var now = DateTimeOffset.UtcNow;
        var proof = Proof(rsa, source, value.EventId, body, now, now.AddMinutes(5));

        Assert.NotNull(await verifier.VerifyAsync(proof, value, body, now, CancellationToken.None));
        Assert.Null(await verifier.VerifyAsync(proof, value, Encoding.UTF8.GetBytes("{}"), now, CancellationToken.None));
        Assert.Null(await verifier.VerifyAsync(proof, value with { TenantKey = "other-open" }, body, now, CancellationToken.None));
    }

    [Fact]
    public async Task ProofVerifierRejectsExpiredAndOverlongProofs()
    {
        using var rsa = RSA.Create(2048);
        var source = new TournamentProjectionSource(Guid.NewGuid(), "fictional-open", "Fictional Open", "key-1", rsa.ExportSubjectPublicKeyInfoPem());
        var verifier = new TournamentProjectionProofVerifier(new FixedSourceStore(source));
        var value = Event(Guid.NewGuid());
        var body = JsonSerializer.SerializeToUtf8Bytes(value);
        var now = DateTimeOffset.UtcNow;

        Assert.Null(await verifier.VerifyAsync(Proof(rsa, source, value.EventId, body, now.AddMinutes(-6), now.AddMinutes(-1)), value, body, now, CancellationToken.None));
        Assert.Null(await verifier.VerifyAsync(Proof(rsa, source, value.EventId, body, now, now.AddMinutes(6)), value, body, now, CancellationToken.None));
    }

    [Fact]
    public async Task ResultStagesUntilExactPersonSignsInThenReplays()
    {
        var store = new DevelopmentPlayerProfileStore();
        var personId = Guid.NewGuid();
        var value = Event(personId);

        var staged = await store.ApplyTournamentResultAsync(Guid.NewGuid(), "key-1", value, "{}", CancellationToken.None);
        Assert.Equal("staged_unmatched", staged.Outcome);

        var unrelatedId = await store.CreateClaimedProfileAsync(Guid.NewGuid(), "Unrelated Player", CancellationToken.None);
        Assert.Equal(0, await store.ReprocessTournamentResultsAsync(personId, CancellationToken.None));
        Assert.Empty((await store.FindByIdAsync(unrelatedId, CancellationToken.None))!.Results);

        var profileId = await store.CreateClaimedProfileAsync(personId, "Fictional Player", CancellationToken.None);
        Assert.Equal(1, await store.ReprocessTournamentResultsAsync(personId, CancellationToken.None));
        var profile = await store.FindByIdAsync(profileId, CancellationToken.None);
        Assert.Single(profile!.Results);
        Assert.Single(profile.SourceLinks, link => link.Product == SourceProduct.Tournament && link.Status == SourceLinkStatus.Verified);
    }

    [Fact]
    public void ProjectionSchemaStoresPublicVerificationMaterialOnly()
    {
        var schema = File.ReadAllText(Path.Combine(FindRoot(), "src", "PocketRankingsPlayerProfile", "Database", "004_tournament_result_projection.sql"));
        Assert.Contains("public_key_pem", schema);
        Assert.Contains("source_revision", schema);
        Assert.Contains("last_projection_event_id", schema);
        Assert.DoesNotContain("private_key", schema, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("email", schema, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", schema, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConflictingVerifiedParticipantCannotMoveResultsToAnotherPerson()
    {
        var store = new DevelopmentPlayerProfileStore();
        var person = Guid.NewGuid();
        var other = Guid.NewGuid();
        var firstProfile = await store.CreateClaimedProfileAsync(person, "Fictional One", CancellationToken.None);
        var secondProfile = await store.CreateClaimedProfileAsync(other, "Fictional Two", CancellationToken.None);
        var value = Event(person);
        Assert.True((await store.ApplyTournamentResultAsync(Guid.NewGuid(), "key-1", value, "{}", CancellationToken.None)).Applied);
        var conflicting = value with { EventId = Guid.NewGuid(), PersonId = other };
        Assert.Equal("identity_conflict", (await store.ApplyTournamentResultAsync(Guid.NewGuid(), "key-1", conflicting, "{}", CancellationToken.None)).Outcome);
        Assert.Single((await store.FindByIdAsync(firstProfile, CancellationToken.None))!.Results);
        Assert.Empty((await store.FindByIdAsync(secondProfile, CancellationToken.None))!.Results);
    }

    [Fact]
    public void ValidatorRejectsNullPayloadAndRequiredStrings()
    {
        var value = Event(Guid.NewGuid());
        Assert.True(TournamentResultProjectionValidator.IsValid(value));
        Assert.False(TournamentResultProjectionValidator.IsValid(value with { Payload = null! }));
        Assert.False(TournamentResultProjectionValidator.IsValid(value with { Payload = value.Payload with { SourceLabel = null! } }));
    }

    // Uses fictional bounded data so the test exercises the public contract without importing product contacts.
    private static TournamentResultProjectionEnvelope Event(Guid personId) => new(
        Guid.NewGuid(), "player.result.upsert", 1, "tournament", "fictional-open", Guid.NewGuid(), personId,
        DateTimeOffset.UtcNow,
        new TournamentResultProjectionPayload(Guid.NewGuid(), 1, "Fictional Open", "Winter Open", "9-ball", new DateOnly(2026, 12, 18), 2, 16, 4, 2));

    // Produces the same body-bound proof the Tournament sender uses, including the five-minute validity ceiling.
    private static string Proof(RSA rsa, TournamentProjectionSource source, Guid eventId, byte[] body, DateTimeOffset issued, DateTimeOffset expires)
    {
        var header = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT", kid = source.KeyId }));
        var payload = Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = "pocketrankings-tournament",
            aud = "player-profile-events",
            purpose = "player_result_projection",
            installation = source.TenantKey,
            event_id = eventId,
            body_sha256 = Encode(SHA256.HashData(body)),
            jti = Guid.NewGuid(),
            iat = issued.ToUnixTimeSeconds(),
            exp = expires.ToUnixTimeSeconds()
        }));
        var unsigned = $"{header}.{payload}";
        return $"{unsigned}.{Encode(rsa.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
    }

    private static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PocketRankingsPlayerProfile.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException();
    }

    private sealed class FixedSourceStore(TournamentProjectionSource source) : ITournamentProjectionSourceStore
    {
        public Task<TournamentProjectionSource?> FindActiveKeyAsync(string tenantKey, string keyId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<TournamentProjectionSource?>(tenantKey == source.TenantKey && keyId == source.KeyId ? source : null);
    }
}
