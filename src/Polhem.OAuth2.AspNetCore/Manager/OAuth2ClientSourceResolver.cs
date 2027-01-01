namespace Polhem.OAuth2.AspNetCore
{
    /// <summary>
    /// Creates the clients of an <see cref="IOAuth2ClientSource"/>.
    /// </summary>
    internal sealed class OAuth2ClientSourceResolver
    {
        private readonly IOAuth2ClientSource _source;
        private readonly Func<HttpClient>? _httpClientFactory;
        private readonly List<ProviderIdentity> _registeredProviders;

        /// <summary>
        /// Initializes a new instance of the <see cref="OAuth2ClientSourceResolver"/> class.
        /// </summary>
        /// <param name="source">The source.</param>
        /// <param name="httpClientFactory">Returns the HTTP client for a request to a provider, or null to use a shared instance.</param>
        /// <param name="registrations">The registered clients, whose provider names the source cannot use for other providers.</param>
        public OAuth2ClientSourceResolver(
            IOAuth2ClientSource source, Func<HttpClient>? httpClientFactory, IEnumerable<OAuth2ClientRegistration> registrations)
        {
            _source = source;
            _httpClientFactory = httpClientFactory;
            _registeredProviders = registrations.Select(registration => registration.Provider).OfType<ProviderIdentity>().ToList();
        }

        /// <summary>
        /// Asks the source for a client, and creates it.
        /// </summary>
        /// <param name="clientName">The name that identifies the client.</param>
        /// <param name="cancellationToken">Cancels the lookup.</param>
        /// <returns>The client, or null when the source has none under that name.</returns>
        /// <exception cref="InvalidOperationException">The options are not valid, or have the provider name of a registered client of another provider.</exception>
        public async Task<ResolvedClient?> FindAsync(string clientName, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(clientName))
                return null;
            if (await _source.GetOptionsAsync(clientName, cancellationToken).ConfigureAwait(false) is not { } options)
                return null;

            OAuth2Client client;
            try
            {
                client = _httpClientFactory is null ? new OAuth2Client(options) : OAuth2Client.Create(options, _httpClientFactory);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidOperationException($"The options that the client source returned for '{clientName}' are not valid.", ex);
            }

            if (ProviderIdentity.From(clientName, options) is { } identity)
            {
                foreach (var registered in _registeredProviders)
                {
                    if (identity.GetConflictError(registered) is { } error)
                        throw new InvalidOperationException(error);
                }
            }
            return new ResolvedClient(client, ClientSettingsFingerprint.Compute(options), isFromSource: true);
        }
    }
}
