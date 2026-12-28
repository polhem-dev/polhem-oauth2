using System.Globalization;

namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// The options that sign in to the plain OAuth2 mode of the fake provider. The back-end relay, the device tests and the
    /// browser test application share them, so the same options are tested with every client; the last two compile this file too.
    /// </summary>
    internal static class FakeOAuth2Options
    {
        /// <summary>
        /// Creates the options, which request no scope, read the user with POST and map field names that no other mode uses.
        /// </summary>
        /// <param name="origin">The origin of the fake provider, without a trailing slash.</param>
        /// <param name="clientId">The client ID.</param>
        /// <param name="redirectUri">The redirect URI.</param>
        /// <returns>The options.</returns>
        public static OAuth2Options Create(string origin, string clientId, string redirectUri)
        {
            string prefix = origin + FakeProviderValues.OAuth2Path;
            return new OAuth2Options
            {
                ProviderName = FakeProviderValues.OAuth2ProviderName,
                ClientId = clientId,
                RedirectUri = redirectUri,
                AuthorizationEndpoint = prefix + "/authorize",
                TokenEndpoint = prefix + "/token",
                UserInfoEndpoint = prefix + "/account",
                DeviceAuthorizationEndpoint = prefix + "/device/code",
                RevocationEndpoint = prefix + "/revoke",
                PrepareUserInfoRequest = request => request.Method = HttpMethod.Post,
                MapUser = user => new UserInfo(
                    user.GetProperty("account_id").GetInt64().ToString(CultureInfo.InvariantCulture),
                    user.TryGetProperty("display_name", out var name) ? name.GetString() : null,
                    user.TryGetProperty("contact", out var contact) && contact.TryGetProperty("address", out var address) ? address.GetString() : null,
                    user.GetRawText())
            };
        }
    }
}
