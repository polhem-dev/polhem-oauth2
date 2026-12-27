namespace Polhem.OAuth2
{
    /// <summary>
    /// The provider of a client whose options let the application choose the provider name, <see cref="OidcOAuth2Options"/> or
    /// <see cref="OAuth2Options"/>, which a web package compares with the clients registered before it.
    /// </summary>
    /// <remarks>
    /// A user is identified by the provider name together with the user ID, so two providers that share a name share their
    /// users' identities. Both web packages compile this file and refuse such a pair when it is registered.
    /// The issuer stands for an OpenID Connect provider, or the token endpoint when the options name no issuer, so two clients of
    /// the same provider, one with its issuer and one without, are refused as well; set the issuer on both. The token endpoint
    /// stands for an OAuth2 provider.
    /// </remarks>
    internal sealed class ProviderIdentity
    {
        private readonly bool _openIdConnect;
        private readonly string _provider;

        private ProviderIdentity(string clientName, string providerName, bool openIdConnect, string provider)
        {
            ClientName = clientName;
            ProviderName = providerName;
            _openIdConnect = openIdConnect;
            _provider = provider;
        }

        /// <summary>
        /// Gets the name the client is registered under.
        /// </summary>
        public string ClientName { get; }

        /// <summary>
        /// Gets the provider name of the client.
        /// </summary>
        public string ProviderName { get; }

        /// <summary>
        /// Reads the identity of the provider from the options of a client.
        /// </summary>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <param name="options">The options of the client.</param>
        /// <returns>The identity, or null for a dedicated provider, whose name no other options can use.</returns>
        public static ProviderIdentity? From(string clientName, OAuth2OptionsBase options)
        {
            return options switch
            {
                OidcOAuth2Options oidc => new ProviderIdentity(
                    clientName, oidc.ProviderName, openIdConnect: true, string.IsNullOrEmpty(oidc.Issuer) ? oidc.TokenEndpoint : oidc.Issuer),
                OAuth2Options oauth2 => new ProviderIdentity(clientName, oauth2.ProviderName, openIdConnect: false, oauth2.TokenEndpoint),
                _ => null
            };
        }

        /// <summary>
        /// Returns the error to report when this client has the provider name of another client but another provider.
        /// </summary>
        /// <param name="other">A client registered before this one.</param>
        /// <returns>The error, or null when the two clients do not conflict.</returns>
        public string? GetConflictError(ProviderIdentity other)
        {
            // The names are compared ignoring case and the white space around them, as a database that stores them may do.
            if (!string.Equals(ProviderName.Trim(), other.ProviderName.Trim(), StringComparison.OrdinalIgnoreCase) || IsSameProvider(other))
                return null;
            return $"The OAuth2 clients '{other.ClientName}' and '{ClientName}' sign in with different providers under the "
                + $"same provider name '{ProviderName}'. A user is identified by the provider name together with the user ID, so give "
                + $"each provider a {nameof(OAuth2Options.ProviderName)} of its own.";
        }

        // One provider reached with both kinds of options still conflicts, because the subject of an ID token and the user ID
        // that an application maps need not be the same value. A trailing slash does not count, as discovery does not count it
        // in an issuer.
        private bool IsSameProvider(ProviderIdentity other)
        {
            return _openIdConnect == other._openIdConnect
                && string.Equals(_provider.TrimEnd('/'), other._provider.TrimEnd('/'), StringComparison.Ordinal);
        }
    }
}
