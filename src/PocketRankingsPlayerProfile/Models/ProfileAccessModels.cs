namespace PocketRankingsPlayerProfile.Models;

// Carries only Account's signed identity facts; email and Account credentials never enter this product.
public sealed record AccountIdentityClaim(Guid PersonId, Guid TokenId, string DisplayName, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);

// Returns the locally owned profile and raw one-time session handle only to the access controller.
public sealed record ProfileAccessGrant(Guid ProfileId, Guid PersonId, string DisplayName, string SessionHandle);

public sealed record ProfileSessionValidation(Guid ProfileId, Guid PersonId, string DisplayName);

public enum ProfileIdentityClaimStatus { Success, Replay, Suppressed, Conflict }
public sealed record ProfileIdentityClaimResult(ProfileIdentityClaimStatus Status, ProfileAccessGrant? Grant);

public sealed class AccountConnectForm
{
    public string Token { get; init; } = "";
    public string State { get; init; } = "";
}
