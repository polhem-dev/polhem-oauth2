namespace Polhem.OAuth2
{
    /// <summary>
    /// Signs a user in from a mobile application, such as a .NET MAUI application on Android, iOS or Mac Catalyst. The
    /// application opens the authorization URL in the system browser session, and the provider redirects back to the
    /// application with a custom scheme or an https URI bound to it, as described in RFC 8252.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The client does not depend on a UI framework. The function passed to the constructor opens the authorization URL and
    /// returns the URI the provider redirected to. With .NET MAUI it returns <c>WebAuthenticatorResult.CallbackUri</c>.
    /// </para>
    /// <para>
    /// <see cref="OAuth2OptionsBase.RedirectUri"/> must be an absolute https URI or a custom scheme URI, such as
    /// <c>com.example.app:/oauth2redirect</c>, without a fragment, and it must be registered with the provider. Which forms a
    /// provider accepts depends on the provider and the platform (ADR-006).
    /// </para>
    /// <para>
    /// A client secret distributed with an application can be extracted from it, so it cannot be kept confidential. For that
    /// reason the client always uses PKCE, whatever <see cref="OAuth2OptionsBase.UsePkce"/> is set to, and sends a client secret
    /// that is set only to a provider that requires one from a public client, as <see cref="LoopbackOAuth2Client"/> does.
    /// </para>
    /// <para>
    /// The user information is not proof of identity for a server. An application that signs in to its own back end lets the
    /// back end sign the user in instead.
    /// </para>
    /// <para>The options are copied when the client is created, so later changes to them have no effect.</para>
    /// </remarks>
    public sealed class AppOAuth2Client
    {
        private readonly PublicSignIn _signIn;
        private readonly Func<Uri, Uri, CancellationToken, Task<Uri>> _authenticate;

        /// <summary>
        /// Initializes a new instance of the <see cref="AppOAuth2Client"/> class.
        /// </summary>
        /// <param name="options">The OAuth2 options. Their type selects the provider.</param>
        /// <param name="authenticate">
        /// Opens the authorization URL and returns the URI the provider redirected to. It receives the authorization URL, the
        /// redirect URI and the cancellation token of <see cref="SignInAsync"/>.
        /// </param>
        /// <param name="httpClient">
        /// The HTTP client for requests to the provider, or null to use a shared instance. The client does not dispose it.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="authenticate"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The redirect URI is not an absolute https URI or custom scheme URI without a fragment, the client ID is empty, a
        /// scope is empty, or an endpoint is not an absolute https URI without a fragment. For <see cref="OidcOAuth2Options"/>, also: the provider name is empty, the
        /// issuer is not valid, or the issuer or the openid scope is missing without a user information endpoint. For
        /// <see cref="OAuth2Options"/>, also: the provider name or the user mapping is missing, or
        /// <see cref="OAuth2Options.RequiresClientSecret"/> is true. The options
        /// are <see cref="AppleOAuth2Options"/>, which only a web client can sign in with, or <see cref="GitHubOAuth2Options"/>,
        /// which an application signs in with through its own back end.
        /// Also: <see cref="OAuth2OptionsBase.AuthorizationParameters"/> is null, has an empty name or a null value, or names a
        /// parameter that the library or the provider sets.
        /// </exception>
        public AppOAuth2Client(
            OAuth2OptionsBase options, Func<Uri, Uri, CancellationToken, Task<Uri>> authenticate, HttpClient? httpClient = null)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(authenticate);

            _signIn = new PublicSignIn(new OAuth2Client(options, httpClient, publicClient: true, RedirectUriRule.App));
            _authenticate = authenticate;
        }

        /// <summary>
        /// Opens the authorization URL through the function passed to the constructor, reads the parameters of the URI the
        /// provider redirected to, and exchanges the authorization code for tokens and user information.
        /// </summary>
        /// <param name="cancellationToken">Cancels the sign-in, including the requests to the provider after the redirect.</param>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// In addition to the failures described on <see cref="OAuth2Client.CompleteAuthorizationAsync"/>, an
        /// <see cref="OperationCanceledException"/> becomes a failed result: when the function throws one, which is how
        /// <c>WebAuthenticator</c> reports that the user closed the sign-in, and when <paramref name="cancellationToken"/> is
        /// canceled. Any other exception from the function propagates.
        /// </remarks>
        /// <exception cref="InvalidOperationException">
        /// A sign-in is already in progress on this client, or the function returned null.
        /// </exception>
        public Task<AuthorizationResult> SignInAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(
                () => _signIn.Client.CreateAuthorizationRequest(),
                (callback, pending) => _signIn.Client.CompleteAuthorizationAsync(callback, pending, cancellationToken),
                AuthorizationResult.Failure,
                cancellationToken);
        }

        /// <summary>
        /// Opens the authorization URL through the function passed to the constructor, reads the parameters of the URI the
        /// provider redirected to, and exchanges the authorization code for tokens, without reading the user: no user
        /// information request, and no check of an ID token.
        /// </summary>
        /// <param name="cancellationToken">Cancels the authorization, including the request to the token endpoint after the redirect.</param>
        /// <returns>
        /// A successful result with the tokens and the other parameters of the redirect, or a failed result that carries the exception.
        /// </returns>
        /// <remarks>
        /// Use it for an application that needs an access token for an API and no identity. The checks of the redirect and of
        /// the token response are those of <see cref="SignInAsync"/>, and the same failures become a failed result, except
        /// those of the user information and the ID token, which are not read.
        /// </remarks>
        /// <exception cref="InvalidOperationException">
        /// A sign-in is already in progress on this client, or the function returned null.
        /// </exception>
        public Task<TokenAuthorizationResult> AuthorizeAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(
                () => _signIn.Client.CreateAuthorizationRequest(),
                (callback, pending) => _signIn.Client.CompleteTokenAuthorizationAsync(callback, pending, cancellationToken),
                TokenAuthorizationResult.Failure,
                cancellationToken);
        }

        /// <summary>
        /// Opens the authorization URL of the implicit grant (RFC 6749, section 4.2) through the function passed to the
        /// constructor, and reads the access token from the URI the provider redirected to, without a token request and
        /// without reading the user.
        /// </summary>
        /// <param name="cancellationToken">Cancels the authorization.</param>
        /// <returns>
        /// A successful result with the access token and the other parameters of the redirect, or a failed result that carries
        /// the exception.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Use it only where the provider gives no other way to a public client, such as Google's Web application client in a
        /// browser, which refuses a code exchange without the client secret (ADR-012). Prefer
        /// <see cref="AuthorizeAsync"/> wherever the provider accepts a public client.
        /// </para>
        /// <para>
        /// IMPORTANT: The grant has costs. The access token travels in the fragment of the redirect URI, the response carries
        /// no refresh token, and OAuth 2.1 drops the grant. When the token expires, authorize again: Google remembers the
        /// user's grant and does not ask for consent again, though it may ask the user to choose an account. The grant only authorizes. The token says nothing
        /// trustworthy about who the user is, because a token issued to another application looks the same, so the client
        /// offers no sign-in with it.
        /// </para>
        /// <para>
        /// The provider's redirect must carry the parameters in the fragment, the response of this grant. The state is checked
        /// as on <see cref="SignInAsync"/>, and an <see cref="OAuth2Exception"/> becomes a failed result when it does not match,
        /// when the provider returned an error, when the redirect has no access token, or when it names a token type other
        /// than Bearer. An <see cref="OperationCanceledException"/> becomes a failed result as on <see cref="SignInAsync"/>.
        /// The token's <see cref="TokenResponse.RawJson"/> is empty, because no token endpoint answered.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">
        /// A sign-in is already in progress on this client, or the function returned null.
        /// </exception>
        public Task<TokenAuthorizationResult> AuthorizeImplicitAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(
                () => _signIn.Client.CreateImplicitAuthorizationRequest(),
                (callback, pending) => Task.FromResult(_signIn.Client.CompleteImplicitAuthorization(callback, pending)),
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
            Func<AuthorizationRequest> createRequest,
            Func<AuthorizationCallback, PendingAuthorization, Task<TResult>> complete,
            Func<Exception, TResult> failure,
            CancellationToken cancellationToken)
            where TResult : class
        {
            using (_signIn.Enter())
            {
                if (PublicSignIn.CanceledBeforeStart(failure, cancellationToken) is { } canceled)
                    return canceled;

                AuthorizationRequest authorization = createRequest();
                var redirectUri = new Uri(authorization.Pending.RedirectUri);

                Uri callbackUri;
                try
                {
                    callbackUri = await _authenticate(new Uri(authorization.Url), redirectUri, cancellationToken).ConfigureAwait(false)
                        ?? throw new InvalidOperationException("The authenticate function returned null instead of the callback URI.");
                }
                catch (OperationCanceledException ex)
                {
                    return failure(ex);
                }

                var callback = CallbackQuery.FromUri(callbackUri);
                return await PublicSignIn
                    .CompleteAsync(() => complete(callback, authorization.Pending), failure, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }
}
