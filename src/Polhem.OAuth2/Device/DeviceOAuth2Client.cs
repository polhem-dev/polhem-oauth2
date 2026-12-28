namespace Polhem.OAuth2
{
    /// <summary>
    /// Signs a user in from a device without a browser that can redirect back to the application, such as a terminal, a remote
    /// host or a television, with the device authorization grant of RFC 8628. The application shows a code, the user enters it in
    /// a browser on any device, and the client polls the provider until the user has approved the sign-in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// IMPORTANT: Use <see cref="LoopbackOAuth2Client"/> or <see cref="AppOAuth2Client"/> where a browser can redirect back to the
    /// application. An attacker can request a code and trick a user into entering it, and then receives the tokens of that user
    /// (RFC 8628, section 5.4). The library cannot prevent that, and some organizations block the flow for that reason. Start it
    /// only when the user asks for it, never on its own at startup or after a sign-in expired.
    /// </para>
    /// <para>
    /// The provider needs a <see cref="OAuth2OptionsBase.DeviceAuthorizationEndpoint"/>, and usually a client registered for the
    /// flow. <see cref="OAuth2OptionsBase.RedirectUri"/> is not used and may be empty.
    /// </para>
    /// <para>
    /// The client is a public client. It sends a client secret that is set only to a provider that requires one from a public
    /// client, as <see cref="LoopbackOAuth2Client"/> does. GitHub needs none for this flow, so leave it empty there.
    /// </para>
    /// <para>
    /// .NET in the browser is not supported, because most providers refuse the requests from another origin. Use the
    /// Polhem.OAuth2.Wasm package there.
    /// </para>
    /// <para>The options are copied when the client is created, so later changes to them have no effect.</para>
    /// </remarks>
    public sealed class DeviceOAuth2Client
    {
        private readonly PublicSignIn _signIn;
        private readonly DeviceClock _clock;

        /// <summary>
        /// Initializes a new instance of the <see cref="DeviceOAuth2Client"/> class.
        /// </summary>
        /// <param name="options">The OAuth2 options. Their type selects the provider.</param>
        /// <param name="httpClient">
        /// The HTTP client for requests to the provider, or null to use a shared instance. The client does not dispose it. Keep
        /// its <see cref="HttpClient.Timeout"/> finite, because a poll that never ends keeps the sign-in from ending, and turn
        /// off redirects in its handler, because a redirected request would take the secret device code to another address.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The provider has no device authorization endpoint, the client ID is empty, a scope is empty, or an endpoint is not an
        /// absolute https URI without a fragment. For <see cref="OidcOAuth2Options"/>, also: the provider name is empty, the
        /// issuer is not valid, or the issuer or the openid scope is missing without a user information endpoint. For
        /// <see cref="OAuth2Options"/>, also: the provider name or the user mapping is missing. The options are
        /// <see cref="AppleOAuth2Options"/>, which only a web client can sign in with. The options of a built-in provider have
        /// the token endpoint and the device authorization endpoint on different hosts, because only one of them was replaced.
        /// Also: <see cref="OAuth2OptionsBase.AuthorizationParameters"/> is null, has an empty name or a null value, or names a
        /// parameter that the library or the provider sets.
        /// </exception>
        public DeviceOAuth2Client(OAuth2OptionsBase options, HttpClient? httpClient = null) : this(options, httpClient, DeviceClock.System)
        {
        }

        internal DeviceOAuth2Client(OAuth2OptionsBase options, HttpClient? httpClient, DeviceClock clock)
        {
            ArgumentNullException.ThrowIfNull(options);

            var client = new OAuth2Client(options, httpClient, publicClient: true, RedirectUriRule.None);
            if (!client.HasDeviceAuthorizationEndpoint)
            {
                throw new ArgumentException(
                    $"{client.ProviderName} has no device authorization endpoint. Sign in with {nameof(LoopbackOAuth2Client)} or {nameof(AppOAuth2Client)} instead, "
                    + $"or set {nameof(OAuth2OptionsBase.DeviceAuthorizationEndpoint)} if the provider has one.",
                    nameof(options));
            }
            if (options.IsOnUnexpectedHost(options.DeviceAuthorizationEndpoint))
            {
                throw new ArgumentException(
                    $"{nameof(OAuth2OptionsBase.TokenEndpoint)} and {nameof(OAuth2OptionsBase.DeviceAuthorizationEndpoint)} are on different hosts. "
                    + $"When you replace the endpoints of {client.ProviderName}, replace {nameof(OAuth2OptionsBase.DeviceAuthorizationEndpoint)} too.",
                    nameof(options));
            }
            _signIn = new PublicSignIn(client);
            _clock = clock;
        }

        /// <summary>
        /// Requests a code, shows it through <paramref name="showCode"/>, waits until the user has approved the sign-in, and
        /// retrieves the user information.
        /// </summary>
        /// <param name="showCode">
        /// Shows the user the code and the address to enter it at. The client starts to poll when the returned task completes, so
        /// the task must complete once the code is shown, not when the user closes it. Do not expect it to run on the thread or
        /// the synchronization context of the caller: an application with a user interface dispatches to its UI thread itself.
        /// </param>
        /// <param name="cancellationToken">
        /// Cancels the sign-in, including the requests to the provider after the approval. It does not end a
        /// <paramref name="showCode"/> that is still running.
        /// </param>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// <para>
        /// These failures become a failed result:
        /// </para>
        /// <list type="bullet">
        /// <item><description>
        /// An <see cref="OAuth2Exception"/> when the provider returned an error or a response that cannot be used. When the user
        /// declined, <see cref="OAuth2Exception.Error"/> is the code of the provider: <c>access_denied</c>, or
        /// <c>authorization_declined</c> from Microsoft Entra ID.
        /// </description></item>
        /// <item><description>
        /// A <see cref="TimeoutException"/> when the code expired. Its inner exception is the last failure of the polling, when
        /// the provider could not be reached at the end.
        /// </description></item>
        /// <item><description>
        /// An <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is canceled, or when
        /// <paramref name="showCode"/> throws one.
        /// </description></item>
        /// <item><description>
        /// The failures of the requests described on <see cref="OAuth2Client.CompleteAuthorizationAsync"/>, when the code cannot be
        /// requested or the user information cannot be read. A failure while the client polls does not end the sign-in: it
        /// polls again, less often, until the code expires.
        /// </description></item>
        /// </list>
        /// <para>Any other exception propagates, including those of <paramref name="showCode"/>.</para>
        /// <para>
        /// Show the user which account signed in, because someone else may have entered the code (RFC 8628, section 5.5).
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="showCode"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// A sign-in is already in progress on this client, or <paramref name="showCode"/> returned null.
        /// </exception>
        public Task<AuthorizationResult> SignInAsync(Func<DeviceCodeInfo, Task> showCode, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(showCode);

            return RunAsync(
                showCode,
                token => _signIn.Client.CompleteDeviceAuthorizationAsync(token, cancellationToken),
                AuthorizationResult.Failure,
                cancellationToken);
        }

        /// <summary>
        /// Requests a code, shows it through <paramref name="showCode"/>, and waits until the user has approved the authorization,
        /// without reading the user: no user information request, and no check of an ID token.
        /// </summary>
        /// <param name="showCode">Shows the user the code, as for <see cref="SignInAsync"/>.</param>
        /// <param name="cancellationToken">Cancels the authorization, as for <see cref="SignInAsync"/>.</param>
        /// <returns>
        /// A successful result with the tokens and no callback parameters, or a failed result that carries the exception.
        /// </returns>
        /// <remarks>
        /// Use it for an application that needs an access token for an API and no identity. The same failures become a failed
        /// result as on <see cref="SignInAsync"/>, except those of the user information and the ID token, which are not read.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="showCode"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// A sign-in is already in progress on this client, or <paramref name="showCode"/> returned null.
        /// </exception>
        public Task<TokenAuthorizationResult> AuthorizeAsync(Func<DeviceCodeInfo, Task> showCode, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(showCode);

            return RunAsync(
                showCode,
                token => Task.FromResult(TokenAuthorizationResult.Success(_signIn.Client.ProviderName, token)),
                TokenAuthorizationResult.Failure,
                cancellationToken);
        }

        /// <summary>
        /// Obtains new tokens with a refresh token. A client secret that is set is sent only to a provider that requires one
        /// from a public client.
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
        /// <exception cref="System.Text.Json.JsonException">A successful response is not a JSON object.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public Task<TokenResponse> RefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
        {
            return _signIn.Client.RefreshTokenAsync(refreshToken, cancellationToken);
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
            return _signIn.Client.RevokeTokenAsync(token, kind, cancellationToken);
        }

        private async Task<TResult> RunAsync<TResult>(
            Func<DeviceCodeInfo, Task> showCode,
            Func<TokenResponse, Task<TResult>> complete,
            Func<Exception, TResult> failure,
            CancellationToken cancellationToken)
            where TResult : class
        {
            using (_signIn.Enter())
            {
                if (PublicSignIn.CanceledBeforeStart(cancellationToken, failure) is { } canceled)
                    return canceled;

                DeviceAuthorization authorization;
                try
                {
                    authorization = await _signIn.Client.RequestDeviceAuthorizationAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (OAuth2Client.IsSignInFailure(ex, cancellationToken) || ex is OperationCanceledException)
                {
                    return failure(ex);
                }

                DateTimeOffset expiresAt = _clock.UtcNow + authorization.Lifetime;
                var code = new DeviceCodeInfo(
                    authorization.UserCode, authorization.VerificationUri, authorization.VerificationUriComplete, expiresAt);
                try
                {
                    Task shown = showCode(code)
                        ?? throw new InvalidOperationException("The function that shows the code returned null instead of a task.");
                    await shown.ConfigureAwait(false);
                }
                catch (OperationCanceledException ex)
                {
                    return failure(ex);
                }

                TokenResponse token;
                try
                {
                    var poller = new DeviceTokenPoller(
                        _clock,
                        cancellation => _signIn.Client.PollDeviceTokenAsync(authorization.DeviceCode, cancellation),
                        authorization.Interval,
                        expiresAt);
                    token = await poller.RunAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OAuth2Exception or TimeoutException or OperationCanceledException)
                {
                    return failure(ex);
                }

                return await PublicSignIn.CompleteAsync(() => complete(token), failure, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
