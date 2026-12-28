using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Polhem.OAuth2
{
    // The device authorization grant (RFC 8628).
    internal abstract partial class OAuth2Provider
    {
        // RFC 8628, section 3.2: the interval of a response that names none.
        private static readonly TimeSpan s_defaultDeviceInterval = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Requests the codes of a sign-in from the device authorization endpoint.
        /// </summary>
        /// <param name="publicClient">
        /// Whether the client is a public client, which cannot keep a client secret confidential and does not send it.
        /// </param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The codes.</returns>
        /// <remarks>
        /// The client authenticates as it does at the token endpoint, which RFC 8628, section 3.1, requires. The request also
        /// carries <see cref="OAuth2OptionsBase.AuthorizationParameters"/>, such as the <c>audience</c> of Auth0; a provider must
        /// ignore the parameters it does not know.
        /// </remarks>
        /// <exception cref="OAuth2Exception">The endpoint returned an error, or a response without the required values or with a verification address that is not https.</exception>
        /// <exception cref="HttpRequestException">The request failed, or the endpoint returned an unsuccessful status code without an error code.</exception>
        /// <exception cref="JsonException">A successful response is not a JSON object.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public async Task<DeviceAuthorization> RequestDeviceAuthorizationAsync(bool publicClient, CancellationToken cancellationToken)
        {
            var parameters = new Dictionary<string, string>(StringComparer.Ordinal) { [ClientIdParameter] = Options.ClientId };
            if (Options.Scopes.Length > 0)
                parameters["scope"] = string.Join(" ", Options.Scopes);
            foreach (var parameter in Options.AuthorizationParameters)
                parameters[parameter.Key] = parameter.Value;

            var authentication = AddClientAuthentication(parameters, publicClient);
            var response = await PostDeviceFormAsync(Options.DeviceAuthorizationEndpoint, parameters, authentication, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw CreateErrorResponseException(response, "device authorization endpoint");

            using (var document = OAuth2Json.ParseObject(response.Body))
            {
                return ReadDeviceAuthorization(document.RootElement);
            }
        }

        /// <summary>
        /// Asks the token endpoint once whether the user has approved a sign-in.
        /// </summary>
        /// <param name="deviceCode">The secret code of the sign-in.</param>
        /// <param name="publicClient">
        /// Whether the client is a public client, which cannot keep a client secret confidential and does not send it.
        /// </param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The tokens, or the error that the response names, whatever its status code is.</returns>
        /// <exception cref="OAuth2Exception">A response without an error has no access token, or names a token type other than Bearer.</exception>
        /// <exception cref="HttpRequestException">The request failed, or the endpoint returned an unsuccessful status code without an error code.</exception>
        /// <exception cref="JsonException">A successful response is not a JSON object.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public async Task<DeviceTokenResponse> PollDeviceTokenAsync(string deviceCode, bool publicClient, CancellationToken cancellationToken)
        {
            var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["device_code"] = deviceCode,
                [ClientIdParameter] = Options.ClientId
            };
            var authentication = AddClientAuthentication(parameters, publicClient);
            var response = await PostDeviceFormAsync(Options.TokenEndpoint, parameters, authentication, cancellationToken).ConfigureAwait(false);
            return ReadDeviceTokenError(response) ?? new DeviceTokenResponse(ReadTokenResponse(response.Body));
        }

        // The default handler of .NET for Android reports a connection that is lost after it was made as a `WebException`. An
        // application is likely to lose one while the user is in the browser, and that must not end the polling.
        private async Task<ProviderResponse> PostDeviceFormAsync(
            string endpoint, Dictionary<string, string> parameters, AuthenticationHeaderValue? authorization, CancellationToken cancellationToken)
        {
            try
            {
                return await PostFormAsync(endpoint, parameters, authorization, cancellationToken).ConfigureAwait(false);
            }
            catch (WebException exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new HttpRequestException("The connection to the provider was lost.", exception);
            }
        }

        private DeviceTokenResponse? ReadDeviceTokenError(ProviderResponse response)
        {
            JsonDocument document;
            try
            {
                document = OAuth2Json.ParseObject(response.Body);
            }
            catch (JsonException) when (!response.IsSuccessStatusCode)
            {
                throw CreateStatusException(response, TokenEndpointName);
            }
            using (document)
            {
                if (ReadError(document.RootElement) is { } error)
                    return new DeviceTokenResponse(error, OAuth2Json.GetSeconds(document.RootElement, "interval"), (int)response.StatusCode >= 500);
                return response.IsSuccessStatusCode ? null : throw CreateStatusException(response, TokenEndpointName);
            }
        }

        private DeviceAuthorization ReadDeviceAuthorization(JsonElement response)
        {
            // GitHub reports an error with status 200 here as well.
            if (ReadError(response) is { } error)
                throw error;

            string deviceCode = GetRequiredDeviceField(response, "device_code");
            string userCode = GetRequiredDeviceField(response, "user_code");
            // An application is likely to write the code to a terminal, where a control character could change what the user sees.
            if (userCode.Any(char.IsControl))
                throw CreateMissingDeviceFieldException("user_code");
            // Google names the field `verification_url`, as a draft of the specification did.
            string address = OAuth2Json.GetProtocolString(response, "verification_uri") is { Length: > 0 } standard
                ? standard
                : GetRequiredDeviceField(response, "verification_url", "verification_uri");
            if (OAuth2Json.GetSeconds(response, "expires_in") is not { Ticks: > 0 } lifetime)
                throw CreateMissingDeviceFieldException("expires_in");

            // An application is likely to open the address, so nothing but https passes.
            Uri verificationUri = ToHttpsUri(address)
                ?? throw new OAuth2Exception("The verification address of the device authorization response is not an absolute https URI.");
            Uri? verificationUriComplete = ToHttpsUri(OAuth2Json.GetProtocolString(response, "verification_uri_complete"));
            // An interval of zero would poll without a pause.
            TimeSpan interval = OAuth2Json.GetSeconds(response, "interval") is { Ticks: > 0 } named ? named : s_defaultDeviceInterval;
            return new DeviceAuthorization(deviceCode, userCode, verificationUri, verificationUriComplete, lifetime, interval);
        }

        private static string GetRequiredDeviceField(JsonElement response, string name, string? reportedName = null)
        {
            return OAuth2Json.GetProtocolString(response, name) is { } value && !string.IsNullOrWhiteSpace(value)
                ? value
                : throw CreateMissingDeviceFieldException(reportedName ?? name);
        }

        private static OAuth2Exception CreateMissingDeviceFieldException(string name)
        {
            return new OAuth2Exception($"The device authorization response has no valid '{name}'.");
        }

        private static Uri? ToHttpsUri(string? value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
                ? uri
                : null;
        }
    }
}
