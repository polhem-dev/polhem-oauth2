using System.Text.Json;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Runs the OAuth2 authorization code flow for one provider without depending on an HTTP framework. The application
    /// sends the user to the authorization URL, keeps the pending values, and completes the sign-in when the provider
    /// redirects back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The options are copied and validated when the client is created, so later changes to them have no effect.
    /// The client keeps no state between calls, so one instance per provider can serve every sign-in.
    /// </para>
    /// <para>
    /// This client is a confidential client: it sends the client secret to the token endpoint whenever one is set.
    /// Desktop and console applications use <see cref="LoopbackOAuth2Client"/> instead, mobile applications use
    /// <see cref="AppOAuth2Client"/>, and devices without a browser use <see cref="DeviceOAuth2Client"/>.
    /// </para>
    /// </remarks>
    public sealed class OAuth2Client
    {
        private static readonly HashSet<string> s_implicitTokenParameters =
            new(["access_token", "token_type", "expires_in", "scope"], StringComparer.Ordinal);

        private readonly OAuth2Provider _provider;
        private readonly bool _isPublicClient;
        private readonly bool _usePkce;

        /// <summary>
        /// Initializes a new instance of the <see cref="OAuth2Client"/> class.
        /// </summary>
        /// <param name="options">The OAuth2 options. Their type selects the provider.</param>
        /// <param name="httpClient">
        /// The HTTP client for requests to the provider, or null to use a shared instance. The client does not dispose it.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The client ID is empty, the redirect URI is not an absolute http or https URI, a scope is empty, or an endpoint is
        /// not an absolute https URI without a fragment. For <see cref="OidcOAuth2Options"/>, also: the provider name is empty, the
        /// issuer is not valid, the issuer or the openid scope is missing without a user information endpoint, or the issuer is
        /// missing although the redirect must name it. For <see cref="OAuth2Options"/>, also: the provider name or the user mapping
        /// is missing, or the issuer is not valid, or missing although the redirect must name it. For
        /// <see cref="AppleOAuth2Options"/>, also: neither the private key with its key ID and team ID nor a client secret is
        /// set, the private key is not valid, or a user information endpoint is set.
        /// Also: <see cref="OAuth2OptionsBase.AuthorizationParameters"/> is null, has an empty name or a null value, or names a
        /// parameter that the library or the provider sets.
        /// </exception>
        public OAuth2Client(OAuth2OptionsBase options, HttpClient? httpClient = null) : this(options, httpClient, publicClient: false)
        {
        }

        internal OAuth2Client(OAuth2OptionsBase options, HttpClient? httpClient, bool publicClient, RedirectUriRule redirectUriRule = RedirectUriRule.Web)
            : this(options, OAuth2Provider.HttpClientFactoryFor(httpClient), publicClient, redirectUriRule)
        {
        }

        private OAuth2Client(OAuth2OptionsBase options, Func<HttpClient>? httpClientFactory, bool publicClient, RedirectUriRule redirectUriRule)
        {
            ArgumentNullException.ThrowIfNull(options);

            var copy = options.Clone();
            if (copy.GetValidationError(redirectUriRule) is { } error)
                throw new ArgumentException(error, nameof(options));

            _provider = OAuth2Provider.Create(copy, httpClientFactory);
            if (publicClient && !_provider.SupportsPublicClient)
            {
                throw new ArgumentException(
                    $"{_provider.ProviderName} cannot sign in from a desktop or mobile application directly, because it accepts only https redirect URIs on a domain name and requires the client secret. "
                    + "Sign in through the application's own back end instead, such as the back-end relay of Polhem.OAuth2.AspNetCore.",
                    nameof(options));
            }
            if (redirectUriRule == RedirectUriRule.App && !_provider.SupportsAppClient)
            {
                throw new ArgumentException(
                    $"{_provider.ProviderName} cannot sign in from a mobile application directly, because it requires the client secret for every code exchange, which an application cannot keep confidential. "
                    + "Sign in through the application's own back end instead, such as the back-end relay of Polhem.OAuth2.AspNetCore.",
                    nameof(options));
            }
            if (_provider.GetAuthorizationParametersError() is { } parametersError)
                throw new ArgumentException(parametersError, nameof(options));
            _isPublicClient = publicClient;
            // RFC 8252 requires PKCE for native applications, because their client secret cannot be kept confidential.
            _usePkce = publicClient || copy.UsePkce;
        }

        /// <summary>
        /// Gets the provider name.
        /// </summary>
        public string ProviderName => _provider.ProviderName;

        /// <summary>
        /// Creates a client that asks for the HTTP client of each request to the provider, for an application that manages
        /// HTTP clients itself, for example with <c>IHttpClientFactory</c>. A constructor cannot take this parameter, because
        /// a call that passes null for the HTTP client would no longer compile.
        /// </summary>
        /// <param name="options">The OAuth2 options. Their type selects the provider.</param>
        /// <param name="httpClientFactory">
        /// Returns the HTTP client for a request to the provider. It is called for each request, so a client that the factory
        /// replaces from time to time is picked up. The client does not dispose what it returns.
        /// </param>
        /// <returns>The client.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="httpClientFactory"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The client ID is empty, the redirect URI is not an absolute http or https URI, a scope is empty, or an endpoint is
        /// not an absolute https URI without a fragment. For <see cref="OidcOAuth2Options"/>, also: the provider name is empty, the
        /// issuer is not valid, the issuer or the openid scope is missing without a user information endpoint, or the issuer is
        /// missing although the redirect must name it. For <see cref="OAuth2Options"/>, also: the provider name or the user mapping
        /// is missing, or the issuer is not valid, or missing although the redirect must name it. For
        /// <see cref="AppleOAuth2Options"/>, also: neither the private key with its key ID and team ID nor a client secret is
        /// set, the private key is not valid, or a user information endpoint is set.
        /// Also: <see cref="OAuth2OptionsBase.AuthorizationParameters"/> is null, has an empty name or a null value, or names a
        /// parameter that the library or the provider sets.
        /// </exception>
        public static OAuth2Client Create(OAuth2OptionsBase options, Func<HttpClient> httpClientFactory)
        {
            ArgumentNullException.ThrowIfNull(httpClientFactory);

            return new OAuth2Client(options, httpClientFactory, publicClient: false, RedirectUriRule.Web);
        }

        /// <summary>
        /// Gets a value indicating whether the provider returns to the redirect URI with a form POST from its own site
        /// (<c>response_mode=form_post</c>) rather than a GET redirect. Sign in with Apple does when the name or email scope
        /// is requested.
        /// </summary>
        /// <remarks>
        /// The callback endpoint must then accept POST and read the parameters from the form. A cookie that keeps the pending
        /// sign-in reaches the callback only with <c>SameSite=None</c>, because a browser leaves a <c>SameSite=Lax</c> cookie
        /// out of a POST from another site. <c>OAuth2Manager</c> of Polhem.OAuth2.AspNetCore and of Polhem.OAuth2.AspNet do
        /// both, as their unit tests check.
        /// </remarks>
        public bool UsesFormPostResponse => _provider.UsesFormPost;

        /// <summary>
        /// Gets the redirect URI of the copied options, which were validated when the client was created.
        /// </summary>
        internal string RedirectUri => _provider.Options.RedirectUri;

        /// <summary>
        /// Creates the authorization request for a new sign-in, with a new random state and, when PKCE is used, a new code verifier.
        /// </summary>
        /// <returns>
        /// The authorization request. Send the user to its <see cref="AuthorizationRequest.Url"/>, and keep its
        /// <see cref="AuthorizationRequest.Pending"/> values for <see cref="CompleteAuthorizationAsync"/>.
        /// </returns>
        public AuthorizationRequest CreateAuthorizationRequest()
        {
            return CreateAuthorizationRequest(RedirectUri);
        }

        /// <summary>
        /// Creates the authorization request for a new sign-in with a specific redirect URI.
        /// </summary>
        /// <param name="redirectUri">The redirect URI to send with the authorization request and the token request.</param>
        /// <returns>The authorization request.</returns>
        internal AuthorizationRequest CreateAuthorizationRequest(string redirectUri)
        {
            string state = CreateState();
            string? codeVerifier = _usePkce ? Pkce.GenerateCodeVerifier() : null;
            string? codeChallenge = codeVerifier is null ? null : Pkce.GenerateCodeChallenge(codeVerifier);

            string url = _provider.GetAuthorizationUrl(state, redirectUri, codeChallenge);
            return new AuthorizationRequest(url, new PendingAuthorization(state, codeVerifier, redirectUri));
        }

        /// <summary>
        /// Creates the authorization request of the implicit grant, which returns the access token in the redirect: a new
        /// random state, and no PKCE, which protects a code exchange that this grant does not make.
        /// </summary>
        /// <returns>The authorization request.</returns>
        internal AuthorizationRequest CreateImplicitAuthorizationRequest()
        {
            string state = CreateState();
            string url = _provider.GetImplicitAuthorizationUrl(state, RedirectUri);
            return new AuthorizationRequest(url, new PendingAuthorization(state, null, RedirectUri));
        }

        /// <summary>
        /// Completes an authorization of the implicit grant: checks the callback against the pending authorization and reads
        /// the access token from the parameters of the redirect.
        /// </summary>
        /// <param name="callback">The parameters of the redirect back to the application, from its fragment.</param>
        /// <param name="pending">The values kept from the authorization request.</param>
        /// <returns>
        /// A successful result with the access token and the other parameters of the redirect, or a failed result that carries
        /// an <see cref="OAuth2Exception"/> when the state does not match, the redirect names another issuer or none although one is
        /// required, the provider returned an error, the redirect has no access token, or it names a token type other than Bearer.
        /// </returns>
        internal TokenAuthorizationResult CompleteImplicitAuthorization(AuthorizationCallback callback, PendingAuthorization pending)
        {
            try
            {
                CheckCallback(callback, pending);
                var parameters = callback.OtherParameters;
                if (!parameters.TryGetValue("access_token", out string? accessToken) || string.IsNullOrWhiteSpace(accessToken))
                    throw new OAuth2Exception("The redirect does not contain an access token.");
                parameters.TryGetValue("token_type", out string? tokenType);
                OAuth2Provider.CheckTokenType(tokenType);
                parameters.TryGetValue("expires_in", out string? expiresIn);
                parameters.TryGetValue("scope", out string? scope);

                // The token fields are returned in the token, not among the other parameters of the redirect, so that the
                // access token is not also copied into a dictionary that an application might log or store.
                var token = new TokenResponse(accessToken, tokenType, OAuth2Json.ParseSeconds(expiresIn), scope: scope);
                var otherParameters = parameters.Where(parameter => !s_implicitTokenParameters.Contains(parameter.Key));
                return TokenAuthorizationResult.Success(_provider.ProviderName, token, RedirectParameters.Create(otherParameters));
            }
            catch (OAuth2Exception ex)
            {
                return TokenAuthorizationResult.Failure(ex);
            }
        }

        /// <summary>
        /// Completes a sign-in when the provider redirects back: checks the callback against the pending authorization,
        /// exchanges the authorization code for tokens, and retrieves the user information.
        /// </summary>
        /// <param name="callback">The parameters of the redirect back to the application, from its query or, for a form POST, its form.</param>
        /// <param name="pending">The values kept from <see cref="CreateAuthorizationRequest()"/> for this sign-in.</param>
        /// <param name="cancellationToken">Cancels the requests to the provider.</param>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// <para>
        /// Only the failures a sign-in is expected to produce become a failed result: an <see cref="OAuth2Exception"/> when
        /// the state does not match, the redirect names another issuer or none although one is required, the provider returned an
        /// error, the authorization code or the PKCE code verifier is
        /// missing, the token endpoint returned an error or a token type other than Bearer, or the ID token of an OpenID
        /// Connect provider cannot be read, is issued to another client or by another issuer, or names another subject
        /// than the user information, or <see cref="OAuth2Options.MapUser"/> returned no user or one without an ID; an
        /// <see cref="HttpRequestException"/>; a
        /// <see cref="TaskCanceledException"/> when a request times out; and a <see cref="JsonException"/> for a response
        /// that is not valid JSON. Any other exception propagates.
        /// </para>
        /// <para>Remove the pending values from storage before calling this method, so that they cannot be used again.</para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="callback"/> or <paramref name="pending"/> is null.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public async Task<AuthorizationResult> CompleteAuthorizationAsync(
            AuthorizationCallback callback, PendingAuthorization pending, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(callback);
            ArgumentNullException.ThrowIfNull(pending);

            try
            {
                TokenResponse token = await ExchangeCodeAsync(callback, pending, cancellationToken).ConfigureAwait(false);
                UserInfo userInfo = await _provider.GetUserInfoAsync(token, cancellationToken).ConfigureAwait(false);
                userInfo = _provider.AddCallbackDetails(userInfo, callback);

                return AuthorizationResult.Success(_provider.ProviderName, token, userInfo, callback.OtherParameters);
            }
            catch (Exception ex) when (IsSignInFailure(ex, cancellationToken))
            {
                return AuthorizationResult.Failure(ex);
            }
        }

        /// <summary>
        /// Completes an authorization that asks only for tokens: checks the callback against the pending authorization and
        /// exchanges the authorization code for tokens, without reading the user or the ID token.
        /// </summary>
        /// <param name="callback">The parameters of the redirect back to the application.</param>
        /// <param name="pending">The values kept from the authorization request.</param>
        /// <param name="cancellationToken">Cancels the request to the token endpoint.</param>
        /// <returns>A successful result with the tokens, or a failed result for the failures described on <see cref="CompleteAuthorizationAsync"/>.</returns>
        internal async Task<TokenAuthorizationResult> CompleteTokenAuthorizationAsync(
            AuthorizationCallback callback, PendingAuthorization pending, CancellationToken cancellationToken)
        {
            try
            {
                TokenResponse token = await ExchangeCodeAsync(callback, pending, cancellationToken).ConfigureAwait(false);
                return TokenAuthorizationResult.Success(_provider.ProviderName, token, callback.OtherParameters);
            }
            catch (Exception ex) when (IsSignInFailure(ex, cancellationToken))
            {
                return TokenAuthorizationResult.Failure(ex);
            }
        }

        /// <summary>
        /// Obtains new tokens with a refresh token.
        /// </summary>
        /// <param name="refreshToken">The refresh token from an earlier <see cref="TokenResponse"/>.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The new tokens. Keep the refresh token of the new response if it has one.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="refreshToken"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="refreshToken"/> is empty.</exception>
        /// <exception cref="NotSupportedException">The provider does not issue refresh tokens, as with Facebook.</exception>
        /// <exception cref="OAuth2Exception">The token endpoint returned an error, or the response has no access token or names a token type other than Bearer.</exception>
        /// <exception cref="HttpRequestException">
        /// The request failed, or the token endpoint returned an unsuccessful status code without an error code.
        /// </exception>
        /// <exception cref="JsonException">A successful response is not a JSON object.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public Task<TokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(refreshToken);
            if (refreshToken.Length == 0)
                throw new ArgumentException("The refresh token cannot be empty.", nameof(refreshToken));

            return _provider.RefreshTokenAsync(refreshToken, _isPublicClient, cancellationToken);
        }

        /// <summary>
        /// Revokes a token at the provider (RFC 7009), for example when the user unlinks the account or deletes it in the
        /// application.
        /// </summary>
        /// <param name="token">The refresh token or the access token of an earlier <see cref="TokenResponse"/>.</param>
        /// <param name="kind">The kind of <paramref name="token"/>.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>
        /// A task that completes when the provider has accepted the request, or has reported that the token is already invalid.
        /// </returns>
        /// <remarks>
        /// <para>
        /// IMPORTANT: Revoking one token of Google removes everything that the user granted to the whole Google Cloud project: the
        /// user has to authorize the application again on every device, and every other client of the project as well. Do not
        /// revoke a token for an ordinary sign-out from one device. The library never revokes a token on its own.
        /// </para>
        /// <para>
        /// Revoke the refresh token when there is one. Most providers then stop accepting the access tokens that came from it as
        /// well, but one that was already issued may work until it expires. Auth0 revokes only refresh tokens.
        /// </para>
        /// <para>
        /// The client authenticates as it does for <see cref="RefreshTokenAsync"/>. The request is not repeated when it fails.
        /// After a cancellation or a timeout the token may already be revoked, and after an
        /// <see cref="HttpRequestException"/> it may still be valid.
        /// </para>
        /// <para>
        /// Turn off redirects in the handler of an <see cref="HttpClient"/> that you pass to the client. A redirect can send the
        /// token, and the client secret, to another address, whose answer could also look like a success although nothing was
        /// revoked.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="token"/> is empty.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value.</exception>
        /// <exception cref="NotSupportedException">
        /// The options have no <see cref="OAuth2OptionsBase.RevocationEndpoint"/>, as with GitHub, Facebook and Microsoft Entra ID.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// The options of a built-in provider have the token endpoint and the revocation endpoint on different hosts, because only
        /// one of them was replaced.
        /// </exception>
        /// <exception cref="OAuth2Exception">
        /// The provider returned an error, also with a success status code. The error <c>invalid_token</c> is one only when the
        /// status code is neither a success nor 400.
        /// </exception>
        /// <exception cref="HttpRequestException">
        /// The request failed, or the provider returned status code 503 or an unsuccessful status code without an error code.
        /// </exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public Task RevokeTokenAsync(string token, TokenKind kind, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(token);
            if (token.Length == 0)
                throw new ArgumentException("The token cannot be empty.", nameof(token));
            if (kind is not (TokenKind.RefreshToken or TokenKind.AccessToken))
                throw new ArgumentOutOfRangeException(nameof(kind));

            return _provider.RevokeTokenAsync(token, kind, _isPublicClient, cancellationToken);
        }

        /// <summary>
        /// Gets a value indicating whether the options name a device authorization endpoint.
        /// </summary>
        internal bool HasDeviceAuthorizationEndpoint => !string.IsNullOrEmpty(_provider.Options.DeviceAuthorizationEndpoint);

        /// <summary>
        /// Requests the codes of a sign-in with <see cref="DeviceOAuth2Client"/>.
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The codes.</returns>
        internal Task<DeviceAuthorization> RequestDeviceAuthorizationAsync(CancellationToken cancellationToken)
        {
            return _provider.RequestDeviceAuthorizationAsync(_isPublicClient, cancellationToken);
        }

        /// <summary>
        /// Asks once whether the user has approved a sign-in with <see cref="DeviceOAuth2Client"/>.
        /// </summary>
        /// <param name="deviceCode">The secret code of the sign-in.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The tokens, or the error of the provider.</returns>
        internal Task<DeviceTokenResponse> PollDeviceTokenAsync(string deviceCode, CancellationToken cancellationToken)
        {
            return _provider.PollDeviceTokenAsync(deviceCode, _isPublicClient, cancellationToken);
        }

        /// <summary>
        /// Completes a sign-in with <see cref="DeviceOAuth2Client"/>: retrieves the user information with the same checks as
        /// <see cref="CompleteAuthorizationAsync"/>.
        /// </summary>
        /// <param name="token">The tokens of the sign-in.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>A successful result, or a failed result for the failures described on <see cref="CompleteAuthorizationAsync"/>.</returns>
        internal async Task<AuthorizationResult> CompleteDeviceAuthorizationAsync(TokenResponse token, CancellationToken cancellationToken)
        {
            try
            {
                UserInfo userInfo = await _provider.GetUserInfoAsync(token, cancellationToken).ConfigureAwait(false);
                return AuthorizationResult.Success(_provider.ProviderName, token, userInfo);
            }
            catch (Exception ex) when (IsSignInFailure(ex, cancellationToken))
            {
                return AuthorizationResult.Failure(ex);
            }
        }

        /// <summary>
        /// Checks whether an exception is a failure that a sign-in is expected to produce, which becomes a failed result. Any
        /// other exception propagates.
        /// </summary>
        /// <param name="exception">The exception.</param>
        /// <param name="cancellationToken">The token of the caller, whose cancellation is not such a failure.</param>
        /// <returns>True if the exception becomes a failed result; otherwise, false.</returns>
        internal static bool IsSignInFailure(Exception exception, CancellationToken cancellationToken)
        {
            return exception is OAuth2Exception or HttpRequestException or JsonException
                || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested);
        }

        private async Task<TokenResponse> ExchangeCodeAsync(
            AuthorizationCallback callback, PendingAuthorization pending, CancellationToken cancellationToken)
        {
            CheckCallback(callback, pending);
            if (callback.Code is not { } code || string.IsNullOrWhiteSpace(code))
                throw new OAuth2Exception("The authorization code is missing.");
            if (_usePkce && pending.CodeVerifier is null)
                throw new OAuth2Exception("The PKCE code verifier of the authorization request is missing.");

            return await _provider
                .ExchangeCodeAsync(code, pending.RedirectUri, _usePkce ? pending.CodeVerifier : null, _isPublicClient, cancellationToken)
                .ConfigureAwait(false);
        }

        private void CheckCallback(AuthorizationCallback callback, PendingAuthorization pending)
        {
            // The state is checked first: until it matches, the callback may come from a link that someone else crafted.
            if (!string.Equals(callback.State, pending.State, StringComparison.Ordinal))
                throw new OAuth2Exception("The state does not match the state of the authorization request.");
            CheckIssuer(callback);
            if (callback.Error is { Length: > 0 } providerError)
                throw OAuth2Exception.FromProviderError(providerError, callback.ErrorDescription);
        }

        // RFC 9207, section 2.4: another issuer means that the provider sent the user on to a different one, whose code must not
        // reach the token endpoint of this one. It is checked before the error, which would come from that other provider too.
        private void CheckIssuer(AuthorizationCallback callback)
        {
            string? expected = _provider.Options.CallbackIssuer;
            if (string.IsNullOrEmpty(expected))
                return;
            if (callback.Issuer is null)
            {
                // An error without an issuer is reported as it is: it has no code to protect, and the application needs to tell a
                // user who declined from a failure.
                if (_provider.Options.IsCallbackIssuerRequired && string.IsNullOrEmpty(callback.Error))
                    {
                    throw new OAuth2Exception(
                        $"The redirect does not name its issuer, which must be '{expected}'. "
                        + $"An application that creates the {nameof(AuthorizationCallback)} itself must pass the iss parameter to it.");
                }
                return;
            }
            // The value received is left out of the message, because whoever sent the redirect chose it.
            if (!string.Equals(callback.Issuer, expected, StringComparison.Ordinal))
                throw new OAuth2Exception($"The issuer of the redirect is not '{expected}'.");
        }

        // A state has the same requirements as a PKCE code verifier: enough cryptographically random bytes, encoded to be safe in a URL.
        private static string CreateState()
        {
            return Pkce.GenerateCodeVerifier();
        }
    }
}
