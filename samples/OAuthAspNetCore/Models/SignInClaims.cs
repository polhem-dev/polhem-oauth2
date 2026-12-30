using System.Security.Claims;
using Polhem.OAuth2;

namespace OAuthAspNetCore.Models
{
    /// <summary>
    /// Turns the user of a sign-in into the claims that the cookie of this application keeps.
    /// </summary>
    public static class SignInClaims
    {
        /// <summary>The claim with the name of the provider that the user signed in with.</summary>
        public const string Provider = "provider";

        /// <summary>The claim with the ID of the user at that provider.</summary>
        public const string ProviderUserId = "provider_user_id";

        /// <summary>
        /// Creates the principal of a signed-in user.
        /// </summary>
        /// <param name="providerName">The name of the provider.</param>
        /// <param name="userId">The ID of the user at that provider.</param>
        /// <param name="user">The user that the provider returned.</param>
        /// <param name="authenticationType">The authentication scheme of the cookie.</param>
        /// <returns>The principal.</returns>
        public static ClaimsPrincipal CreatePrincipal(string providerName, string userId, UserInfo user, string authenticationType)
        {
            // Two providers can give the same ID to different people, so the identifier holds the provider as well. An
            // application with accounts of its own looks the account up by these two values and uses its ID here instead.
            // The tokens and the raw response of the provider stay out of the cookie, which travels with every request.
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, $"{providerName}:{userId}"),
                new(Provider, providerName),
                new(ProviderUserId, userId)
            };
            if (!string.IsNullOrEmpty(user.UserName))
                claims.Add(new Claim(ClaimTypes.Name, user.UserName));
            if (!string.IsNullOrEmpty(user.Email))
                claims.Add(new Claim(ClaimTypes.Email, user.Email));

            return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType));
        }
    }
}
