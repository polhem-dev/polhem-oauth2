using System.Text.Json;

namespace Polhem.OAuth2
{
    /// <summary>
    /// OAuth2 options for any provider that supports the authorization code flow of OAuth 2.0 but not OpenID Connect, such as
    /// Bitbucket Cloud. Name the provider with <see cref="ProviderName"/>, set its three endpoints, and map its user
    /// information with <see cref="MapUser"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use <see cref="OidcOAuth2Options"/> for a provider that supports OpenID Connect, which needs no mapping and checks the
    /// ID token. These options do not check an ID token: one that the token endpoint returns is only passed on as
    /// <see cref="TokenResponse.IdToken"/>.
    /// </para>
    /// <para>
    /// The state, PKCE, the https endpoints and the token type are checked as for every other provider. Whether a provider
    /// accepts the redirect URI of a loopback, .NET MAUI or browser client, and a client without a secret, depends on the
    /// rules of that provider.
    /// </para>
    /// </remarks>
    public sealed class OAuth2Options : OAuth2OptionsBase
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OAuth2Options"/> class. It requests no scope until
        /// <see cref="OAuth2OptionsBase.Scopes"/> is set, and the authorization request then has no <c>scope</c> parameter.
        /// </summary>
        public OAuth2Options()
        {
            Scopes = Array.Empty<string>();
        }

        /// <summary>
        /// Gets or sets the provider name, such as <c>Bitbucket</c>, which <see cref="OAuth2Client.ProviderName"/> and
        /// <see cref="AuthorizationResult.ProviderName"/> report and error messages use. It is required, and has no default.
        /// </summary>
        /// <remarks>
        /// A user is identified by <see cref="UserInfo.UserId"/> together with the provider name, and the user IDs of two
        /// providers can be the same value for different people. Give each provider of an application a name of its own, and
        /// keep the name once users have signed in with it. The name of a provider that the library supports with options of
        /// its own, such as <c>Google</c>, is refused whatever its case, and the web packages refuse two clients with the same
        /// name and different token endpoints, or the same name as a client of <see cref="OidcOAuth2Options"/>. Clients that share
        /// a name must also map the same ID of the same accounts, which the web packages cannot check.
        /// </remarks>
        public string ProviderName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the issuer identifier of the provider: an absolute https URI without user information, a query or a
        /// fragment, written exactly as the provider sends it in the <c>iss</c> parameter of the redirect (RFC 9207). It is optional.
        /// </summary>
        /// <remarks>
        /// When it is set, an <c>iss</c> parameter that does not equal it, compared ordinally, fails the sign-in before the
        /// authorization code is exchanged. That stops a mix-up attack, in which this provider sends the user on to another one to
        /// obtain its code, if the other one sends the parameter or <see cref="RequireCallbackIssuer"/> is set. A provider that publishes authorization server metadata (RFC 8414) names its issuer there.
        /// </remarks>
        public string Issuer { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether a sign-in fails when the redirect of the provider has no <c>iss</c> parameter
        /// (RFC 9207). The default is <see langword="false"/>. It needs <see cref="Issuer"/>.
        /// </summary>
        /// <remarks>
        /// Set it for a provider that documents that it sends the parameter, or whose metadata has
        /// <c>authorization_response_iss_parameter_supported</c>. An error of the provider without the parameter is still reported as
        /// that error.
        /// </remarks>
        public bool RequireCallbackIssuer { get; set; }

        /// <summary>
        /// Gets or sets the function that maps the JSON object of the user information endpoint to a <see cref="UserInfo"/>.
        /// It is required.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The sign-in fails with an <see cref="OAuth2Exception"/> when the function returns null or a user whose
        /// <see cref="UserInfo.UserId"/> is null, empty or white space, because an empty ID would give different people the
        /// same account. Map an ID that identifies the account for good, not a user name or an email address that can change.
        /// Do not map it with <see cref="JsonElement.GetRawText"/>, which returns the text <c>null</c> for a JSON null, so the ID
        /// would not be empty. For a numeric ID use <see cref="JsonElement.GetInt64"/>, which throws for a null.
        /// </para>
        /// <para>
        /// An <see cref="OAuth2Exception"/> or a <see cref="JsonException"/> that the function throws becomes a failed result.
        /// An error of the mapping itself propagates to the caller, such as the <see cref="KeyNotFoundException"/> of
        /// <see cref="JsonElement.GetProperty(string)"/> for a missing field, or the <see cref="InvalidOperationException"/>
        /// of <see cref="JsonElement.GetString"/> for a number. Read an optional field with
        /// <see cref="JsonElement.TryGetProperty(string, out JsonElement)"/>.
        /// </para>
        /// <para>
        /// The element is valid only while the function runs. Several sign-ins can call the function at the same time, so it
        /// must not change shared state without synchronization.
        /// </para>
        /// </remarks>
        public Func<JsonElement, UserInfo>? MapUser { get; set; }

        /// <summary>
        /// Gets or sets an action that changes the user information request before it is sent, for example to add a header or
        /// to use POST, or null to send a GET request with the access token as a bearer token.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The access token is already set on the request. The action must not replace
        /// <see cref="HttpRequestMessage.RequestUri"/> or set the <c>Host</c> header, or an <see cref="InvalidOperationException"/> propagates to the caller
        /// and nothing is sent, because the access token would go to a server that was not checked. Put a fixed query in
        /// <see cref="OAuth2OptionsBase.UserInfoEndpoint"/> instead.
        /// </para>
        /// <para>
        /// The action must finish its changes before it returns, so it must not be an <c>async</c> lambda: what one changes after
        /// its first <c>await</c> is not checked, and may come too late. Several sign-ins can call it at the same time, each with a
        /// request of its own.
        /// </para>
        /// </remarks>
        public Action<HttpRequestMessage>? PrepareUserInfoRequest { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the provider refuses a token request without the client secret, even from a
        /// public client that uses PKCE. The default is <see langword="false"/>.
        /// </summary>
        /// <remarks>
        /// When it is true, <see cref="LoopbackOAuth2Client"/> sends the client secret, which anyone can extract from a desktop
        /// application, and <see cref="AppOAuth2Client"/> refuses the options, because a mobile or browser application
        /// signs in through its own back end instead. <see cref="OAuth2Client"/> sends the client secret whenever it is set,
        /// whatever this property is set to.
        /// </remarks>
        public bool RequiresClientSecret { get; set; }

        /// <inheritdoc/>
        internal override bool IsForAnyProvider => true;

        /// <inheritdoc/>
        internal override string? CallbackIssuer => Issuer;

        /// <inheritdoc/>
        internal override bool IsCallbackIssuerRequired => RequireCallbackIssuer;

        internal override OAuth2Provider CreateProvider(Func<HttpClient>? httpClientFactory)
        {
            return new GenericOAuth2Provider(this, httpClientFactory);
        }

        /// <inheritdoc/>
        private protected override string? GetProviderSettingsError()
        {
            if ((ProviderNames.GetError(ProviderName) ?? GetIssuerError(Issuer, RequireCallbackIssuer)) is { } error)
                return error;
            return MapUser is null
                ? $"{nameof(MapUser)} is required, because the user information of an OAuth2 provider has no standard fields."
                : null;
        }
    }
}
