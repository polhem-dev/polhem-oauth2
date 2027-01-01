using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using OAuthAspNetCore.Models;
using Polhem.OAuth2.AspNetCore;

namespace OAuthAspNetCore.Controllers
{
    [Route("auth")]
    public class AuthController : Controller
    {
        /// <summary>The key under which a failed sign-in tells the home page to show a message.</summary>
        public const string SignInFailedKey = "SignInFailed";

        private readonly OAuth2Manager _oauth2Manager;
        private readonly ILogger<AuthController> _logger;

        public AuthController(OAuth2Manager oauth2Manager, ILogger<AuthController> logger)
        {
            _oauth2Manager = oauth2Manager;
            _logger = logger;
        }

        [HttpGet("login/{clientName=Google}")]
        public IActionResult Login(string clientName)
        {
            return Redirect(_oauth2Manager.CreateAuthorizationUrl(HttpContext, clientName));
        }

        // The OAuthMaui sample opens this URL in WebAuthenticator to sign in through this application (ADR-006).
        [HttpGet("app/{clientName}")]
        public IActionResult AppLogin(string clientName, [FromQuery(Name = "redirect_uri")] string redirectUri, [FromQuery(Name = "code_challenge")] string codeChallenge)
        {
            // Anyone can open this URL with any values, so a value that is not valid is answered with 400, not thrown.
            return _oauth2Manager.TryRedirectToAppAuthorization(HttpContext, clientName, redirectUri, codeChallenge)
                ? new EmptyResult()
                : BadRequest("The client, the redirect URI or the code challenge is not valid.");
        }

        // Sign in with Apple returns with a form POST from its own site, which carries no antiforgery token. The sample
        // registers no antiforgery filter, so the POST reaches this action, and the state that the manager compares
        // protects the callback. An application that validates antiforgery tokens globally exempts this action with
        // [IgnoreAntiforgeryToken], as docs/en/guides/web-sign-in-state.md and ADR-005 describe.
        [HttpGet("callback")]
        [HttpPost("callback")]
        public async Task<IActionResult> Callback()
        {
            var result = await _oauth2Manager.CompleteAuthorizationAsync(HttpContext, HttpContext.RequestAborted);

            // A sign-in started by the OAuthMaui sample goes back to the application with a single-use code. This comes before the
            // cookie, so that it does not sign the browser in to this application.
            if (await _oauth2Manager.RedirectToAppAsync(HttpContext, result, HttpContext.RequestAborted))
                return new EmptyResult();

            // Without an ID there is nothing to recognize the user by, so a response that has none does not sign anyone in.
            if (!result.IsSuccess || string.IsNullOrEmpty(result.UserInfo.UserId))
            {
                // The page does not show the message, which can hold text that the provider or a forged callback chose.
                _logger.LogWarning(result.Exception, "The sign-in failed or returned no user ID.");
                TempData[SignInFailedKey] = true;
                return RedirectToAction(nameof(HomeController.Index), "Home");
            }

            var principal = SignInClaims.CreatePrincipal(result.ProviderName, result.UserInfo.UserId, result.UserInfo, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
            return RedirectToAction(nameof(HomeController.Profile), "Home");
        }

        // Signs the user out of this application only; the user stays signed in to the provider.
        [HttpPost("logout")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(HomeController.Index), "Home");
        }

        // The OAuthMaui sample posts the code it received and its code verifier here. A real back end would issue its own
        // session for the user at this point; the sample returns the user information so the application can show it.
        [HttpPost("app/redeem")]
        public async Task<IActionResult> AppRedeem([FromForm(Name = "client")] string clientName, [FromForm] string code, [FromForm(Name = "code_verifier")] string codeVerifier)
        {
            var user = await _oauth2Manager.RedeemAppCodeAsync(clientName ?? string.Empty, code ?? string.Empty, codeVerifier ?? string.Empty, HttpContext.RequestAborted);
            if (user is null)
                return BadRequest("The code is not valid.");

            return Json(new { provider = clientName, userId = user.UserId, userName = user.UserName, email = user.Email });
        }
    }
}
