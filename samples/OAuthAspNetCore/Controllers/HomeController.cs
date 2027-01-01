using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OAuthAspNetCore.Models;

namespace OAuthAspNetCore.Controllers
{
    public class HomeController : Controller
    {
        private readonly SignInProviders _providers;

        public HomeController(SignInProviders providers)
        {
            _providers = providers;
        }

        // The cookie authentication adds ReturnUrl when it sends a user here from a page that needs a sign-in. The sample only
        // shows a message for it. An application that goes back there checks the value with Url.IsLocalUrl first.
        public IActionResult Index([FromQuery(Name = "ReturnUrl")] string? returnUrl)
        {
            return View(new HomeViewModel
            {
                Providers = _providers.Names,
                IsSignInRequired = !string.IsNullOrEmpty(returnUrl),
                HasSignInFailed = TempData[AuthController.SignInFailedKey] is true
            });
        }

        [Authorize]
        [HttpGet("/profile")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Profile()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
