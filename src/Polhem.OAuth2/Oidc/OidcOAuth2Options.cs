namespace Polhem.OAuth2
{
    /// <summary>
    /// OAuth2 options for any OpenID Connect provider, such as Keycloak, GitLab, AWS Cognito or Authentik. Name the provider with
    /// <see cref="ProviderName"/>, and set the endpoints and <see cref="Issuer"/> yourself or read them from the discovery
    /// document of the provider with <see cref="FromDiscoveryAsync"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The user information comes from <see cref="OAuth2OptionsBase.UserInfoEndpoint"/>. When it is empty, the user comes from the
    /// ID token that the token endpoint returns instead, which needs <see cref="Issuer"/> and the <c>openid</c> scope.
    /// </para>
    /// <para>
    /// The sign-in is the authorization code flow with PKCE. Whether a provider accepts the redirect URI of a loopback or
    /// .NET MAUI client depends on the rules of that provider.
    /// </para>
    /// </remarks>
    public sealed class OidcOAuth2Options : OAuth2OptionsBase
    {
        private const string OpenIdScope = "openid";

        /// <summary>
        /// Initializes a new instance of the <see cref="OidcOAuth2Options"/> class.
        /// </summary>
        public OidcOAuth2Options()
        {
            Scopes = new[] { OpenIdScope, "profile", "email" };
        }

        /// <summary>
        /// Gets or sets the provider name, such as <c>Keycloak</c> or <c>GitLab</c>, which
        /// <see cref="OAuth2Client.ProviderName"/> and <see cref="AuthorizationResult.ProviderName"/> report and error messages
        /// use. It is required, and has no default.
        /// </summary>
        /// <remarks>
        /// A user is identified by <see cref="UserInfo.UserId"/> together with the provider name, and the user IDs of two
        /// providers can be the same value for different people. Give each OpenID Connect provider of an application a name
        /// of its own, and keep the name once users have signed in with it. The name of a provider that the library supports
        /// with options of its own, such as <c>Google</c>, is refused whatever its case, and the web packages refuse two clients
        /// with the same name and different issuers, or the same name as a client of <see cref="OAuth2Options"/>.
        /// </remarks>
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the issuer identifier of the provider, such as <c>https://idp.example.com/realms/demo</c>: an absolute
        /// https URI without user information, a query or a fragment, written exactly as the <c>iss</c> claim of its ID tokens.
        /// It is optional while <see cref="OAuth2OptionsBase.UserInfoEndpoint"/> is set, and required when it is empty.
        /// </summary>
        /// <remarks>
        /// When it is set, the <c>iss</c> claim of the ID token must equal it, compared ordinally, or the sign-in fails. So must
        /// the <c>iss</c> parameter of the redirect, if the provider sends one, before the authorization code is exchanged. That
        /// stops a mix-up attack, in which this provider sends the user on to another one to obtain its code, if the other one sends
        /// the parameter or <see cref="RequireCallbackIssuer"/> is set.
        /// <see cref="FromDiscoveryAsync"/> sets it to the <c>issuer</c> of the discovery document.
        /// </remarks>
        public string Issuer { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether a sign-in fails when the redirect of the provider has no <c>iss</c> parameter
        /// (RFC 9207). The default is <see langword="false"/>. It needs <see cref="Issuer"/>.
        /// </summary>
        /// <remarks>
        /// <see cref="FromDiscoveryAsync"/> sets it when the discovery document has
        /// <c>authorization_response_iss_parameter_supported</c>. Set it back to <see langword="false"/> for a provider that says so
        /// but does not send the parameter. An error of the provider without the parameter is still reported as that error.
        /// </remarks>
        public bool RequireCallbackIssuer { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether a sign-in that reads the user fails when the token response has no ID token.
        /// The default is <see langword="false"/>. It needs <see cref="Issuer"/> and the <c>openid</c> scope.
        /// </summary>
        /// <remarks>
        /// Without it, a provider with a user information endpoint may leave the ID token out, and <see cref="UserInfo.Issuer"/>
        /// is then null. With it, a user that the sign-in returns always has the issuer, which an application needs when it
        /// identifies users by issuer and subject. <see cref="FromDiscoveryAsync"/> does not set it. A provider without a user
        /// information endpoint always needs the ID token.
        /// </remarks>
        public bool RequireIdToken { get; set; }

        /// <inheritdoc/>
        internal override bool RequiresUserInfoEndpoint => false;

        /// <inheritdoc/>
        internal override bool IsForAnyProvider => true;

        /// <inheritdoc/>
        internal override string? CallbackIssuer => Issuer;

        /// <inheritdoc/>
        internal override bool IsCallbackIssuerRequired => RequireCallbackIssuer;

        /// <summary>
        /// Creates options from the discovery document of a provider, <c>/.well-known/openid-configuration</c> under the
        /// authority: the authorization, token, user information, device authorization and revocation endpoints, <see cref="Issuer"/>,
        /// <see cref="RequireCallbackIssuer"/>, and <see cref="OAuth2OptionsBase.ClientAuthentication"/>. Set <see cref="ProviderName"/>, <see cref="OAuth2OptionsBase.ClientId"/>,
        /// <see cref="OAuth2OptionsBase.RedirectUri"/> and the other settings of the application on the result.
        /// </summary>
        /// <param name="authority">
        /// The issuer identifier of the provider, such as <c>https://idp.example.com/realms/demo</c>: an absolute https URI
        /// without user information, a query or a fragment.
        /// </param>
        /// <param name="httpClient">
        /// The HTTP client for the request, or null to use a shared instance. The shared instance does not follow redirects, so
        /// a provider that redirects the request fails with its status code. The method does not dispose the client.
        /// </param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The options that the document describes.</returns>
        /// <remarks>
        /// <para>
        /// The <c>issuer</c> of the document must equal <paramref name="authority"/>, as OpenID Connect Discovery 1.0, section
        /// 4.3, requires, compared ordinally except that a single trailing slash on either side is ignored:
        /// <c>https://tenant.auth0.com</c> matches the issuer <c>https://tenant.auth0.com/</c>. <see cref="Issuer"/> is set to
        /// the value of the document. A provider whose issuer is a template, such as the <c>common</c> tenant of Microsoft
        /// Entra ID, cannot be read this way.
        /// </para>
        /// <para>
        /// The document must name an authorization endpoint and a token endpoint, and these and the user information endpoint
        /// must be absolute https URIs without a fragment. A device authorization or revocation endpoint that is not one is left out, as
        /// if the document did not list it. When it lists <c>code_challenge_methods_supported</c>, the list must contain <c>S256</c>.
        /// <see cref="OAuth2OptionsBase.ClientAuthentication"/> is <see cref="ClientAuthenticationMethod.ClientSecretPost"/> when
        /// <c>token_endpoint_auth_methods_supported</c> lists <c>client_secret_post</c>, and
        /// <see cref="ClientAuthenticationMethod.ClientSecretBasic"/> otherwise, the default of the specification.
        /// </para>
        /// <para>
        /// The method sends a request each time it is called and caches nothing. Call it once when the application starts,
        /// for example before registering the client with dependency injection, not for each sign-in. Pass only an authority
        /// that the application trusts, never one that a user or a request supplies: the request goes wherever it points, and
        /// the options sign users in with whatever it describes. A document larger than 1 MiB is refused.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="authority"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="authority"/> is not an absolute https URI without user information, a query or a fragment.</exception>
        /// <exception cref="HttpRequestException">
        /// The request failed, the provider returned an unsuccessful status code, or the document is larger than 1 MiB.
        /// </exception>
        /// <exception cref="System.Text.Json.JsonException">The response is not a JSON object.</exception>
        /// <exception cref="OAuth2Exception">
        /// The document has no issuer or one that does not match <paramref name="authority"/>, a required endpoint is missing
        /// or is not an absolute https URI without a fragment, a list of supported values is not an array of strings,
        /// <c>authorization_response_iss_parameter_supported</c> is not a Boolean, or the
        /// provider lists the response types without the authorization code flow, or the code challenge methods without S256.
        /// </exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public static Task<OidcOAuth2Options> FromDiscoveryAsync(
            string authority, HttpClient? httpClient = null, CancellationToken cancellationToken = default)
        {
            return OidcDiscovery.LoadAsync(authority, httpClient, cancellationToken);
        }

        internal override OAuth2Provider CreateProvider(Func<HttpClient>? httpClientFactory)
        {
            return new OidcOAuth2Provider(this, httpClientFactory);
        }

        /// <inheritdoc/>
        private protected override string? GetProviderSettingsError()
        {
            if (GetIssuerError(Issuer, RequireCallbackIssuer) is { } error)
                return error;
            string? reason = string.IsNullOrEmpty(UserInfoEndpoint)
                ? $"when {nameof(UserInfoEndpoint)} is empty, because the user is read from the ID token."
                : RequireIdToken ? $"when {nameof(RequireIdToken)} is set." : null;
            if (reason is null)
                return null;
            if (string.IsNullOrEmpty(Issuer))
                return $"{nameof(Issuer)} is required {reason}";
            if (Scopes is null || !Scopes.Any(scope => scope is not null && scope.Split(' ').Contains(OpenIdScope, StringComparer.Ordinal)))
                return $"{nameof(Scopes)} must contain '{OpenIdScope}' {reason}";
            return null;
        }
    }
}
