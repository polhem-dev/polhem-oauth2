using System.Text.Json;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The provider for any OAuth2 provider, configured by <see cref="OAuth2Options"/>.
    /// </summary>
    internal sealed class GenericOAuth2Provider : OAuth2Provider
    {
        private readonly OAuth2Options _options;
        private readonly Func<JsonElement, UserInfo> _mapUser;

        /// <summary>
        /// Initializes a new instance of the <see cref="GenericOAuth2Provider"/> class.
        /// </summary>
        /// <param name="options">The OAuth2 options.</param>
        /// <param name="httpClientFactory">Returns the HTTP client for a request to the provider, or null to use a shared instance.</param>
        /// <exception cref="ArgumentException">An endpoint, the provider name or the user mapping of <paramref name="options"/> is not valid.</exception>
        public GenericOAuth2Provider(OAuth2Options options, Func<HttpClient>? httpClientFactory) : base(options, httpClientFactory)
        {
            _options = options;
            // The base constructor has checked that the mapping is set.
            _mapUser = options.MapUser!;
        }

        /// <inheritdoc/>
        public override string ProviderName => _options.ProviderName;

        /// <inheritdoc/>
        protected override bool RequiresClientSecret => _options.RequiresClientSecret;

        /// <inheritdoc/>
        public override bool SupportsAppClient => !_options.RequiresClientSecret;

        /// <inheritdoc/>
        /// <remarks>Without scopes, the request leaves <c>scope</c> out, which RFC 6749, section 3.3, allows, rather than sending it empty.</remarks>
        protected override Dictionary<string, string> GetAuthorizationParameters(string state, string redirectUri, string? codeChallenge)
        {
            var parameters = base.GetAuthorizationParameters(state, redirectUri, codeChallenge);
            if (Options.Scopes.Length == 0)
                parameters.Remove("scope");
            return parameters;
        }

        /// <inheritdoc/>
        /// <exception cref="InvalidOperationException">The action of the options replaced the request URI or set the Host header.</exception>
        protected override void PrepareUserInfoRequest(HttpRequestMessage request)
        {
            if (_options.PrepareUserInfoRequest is not { } prepare)
                return;

            var endpoint = request.RequestUri;
            prepare(request);
            // The Host header also decides which name the certificate of the server must have.
            // The reference is compared, because Uri equality ignores some differences, such as the user information.
            if (!ReferenceEquals(request.RequestUri, endpoint) || request.Headers.Host is not null)
            {
                throw new InvalidOperationException(
                    $"{nameof(OAuth2Options.PrepareUserInfoRequest)} of {ProviderName} must not change the request URI or the Host header, because the access token would go to a server that was not checked. "
                    + $"Set {nameof(OAuth2OptionsBase.UserInfoEndpoint)} instead.");
            }
        }

        /// <inheritdoc/>
        /// <exception cref="OAuth2Exception">The mapping returned no user, or a user without an ID.</exception>
        protected override UserInfo CreateUserInfo(JsonElement user, string json, TokenResponse? token)
        {
            var userInfo = _mapUser(user);
            // An empty ID would identify different people as the same user.
            if (userInfo is null || string.IsNullOrWhiteSpace(userInfo.UserId))
                throw new OAuth2Exception($"The user information of {ProviderName} was mapped to no user, or to a user without an ID.");
            return userInfo;
        }
    }
}
