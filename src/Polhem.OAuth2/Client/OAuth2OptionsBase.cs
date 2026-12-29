namespace Polhem.OAuth2
{
    /// <summary>
    /// The base class for OAuth2 options: the client credentials, the redirect URI and the provider endpoints. Common providers
    /// have a derived type each, <see cref="OidcOAuth2Options"/> is for any other OpenID Connect provider, and
    /// <see cref="OAuth2Options"/> for any other OAuth2 provider.
    /// </summary>
    /// <remarks>
    /// Only this package derives from the class, so the options of an application always select one of its providers.
    /// </remarks>
    public abstract class OAuth2OptionsBase
    {
        // Schemes an application redirect URI cannot use. Uri reports the scheme in lower case.
        private static readonly HashSet<string> s_nonAppSchemes =
            new([Uri.UriSchemeHttp, "javascript", "data", Uri.UriSchemeFile], StringComparer.Ordinal);

        private protected OAuth2OptionsBase()
        {
        }

        /// <summary>
        /// Gets or sets the client ID that identifies the application to the provider. It is required.
        /// </summary>
        public string ClientId { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the client secret that authenticates the application to the provider.
        /// </summary>
        /// <remarks>Keep this value out of source control and logs.</remarks>
        public string ClientSecret { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets how the client secret is sent to the token endpoint, and to the device authorization and revocation
        /// endpoints. The default is <see cref="ClientAuthenticationMethod.ClientSecretPost"/>.
        /// </summary>
        /// <remarks>
        /// It applies whenever the client secret is sent: by <see cref="OAuth2Client"/>, and by a public client for a provider
        /// that requires the secret from one. Set <see cref="ClientAuthenticationMethod.ClientSecretBasic"/> for an application
        /// that the provider registered for <c>client_secret_basic</c>, which Okta assigns to a web application by default.
        /// </remarks>
        public ClientAuthenticationMethod ClientAuthentication { get; set; } = ClientAuthenticationMethod.ClientSecretPost;

        /// <summary>
        /// Gets or sets the URI the provider sends the user back to after sign-in. It is required by every client that has a
        /// redirect, and must match a redirect URI registered with the provider.
        /// </summary>
        /// <remarks>
        /// <see cref="OAuth2Client"/> requires an absolute http or https URI, and <see cref="LoopbackOAuth2Client"/> an http URI
        /// on a loopback address. <see cref="AppOAuth2Client"/> requires an absolute https URI or a custom scheme URI, such as
        /// <c>com.example.app:/oauth2redirect</c>, without a fragment. <see cref="DeviceOAuth2Client"/> does not use it.
        /// </remarks>
        public string RedirectUri { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the scopes to request. They are joined with spaces, as RFC 6749, section 3.3, defines. For a provider that
        /// separates scopes with another character, write the whole list as one element, such as <c>read,profile</c>.
        /// </summary>
        public string[] Scopes { get; set; } = new[] { "openid", "email", "profile" };

        /// <summary>
        /// Gets or sets the authorization endpoint. It must be an absolute https URI without a fragment.
        /// </summary>
        /// <remarks>
        /// A query is kept, and the parameters of the authorization request are added after it (RFC 6749, section 3.1). Do not
        /// put a parameter there that the client sends itself, such as <c>scope</c> or <c>state</c>, because a parameter must
        /// not appear twice.
        /// </remarks>
        public string AuthorizationEndpoint { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the token endpoint, where the authorization code is exchanged for tokens. It must be an absolute https URI
        /// without a fragment. A query is kept.
        /// </summary>
        public string TokenEndpoint { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the user information endpoint, which returns details such as the user's name and email address.
        /// It must be an absolute https URI without a fragment. A query is kept.
        /// </summary>
        /// <remarks>
        /// <see cref="OidcOAuth2Options"/> accepts an empty value and then reads the user from the ID token.
        /// </remarks>
        public string UserInfoEndpoint { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the device authorization endpoint, where <see cref="DeviceOAuth2Client"/> requests a code for the user to
        /// enter on another device (RFC 8628). It must be an absolute https URI without a fragment, or empty, which means that
        /// the provider has none. A query is kept.
        /// </summary>
        /// <remarks>
        /// It is set for Google, Microsoft Entra ID, Auth0, Okta and GitHub, and
        /// <see cref="OidcOAuth2Options.FromDiscoveryAsync"/> reads it from the discovery document. Set it yourself for another
        /// provider, or for one that has the endpoint but does not list it. The other clients do not use it.
        /// </remarks>
        public string DeviceAuthorizationEndpoint { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the revocation endpoint, where <see cref="OAuth2Client.RevokeTokenAsync"/> and the same method of the
        /// other clients revoke a token (RFC 7009). It must be an absolute https URI without a fragment, or empty, which means
        /// that the provider has none. A query is kept.
        /// </summary>
        /// <remarks>
        /// It is set for Google, LINE, Sign in with Apple, Auth0 and Okta, and
        /// <see cref="OidcOAuth2Options.FromDiscoveryAsync"/> reads it from the discovery document. Set it yourself for another
        /// provider that follows RFC 7009. GitHub, Facebook and Microsoft Entra ID have APIs of their own instead, which the
        /// library does not call. When you replace the token endpoint of a provider that has it set, replace it too, or
        /// <see cref="OAuth2Client.RevokeTokenAsync"/> refuses to send the token to another host. It
        /// does not notice a token endpoint that was moved to another path of the same host.
        /// </remarks>
        public string RevocationEndpoint { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether the flow uses PKCE. The default is <see langword="true"/>.
        /// </summary>
        /// <remarks>
        /// <see cref="LoopbackOAuth2Client"/> and <see cref="AppOAuth2Client"/> always use PKCE, whatever this property is set to.
        /// RFC 9700, section 2.1.1, asks every client to use PKCE, confidential ones as well, and this library sends no
        /// <c>nonce</c> in its place. Turn it off only for a provider that refuses the parameters.
        /// </remarks>
        public bool UsePkce { get; set; } = true;

        /// <summary>
        /// Gets or sets parameters to add to the authorization request, after the parameters the provider sends, such as
        /// <c>access_type=offline</c>, which Google needs to return a refresh token.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The client refuses, when it is created, a name that the library or the provider sets itself, such as <c>state</c>,
        /// <c>redirect_uri</c> or <c>code_challenge</c>, compared without regard to case. It also refuses <c>response_mode</c>;
        /// <c>request</c> and <c>request_uri</c>, which would let a request object replace those values; <c>client_secret</c>
        /// and <c>code_verifier</c>, which must not travel through the browser; and a name with leading or trailing white space.
        /// The constructors of
        /// <see cref="OAuth2Client"/>, <see cref="LoopbackOAuth2Client"/>, <see cref="AppOAuth2Client"/> and
        /// <see cref="DeviceOAuth2Client"/> throw <see cref="ArgumentException"/> for it.
        /// </para>
        /// <para><see cref="DeviceOAuth2Client"/> adds the parameters to the request to <see cref="DeviceAuthorizationEndpoint"/>.</para>
        /// <para>The parameters are copied with the options when the client is created.</para>
        /// </remarks>
        public IDictionary<string, string> AuthorizationParameters { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// Gets a value indicating whether <see cref="UserInfoEndpoint"/> must be set. A provider that can read the user from
        /// the ID token instead returns false.
        /// </summary>
        internal virtual bool RequiresUserInfoEndpoint => true;

        /// <summary>
        /// Creates the provider for these options. Each options type creates its own provider, so adding a provider needs no
        /// change to a list of types elsewhere.
        /// </summary>
        /// <param name="httpClientFactory">Returns the HTTP client for a request to the provider, or null to use a shared instance.</param>
        /// <returns>The provider.</returns>
        internal abstract OAuth2Provider CreateProvider(Func<HttpClient>? httpClientFactory);

        /// <summary>
        /// Creates a copy that later changes to these options do not affect.
        /// </summary>
        /// <returns>The copy.</returns>
        internal OAuth2OptionsBase Clone()
        {
            var copy = (OAuth2OptionsBase)MemberwiseClone();
            if (Scopes is not null)
                copy.Scopes = (string[])Scopes.Clone();
            if (AuthorizationParameters is not null)
                copy.AuthorizationParameters = new Dictionary<string, string>(AuthorizationParameters, StringComparer.Ordinal);
            return copy;
        }

        /// <summary>
        /// Checks the settings that every client needs.
        /// </summary>
        /// <param name="redirectUriRule">The rule that the redirect URI must pass.</param>
        /// <returns>A message that describes the first invalid setting, or null if the settings are valid.</returns>
        internal string? GetValidationError(RedirectUriRule redirectUriRule)
        {
            if (string.IsNullOrWhiteSpace(ClientId))
                return $"{nameof(ClientId)} is required.";
            if (redirectUriRule == RedirectUriRule.App && !IsAppRedirectUri(RedirectUri))
                return $"{nameof(RedirectUri)} must be an absolute https URI or a custom scheme URI, without a fragment.";
            if (redirectUriRule == RedirectUriRule.Web && !IsWebUri(RedirectUri))
                return $"{nameof(RedirectUri)} must be an absolute http or https URI.";
            if (Scopes is null || Scopes.Any(string.IsNullOrWhiteSpace))
                return $"{nameof(Scopes)} cannot be null or contain an empty scope.";
            if (ClientAuthentication is not (ClientAuthenticationMethod.ClientSecretPost or ClientAuthenticationMethod.ClientSecretBasic))
                return $"{nameof(ClientAuthentication)} is not a supported method.";
            if (AuthorizationParameters is null
                || AuthorizationParameters.Any(parameter => string.IsNullOrWhiteSpace(parameter.Key)
                    || parameter.Key.Trim().Length != parameter.Key.Length
                    || parameter.Value is null))
                return $"{nameof(AuthorizationParameters)} cannot be null, or contain an empty name, a name with leading or trailing white space, or a null value.";
            return GetEndpointError();
        }

        /// <summary>
        /// Checks that every endpoint is an absolute https URI without a fragment, and then the settings that the provider
        /// adds. The client secret, authorization codes and tokens travel to these endpoints, so none of them may be sent
        /// unencrypted, and RFC 6749, section 3.1, allows an endpoint a query but no fragment, which would swallow the
        /// parameters added after it. An empty <see cref="UserInfoEndpoint"/> passes when <see cref="RequiresUserInfoEndpoint"/>
        /// is false, and an optional endpoint may always be empty.
        /// </summary>
        /// <returns>A message that names the first property that is not valid, or null if every one is valid.</returns>
        internal string? GetEndpointError()
        {
            if (!IsEndpointUri(AuthorizationEndpoint))
                return GetEndpointError(nameof(AuthorizationEndpoint));
            if (!IsEndpointUri(TokenEndpoint))
                return GetEndpointError(nameof(TokenEndpoint));
            if (!(string.IsNullOrEmpty(UserInfoEndpoint) && !RequiresUserInfoEndpoint) && !IsEndpointUri(UserInfoEndpoint))
                return GetEndpointError(nameof(UserInfoEndpoint));
            if (!IsOptionalEndpointUri(DeviceAuthorizationEndpoint))
                return GetEndpointError(nameof(DeviceAuthorizationEndpoint));
            if (!IsOptionalEndpointUri(RevocationEndpoint))
                return GetEndpointError(nameof(RevocationEndpoint));
            return GetProviderSettingsError();

            static string GetEndpointError(string endpoint) => $"{endpoint} must be an absolute https URI without a fragment.";
        }

        /// <summary>
        /// Checks the settings that a derived type adds. The default checks nothing.
        /// </summary>
        /// <returns>A message that describes the first invalid setting, or null if the settings are valid.</returns>
        private protected virtual string? GetProviderSettingsError()
        {
            return null;
        }

        /// <summary>
        /// Checks whether a value is an absolute https URI without a fragment, the rule for every endpoint.
        /// </summary>
        /// <param name="endpoint">The value to check, or null.</param>
        /// <returns>True if the value is an absolute https URI without a fragment; otherwise, false.</returns>
        private protected static bool IsEndpointUri(string? endpoint)
        {
            return endpoint is not null
                && Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
                && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
                && endpoint.IndexOf('#') < 0;
        }

        /// <summary>
        /// Checks the issuer settings that the options for any provider have.
        /// </summary>
        /// <param name="issuer">The issuer identifier, or null or empty when none is set.</param>
        /// <param name="required">Whether the redirect must name the issuer, which needs one to compare it with.</param>
        /// <returns>A message that describes the invalid setting, or null if the settings are valid.</returns>
        private protected static string? GetIssuerError(string? issuer, bool required)
        {
            if (string.IsNullOrEmpty(issuer))
                return required ? "Issuer is required when RequireCallbackIssuer is set, because the issuer of the redirect is compared with it." : null;
            return IsIssuerUri(issuer) ? null : "Issuer must be an absolute https URI without user information, a query or a fragment.";
        }

        // OpenID Connect Discovery 1.0, section 2, and RFC 8414, section 2: an issuer is a case-sensitive https URL without a query
        // or a fragment. User information is refused too, because the value appears in exception messages.
        internal static bool IsIssuerUri(string? issuer)
        {
            return IsEndpointUri(issuer)
                && issuer!.IndexOf('?') < 0
                && new Uri(issuer).UserInfo.Length == 0;
        }

        /// <summary>
        /// Checks an endpoint that a provider need not have: empty, or a value that passes the rule for every endpoint.
        /// </summary>
        /// <param name="endpoint">The value to check, or null.</param>
        /// <returns>True if the value is null, empty, or an absolute https URI without a fragment; otherwise, false.</returns>
        internal static bool IsOptionalEndpointUri(string? endpoint)
        {
            return string.IsNullOrEmpty(endpoint) || IsEndpointUri(endpoint);
        }

        /// <summary>
        /// Gets a value indicating whether the options are for any provider and name every endpoint themselves, rather than being the
        /// options of a built-in provider.
        /// </summary>
        internal virtual bool IsForAnyProvider => false;

        /// <summary>
        /// Gets the issuer that the <c>iss</c> parameter of the redirect must equal, or null or empty when it is not checked.
        /// The options of a built-in provider do not check it (ADR-017).
        /// </summary>
        internal virtual string? CallbackIssuer => null;

        /// <summary>
        /// Gets a value indicating whether a redirect without the <c>iss</c> parameter fails.
        /// </summary>
        internal virtual bool IsCallbackIssuerRequired => false;

        /// <summary>
        /// Checks whether an optional endpoint of a built-in provider is on another host than its token endpoint. The built-in
        /// providers have both on one host, so options whose token endpoint was moved, to GitHub Enterprise Server for example,
        /// would otherwise send a token or a client secret to the public provider that it is not meant for. The options for any
        /// provider name every endpoint themselves, so a different host is intended there.
        /// </summary>
        /// <param name="endpoint">The optional endpoint, which is valid and not empty.</param>
        /// <returns>True if the options are of a built-in provider and the hosts or ports differ; otherwise, false.</returns>
        internal bool IsOnUnexpectedHost(string endpoint)
        {
            return !IsForAnyProvider
                && !string.Equals(new Uri(TokenEndpoint).Authority, new Uri(endpoint).Authority, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Checks whether a redirect URI can return a sign-in to an application, such as a .NET MAUI application: an absolute
        /// URI with the https scheme or a custom scheme, such as <c>com.example.app:/oauth2redirect</c>, without a fragment.
        /// </summary>
        /// <param name="redirectUri">The redirect URI, or null.</param>
        /// <returns>
        /// True if an application can use the redirect URI; false if it is null or relative, has a fragment, which a provider
        /// could not append its parameters after, or uses the http scheme, a scheme that runs or embeds content, or the file scheme.
        /// </returns>
        /// <remarks>
        /// <see cref="AppOAuth2Client"/> applies this rule to <see cref="RedirectUri"/>, and the back-end relay of
        /// Polhem.OAuth2.AspNetCore applies it to the application redirect URIs it may return to (ADR-006). Whether a provider
        /// accepts a redirect URI that passes depends on the provider and the platform.
        /// </remarks>
        public static bool IsAppRedirectUri(string? redirectUri)
        {
            if (redirectUri is null || redirectUri.Contains('#') || !Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri))
                return false;
            // A custom scheme needs no period: Facebook requires fb<app id>, and Entra ID on Android requires msauth.
            // On Unix a path such as /callback parses as an absolute file URI, which the file scheme rejects.
            return !s_nonAppSchemes.Contains(uri.Scheme);
        }

        /// <summary>
        /// Checks whether a URI is an absolute http or https URI: the rule for the redirect URI of a web client, and for a URL
        /// that <see cref="SystemBrowser"/> may hand to the operating system shell.
        /// </summary>
        /// <param name="uri">The URI to check.</param>
        /// <returns><see langword="true"/> for an absolute http or https URI; otherwise, <see langword="false"/>.</returns>
        internal static bool IsWebUri(Uri uri)
        {
            return uri.IsAbsoluteUri
                && (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
                    || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal));
        }

        // On Unix a path such as /callback parses as an absolute file URI, so the scheme is checked as well.
        private static bool IsWebUri(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && IsWebUri(uri);
        }
    }
}
