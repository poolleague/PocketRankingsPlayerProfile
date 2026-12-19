using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PocketRankingsPlayerProfile.Models;
using PocketRankingsPlayerProfile.Services;

namespace PocketRankingsPlayerProfile.Controllers;

// Accepts only registry-authenticated Tournament events and returns a non-identifying idempotent acknowledgement.
[ApiController]
[AllowAnonymous]
[Route("internal/integrations/tournament/v1/events")]
public sealed class TournamentProjectionController(
    TournamentProjectionReceiverOptions options,
    TournamentProjectionProofVerifier verifier,
    IPlayerProfileStore profiles) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [HttpPost]
    [RequestSizeLimit(TournamentProjectionReceiverOptions.MaximumBodyBytes)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        if (!options.Enabled) return NotFound();
        if (Request.ContentLength is > TournamentProjectionReceiverOptions.MaximumBodyBytes) return BadRequest();
        var authorization = Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("PR-Event ", StringComparison.Ordinal)) return Unauthorized();
        await using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0 || buffer.Length > TournamentProjectionReceiverOptions.MaximumBodyBytes) return BadRequest();
        TournamentResultProjectionEnvelope? envelope;
        try { envelope = JsonSerializer.Deserialize<TournamentResultProjectionEnvelope>(buffer.ToArray(), JsonOptions); }
        catch (JsonException) { return BadRequest(); }
        if (envelope is null || !TournamentResultProjectionValidator.IsValid(envelope)) return BadRequest();
        var source = await verifier.VerifyAsync(authorization[9..], envelope, buffer.ToArray(), DateTimeOffset.UtcNow, cancellationToken);
        if (source is null) return Unauthorized();
        var payload = JsonSerializer.Serialize(envelope.Payload, JsonOptions);
        var result = await profiles.ApplyTournamentResultAsync(source.SourceId, source.KeyId, envelope, payload, cancellationToken);
        return Accepted(new TournamentProjectionAcknowledgement(envelope.EventId, result.Outcome));
    }
}
