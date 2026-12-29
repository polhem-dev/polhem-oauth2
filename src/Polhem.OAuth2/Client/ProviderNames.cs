namespace Polhem.OAuth2
{
    /// <summary>
    /// Checks the provider name that an application chooses for <see cref="OAuth2Options"/> and <see cref="OidcOAuth2Options"/>.
    /// </summary>
    internal static class ProviderNames
    {
        // The provider names of the dedicated providers. Constructor_NameOfEachDedicatedProvider_ThrowsArgumentException in
        // OidcOAuth2ProviderTests creates options of every other options type of the library and checks that its name is refused.
        private static readonly string[] s_dedicatedProviderNames = { "Google", "Facebook", "LINE", "Azure", "Auth0", "Okta", "GitHub", "Apple" };

        /// <summary>
        /// Checks a provider name. A user is identified by the provider name together with the user ID, so the name must be set
        /// and must not be the name of a dedicated provider, whatever its case and the white space around it.
        /// </summary>
        /// <param name="providerName">The value of the <c>ProviderName</c> property.</param>
        /// <returns>A message that describes why the name is refused, or null if it is valid.</returns>
        public static string? GetError(string? providerName)
        {
            if (providerName is null || string.IsNullOrWhiteSpace(providerName))
                return $"{nameof(OAuth2Options.ProviderName)} is required. Give each provider a name of its own, such as Keycloak or Bitbucket, because a user is identified by the provider name together with the user ID.";
            if (s_dedicatedProviderNames.Contains(providerName.Trim(), StringComparer.OrdinalIgnoreCase))
                return $"{nameof(OAuth2Options.ProviderName)} cannot be '{providerName}', the name of a provider that the library supports with options of its own. A user is identified by the provider name together with the user ID, so give this provider a name of its own.";
            return null;
        }
    }
}
