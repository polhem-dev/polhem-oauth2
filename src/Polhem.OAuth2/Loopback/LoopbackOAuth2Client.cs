namespace Polhem.OAuth2
{
    /// <summary>
    /// Signs a user in from a desktop or console application. The authorization URL opens in the default browser, and the
    /// provider redirects back to a loopback address on which this client listens, as described in RFC 8252.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="OAuth2OptionsBase.RedirectUri"/> must be an <c>http</c> URI whose host is <c>localhost</c> or a loopback address,
    /// such as <c>http://127.0.0.1:53682/callback</c>, and it must be registered with the provider. Port 0 picks a free port
    /// for each sign-in, which only works with providers that accept any loopback port.
    /// </para>
    /// <para>
    /// A client secret distributed with a desktop application can be extracted from it, so it cannot be kept confidential.
    /// For that reason the client always uses PKCE, whatever <see cref="OAuth2OptionsBase.UsePkce"/> is set to, and sends a
    /// client secret that is set only to a provider that requires one from a public client: Google, LINE,
    /// GitHub, and <see cref="OAuth2Options"/> with <see cref="OAuth2Options.RequiresClientSecret"/>.
    /// </para>
    /// <para>The options are copied when the client is created, so later changes to them have no effect.</para>
    /// </remarks>
    public sealed class LoopbackOAuth2Client
    {
        private readonly PublicSignIn _signIn;
        private readonly string _configuredRedirectUri;
        private readonly Uri _redirectUri;
        private TimeSpan _timeout = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Initializes a new instance of the <see cref="LoopbackOAuth2Client"/> class.
        /// </summary>
        /// <param name="options">The OAuth2 options. Their type selects the provider.</param>
        /// <param name="httpClient">
        /// The HTTP client for requests to the provider, or null to use a shared instance. The client does not dispose it.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The redirect URI is not an absolute http URI on localhost or a loopback address, the client ID is empty, a scope is
        /// empty, or an endpoint is not an absolute https URI without a fragment. For <see cref="OidcOAuth2Options"/>, also: the provider name is empty, the
        /// issuer is not valid, or the issuer or the openid scope is missing without a user information endpoint. For
        /// <see cref="OAuth2Options"/>, also: the provider name or the user mapping is missing. The options
        /// are <see cref="AppleOAuth2Options"/>, which only a web client can sign in with.
        /// Also: <see cref="OAuth2OptionsBase.AuthorizationParameters"/> is null, has an empty name or a null value, or names a
        /// parameter that the library or the provider sets.
        /// </exception>
        public LoopbackOAuth2Client(OAuth2OptionsBase options, HttpClient? httpClient = null)
        {
            ArgumentNullException.ThrowIfNull(options);

            // The redirect URI is read from the copy that the client made and validated, not from the options, which the
            // caller can still change.
            var client = new OAuth2Client(options, httpClient, publicClient: true);
            if (!Uri.TryCreate(client.RedirectUri, UriKind.Absolute, out var redirectUri) || !LoopbackListener.IsLoopbackRedirectUri(redirectUri))
                throw new ArgumentException("The redirect URI must be an absolute http URI on localhost or a loopback address.", nameof(options));

            _signIn = new PublicSignIn(client);
            _configuredRedirectUri = client.RedirectUri;
            _redirectUri = redirectUri;
        }

        /// <summary>
        /// Gets or sets how long <see cref="SignInAsync"/> waits for the provider to redirect back. The default is 5 minutes.
        /// </summary>
        /// <remarks>
        /// The time is counted from just before the authorization URL is opened, so the time that <see cref="OpenBrowser"/>
        /// takes counts as well. <see cref="SignInAsync"/> reads this property when it starts, so a change made during a
        /// sign-in applies to the next one.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">The value is not positive, or is longer than <see cref="int.MaxValue"/> milliseconds.</exception>
        public TimeSpan Timeout
        {
            get => _timeout;
            set => _timeout = LoopbackCallbackReceiver.ValidateTimeout(value);
        }

        /// <summary>
        /// Gets or sets the function that opens the authorization URL. When it is null, the URL opens in the default browser of
        /// the operating system. Set it to open the URL another way, for example through the launcher of a UI framework.
        /// </summary>
        /// <remarks>
        /// <see cref="SignInAsync"/> calls it after the listener has started, and waits for the returned task before it waits
        /// for the redirect. An exception from the function or its task propagates from <see cref="SignInAsync"/>.
        /// <see cref="SignInAsync"/> reads this property when it starts, so a change made during a sign-in applies to the next one.
        /// </remarks>
        public Func<Uri, Task>? OpenBrowser { get; set; }

        /// <summary>
        /// Opens the authorization URL in the browser, waits for the provider to redirect back, and exchanges the
        /// authorization code for tokens and user information.
        /// </summary>
        /// <param name="cancellationToken">Cancels the sign-in, including the requests to the provider after the redirect.</param>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// <para>
        /// In addition to the failures described on <see cref="OAuth2Client.CompleteAuthorizationAsync"/>, these become a
        /// failed result: a <see cref="TimeoutException"/> when no redirect arrives within <see cref="Timeout"/>, and an
        /// <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is canceled. Any other exception propagates.
        /// </para>
        /// <para>
        /// Only a request for the redirect path that names the redirect host and carries the state of this sign-in ends the
        /// wait. Other requests to the loopback address, which any web page open in the browser could send, are answered and ignored.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">A sign-in is already in progress on this client.</exception>
        /// <exception cref="System.Net.Sockets.SocketException">The port of the redirect URI cannot be listened on, for example because it is in use.</exception>
        /// <exception cref="System.ComponentModel.Win32Exception"><see cref="OpenBrowser"/> is null and no browser can be started.</exception>
        /// <exception cref="PlatformNotSupportedException"><see cref="OpenBrowser"/> is null and the platform cannot start a process, as on iOS.</exception>
        public Task<AuthorizationResult> SignInAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(
                (callback, pending) => _signIn.Client.CompleteAuthorizationAsync(callback, pending, cancellationToken),
                AuthorizationResult.Failure,
                cancellationToken);
        }

        /// <summary>
        /// Opens the authorization URL in the browser, waits for the provider to redirect back, and exchanges the
        /// authorization code for tokens, without reading the user: no user information request, and no check of an ID token.
        /// </summary>
        /// <param name="cancellationToken">Cancels the authorization, including the request to the token endpoint after the redirect.</param>
        /// <returns>
        /// A successful result with the tokens and the other parameters of the redirect, or a failed result that carries the exception.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Use it for an application that needs an access token for an API and no identity. Google's picker for desktop
        /// applications, for example, accepts the <c>https://www.googleapis.com/auth/drive.file</c> scope only on its own,
        /// so the token response has no ID token and the user information endpoint cannot be read with it.
        /// </para>
        /// <para>
        /// The checks of the redirect and of the token response are those of <see cref="SignInAsync"/>, and the same failures
        /// become a failed result, except those of the user information and the ID token, which are not read.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">A sign-in is already in progress on this client.</exception>
        /// <exception cref="System.Net.Sockets.SocketException">The port of the redirect URI cannot be listened on, for example because it is in use.</exception>
        /// <exception cref="System.ComponentModel.Win32Exception"><see cref="OpenBrowser"/> is null and no browser can be started.</exception>
        /// <exception cref="PlatformNotSupportedException"><see cref="OpenBrowser"/> is null and the platform cannot start a process, as on iOS.</exception>
        public Task<TokenAuthorizationResult> AuthorizeAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(
                (callback, pending) => _signIn.Client.CompleteTokenAuthorizationAsync(callback, pending, cancellationToken),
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
            Func<AuthorizationCallback, PendingAuthorization, Task<TResult>> complete,
            Func<Exception, TResult> failure,
            CancellationToken cancellationToken)
            where TResult : class
        {
            using (_signIn.Enter())
            {
                if (PublicSignIn.CanceledBeforeStart(cancellationToken, failure) is { } canceled)
                    return canceled;

                TimeSpan timeoutValue = _timeout;
                Func<Uri, Task>? openBrowser = OpenBrowser;

                using (var listener = LoopbackListener.Start(_redirectUri))
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    // With port 0 the bound port differs on every sign-in, and both the authorization request and the token
                    // request must send the redirect URI with that port.
                    string redirectUri = _redirectUri.Port == 0 ? listener.RedirectUri.AbsoluteUri : _configuredRedirectUri;
                    AuthorizationRequest authorization = _signIn.Client.CreateAuthorizationRequest(redirectUri);

                    timeout.CancelAfter(timeoutValue);
                    await LoopbackCallbackReceiver.OpenAsync(openBrowser, new Uri(authorization.Url)).ConfigureAwait(false);

                    AuthorizationCallback callback;
                    try
                    {
                        callback = await LoopbackCallbackReceiver.ReceiveAsync(listener, authorization.Pending.State, timeout.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException ex)
                    {
                        return cancellationToken.IsCancellationRequested
                            ? failure(ex)
                            : failure(new TimeoutException("No redirect arrived before the timeout."));
                    }

                    return await PublicSignIn
                        .CompleteAsync(() => complete(callback, authorization.Pending), failure, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }
    }
}
