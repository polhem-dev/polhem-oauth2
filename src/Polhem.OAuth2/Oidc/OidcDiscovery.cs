using System.Net.Http.Headers;
using System.Text.Json;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Reads the discovery document of an OpenID Connect provider (OpenID Connect Discovery 1.0) into options.
    /// </summary>
    internal static class OidcDiscovery
    {
        private const string DocumentPath = "/.well-known/openid-configuration";

        /// <summary>
        /// Requests the discovery document of an authority and creates the options it describes.
        /// </summary>
        /// <param name="authority">The issuer identifier of the provider.</param>
        /// <param name="httpClient">The HTTP client for the request, or null to use a shared instance.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The options, with the endpoints and the issuer of the document.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="authority"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="authority"/> is not an absolute https URI without user information, a query or a fragment.</exception>
        /// <exception cref="HttpRequestException">The request failed, the provider returned an unsuccessful status code, or the document is too large.</exception>
        /// <exception cref="JsonException">The response is not a JSON object.</exception>
        /// <exception cref="OAuth2Exception">The document does not describe a provider that the options can use.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public static async Task<OidcOAuth2Options> LoadAsync(string authority, HttpClient? httpClient, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(authority);
            if (!OAuth2OptionsBase.IsIssuerUri(authority))
                throw new ArgumentException("The authority must be an absolute https URI without user information, a query or a fragment.", nameof(authority));

            // Section 4: the path is appended to the issuer after a trailing slash is removed.
            string documentUrl = TrimTrailingSlash(authority) + DocumentPath;
            if (httpClient is null)
                SharedHttpClient.UseEndpoint(documentUrl);

            var client = httpClient ?? SharedHttpClient.Instance;
            using (var request = new HttpRequestMessage(HttpMethod.Get, documentUrl))
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                var response = await ProviderResponse.SendAsync(client, request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"The discovery document request returned status code {(int)response.StatusCode}.");
                string json = response.Body;

                using (var document = OAuth2Json.ParseObject(json))
                {
                    return Read(document.RootElement, authority);
                }
            }
        }

        /// <summary>
        /// Creates the options that a discovery document describes, after checking that it belongs to the authority.
        /// </summary>
        /// <param name="document">The root object of the discovery document.</param>
        /// <param name="authority">The issuer identifier whose document it should be.</param>
        /// <returns>The options.</returns>
        /// <exception cref="OAuth2Exception">The document does not describe a provider that the options can use.</exception>
        internal static OidcOAuth2Options Read(JsonElement document, string authority)
        {
            // Section 4.3: the issuer must be the URL whose document was requested, or another site could pose as the provider.
            // Auth0 writes its issuer with a trailing slash and most other providers without one, so a single trailing slash
            // on either side does not count. The value of the document is kept as it is, because ID tokens carry it exactly.
            string issuer = OAuth2Json.GetProtocolString(document, "issuer") ?? throw MissingField("issuer");
            if (!string.Equals(TrimTrailingSlash(issuer), TrimTrailingSlash(authority), StringComparison.Ordinal))
                throw new OAuth2Exception($"The issuer of the discovery document does not match the authority '{authority}'.");

            if (GetStrings(document, "response_types_supported") is { } responseTypes && !responseTypes.Contains("code", StringComparer.Ordinal))
                throw new OAuth2Exception("The provider does not support the authorization code flow.");

            // The library always sends an S256 challenge when it uses PKCE, so a provider that lists only other methods would
            // refuse the sign-in. A provider that lists nothing may still support PKCE, and one that does not ignores it.
            if (GetStrings(document, "code_challenge_methods_supported") is { } challengeMethods && !challengeMethods.Contains("S256", StringComparer.Ordinal))
                throw new OAuth2Exception("The provider does not support the S256 code challenge method of PKCE.");

            var options = new OidcOAuth2Options
            {
                Issuer = issuer,
                RequireCallbackIssuer = GetBoolean(document, "authorization_response_iss_parameter_supported"),
                AuthorizationEndpoint = OAuth2Json.GetProtocolString(document, "authorization_endpoint") ?? throw MissingField("authorization_endpoint"),
                TokenEndpoint = OAuth2Json.GetProtocolString(document, "token_endpoint") ?? throw MissingField("token_endpoint"),
                UserInfoEndpoint = OAuth2Json.GetProtocolString(document, "userinfo_endpoint") ?? string.Empty,
                DeviceAuthorizationEndpoint = GetOptionalEndpoint(document, "device_authorization_endpoint"),
                RevocationEndpoint = GetOptionalEndpoint(document, "revocation_endpoint"),
                // Section 3: a document that lists no methods supports client_secret_basic only.
                ClientAuthentication = GetStrings(document, "token_endpoint_auth_methods_supported") is { } methods
                    && methods.Contains("client_secret_post", StringComparer.Ordinal)
                        ? ClientAuthenticationMethod.ClientSecretPost
                        : ClientAuthenticationMethod.ClientSecretBasic
            };

            if (options.GetEndpointError() is { } error)
                throw new OAuth2Exception("The discovery document does not describe valid endpoints: " + error);
            return options;
        }

        // An endpoint that the authorization code flow does not use counts as missing when it is not valid, so that it cannot
        // stop a sign-in that does not need it.
        private static string GetOptionalEndpoint(JsonElement document, string name)
        {
            try
            {
                string? endpoint = OAuth2Json.GetProtocolString(document, name);
                return endpoint is not null && OAuth2OptionsBase.IsOptionalEndpointUri(endpoint) ? endpoint : string.Empty;
            }
            catch (InvalidOperationException)
            {
                // The string has an escaped surrogate without its other half, so it is not valid text.
                return string.Empty;
            }
        }

        // Returns the strings of an array field, or null when the field is missing. A field that is not an array of strings
        // makes the document invalid rather than missing, so that a malformed list cannot turn a check off.
        private static string[]? GetStrings(JsonElement document, string name)
        {
            if (!document.TryGetProperty(name, out var value))
                return null;
            if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
                throw new OAuth2Exception($"The discovery document has a '{name}' field that is not an array of strings.");
            return value.EnumerateArray().Select(item => item.GetString()!).ToArray();
        }

        // Returns a Boolean field, or false when the field is missing (RFC 9207, section 3). Any other value makes the document
        // invalid, so that a malformed field cannot turn a check off.
        private static bool GetBoolean(JsonElement document, string name)
        {
            if (!document.TryGetProperty(name, out var value))
                return false;
            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw new OAuth2Exception($"The discovery document has a '{name}' field that is not a Boolean.")
            };
        }

        private static OAuth2Exception MissingField(string name)
        {
            return new OAuth2Exception($"The discovery document has no '{name}' string.");
        }

        private static string TrimTrailingSlash(string value)
        {
            return value.Length > 0 && value[value.Length - 1] == '/' ? value.Substring(0, value.Length - 1) : value;
        }
    }
}
