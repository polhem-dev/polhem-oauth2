using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Polhem.OAuth2.AspNetCore
{
    /// <summary>
    /// Identifies the provider and the client ID that a sign-in started with, so that the callback notices when the settings under
    /// the same client name changed in between.
    /// </summary>
    internal static class ClientSettingsFingerprint
    {
        /// <summary>
        /// Computes the fingerprint of the settings that decide where the authorization code and the tokens are sent, and whose
        /// users sign in.
        /// </summary>
        /// <param name="options">The options of the client.</param>
        /// <returns>The fingerprint, in base64url.</returns>
        /// <remarks>
        /// The client secret is left out, so that replacing it does not end the sign-ins in progress. The redirect URI is left out
        /// as well, because the callback uses the one that the sign-in started with.
        /// </remarks>
        public static string Compute(OAuth2OptionsBase options)
        {
            string? issuer = options switch
            {
                OidcOAuth2Options oidc => oidc.Issuer,
                OAuth2Options oauth2 => oauth2.Issuer,
                _ => null
            };
            using (var stream = new MemoryStream())
            {
                // JSON keeps the values apart, so that two different lists of them cannot give the same bytes.
                using (var writer = new Utf8JsonWriter(stream))
                {
                    writer.WriteStartArray();
                    writer.WriteStringValue(options.GetType().Name);
                    writer.WriteStringValue(options.ClientId);
                    writer.WriteStringValue(options.AuthorizationEndpoint);
                    writer.WriteStringValue(options.TokenEndpoint);
                    writer.WriteStringValue(options.UserInfoEndpoint);
                    writer.WriteStringValue(issuer ?? string.Empty);
                    writer.WriteEndArray();
                }
                return WebEncoders.Base64UrlEncode(SHA256.HashData(stream.ToArray()));
            }
        }
    }
}
