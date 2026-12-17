using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PocketRankingsPlayerProfile.Models;
using PocketRankingsPlayerProfile.Services;

namespace PocketRankingsPlayerProfile.Controllers;

// Exchanges Account's signed identity proof for a revocable Player Profile session without copying credentials or email.
[Route("access")]
public sealed class ProfileAccessController(
    AccountIdentityHandoffVerifier verifier,
    ProfileIdentityAccessService access,
    IConfiguration configuration,
    IWebHostEnvironment environment) : Controller
{
    [AllowAnonymous]
    [HttpGet("start")]
    public IActionResult Start()
    {
        var origin = configuration["AccountSignIn:Origin"]?.TrimEnd('/');
        if (!configuration.GetValue<bool>("AccountSignIn:Enabled") || !verifier.IsConfigured || !access.IsConfigured ||
            !Uri.TryCreate(origin, UriKind.Absolute, out _)) return View("Problem", "Account sign-in is not available yet.");

        var state = access.CreateCorrelationSecret();
        Response.Cookies.Append(ProfileIdentityAccessService.CorrelationCookie, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = !environment.IsDevelopment(),
            SameSite = SameSiteMode.Strict,
            Path = "/access",
            MaxAge = TimeSpan.FromMinutes(10),
            IsEssential = true
        });
        return Redirect($"{origin}/Account/Connect?product=player_profile&state={Uri.EscapeDataString(state)}");
    }

    // The signed token authenticates this cross-product POST; correlation prevents login CSRF and is consumed immediately.
    [AllowAnonymous]
    [HttpPost("complete")]
    [IgnoreAntiforgeryToken]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Complete(AccountConnectForm form, CancellationToken cancellationToken)
    {
        var expectedState = Request.Cookies[ProfileIdentityAccessService.CorrelationCookie] ?? "";
        Response.Cookies.Delete(ProfileIdentityAccessService.CorrelationCookie, new CookieOptions { Path = "/access" });
        if (!access.CorrelationMatches(expectedState, form.State) ||
            !verifier.TryVerify(form.Token, DateTimeOffset.UtcNow, out var identity) || identity is null)
            return View("Problem", "That sign-in request is invalid or expired. Start again from Player Profile.");

        var result = await access.ClaimAsync(identity, DateTimeOffset.UtcNow, cancellationToken);
        if (result.Status != ProfileIdentityClaimStatus.Success || result.Grant is null)
            return View("Problem", "That sign-in request is invalid or expired. Start again from Player Profile.");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, result.Grant.PersonId.ToString()),
            new(ClaimTypes.Name, result.Grant.DisplayName),
            new(ClaimTypes.Role, "Player"),
            new("profile_id", result.Grant.ProfileId.ToString()),
            new(ProfileIdentityAccessService.SessionClaim, result.Grant.SessionHandle)
        };
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        return RedirectToAction("Details", "ManageProfiles", new { id = result.Grant.ProfileId });
    }

    // Revokes the server-side handle before removing the encrypted browser cookie.
    [Authorize]
    [HttpPost("sign-out")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignOutCurrent(CancellationToken cancellationToken)
    {
        var handle = User.FindFirst(ProfileIdentityAccessService.SessionClaim)?.Value ?? "";
        await access.RevokeSessionAsync(handle, DateTimeOffset.UtcNow, cancellationToken);
        await HttpContext.SignOutAsync();
        return RedirectToAction("Index", "Players");
    }
}
