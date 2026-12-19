namespace PocketRankingsPlayerProfile.Models;

// Mirrors the centrally versioned envelope while keeping its source facts outside profile-management inputs.
public sealed record TournamentResultProjectionEnvelope(
    Guid EventId,
    string EventType,
    int SchemaVersion,
    string SourceProduct,
    string TenantKey,
    Guid SourceEntityId,
    Guid PersonId,
    DateTimeOffset OccurredAt,
    TournamentResultProjectionPayload Payload);

// Contains only the bounded result facts Player Profile is approved to retain.
public sealed record TournamentResultProjectionPayload(
    Guid SourceEventId,
    int SourceRevision,
    string SourceLabel,
    string EventName,
    string Discipline,
    DateOnly PlayedOn,
    int Placement,
    int FieldSize,
    int MatchesWon,
    int MatchesLost);

public sealed record TournamentProjectionAcknowledgement(Guid EventId, string Outcome);

// Returns the authenticated registry identity without exposing key material beyond signature verification.
public sealed record TournamentProjectionSource(Guid SourceId, string TenantKey, string DisplayLabel, string KeyId, string PublicKeyPem);
