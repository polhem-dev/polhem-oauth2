namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// The values that the fake provider and the end-to-end device tests share. The device tests compile this file too.
    /// </summary>
    internal static class FakeProviderValues
    {
        /// <summary>
        /// The client that the fake provider signs in without asking.
        /// </summary>
        public const string ClientId = "fake-app";

        /// <summary>
        /// The client that the fake provider sends back with <c>access_denied</c>, as when a user declines.
        /// </summary>
        public const string DeniedClientId = "fake-app-denied";

        /// <summary>
        /// The client that the fake provider keeps on a page that never redirects, as when a user has not signed in yet. A device
        /// code of this client expires after a few seconds.
        /// </summary>
        public const string WaitingClientId = "fake-app-waiting";

        /// <summary>
        /// The client whose first polls with a device code lose the connection, get a server error, and are told to slow down.
        /// </summary>
        public const string UnstableClientId = "fake-app-unstable";

        /// <summary>
        /// The path of the page where a user enters a device code.
        /// </summary>
        public const string DevicePagePath = "/device";

        /// <summary>
        /// The name under which the relay registers its web client.
        /// </summary>
        public const string RelayClientName = "Fake";

        /// <summary>
        /// The name under which the relay registers its web client for the Sign in with Apple mode under <c>/apple</c>,
        /// which returns to the callback with a form POST.
        /// </summary>
        public const string AppleRelayClientName = "FakeApple";

        /// <summary>
        /// The name under which the relay registers its web client for the GitHub mode under <c>/github</c>, which an
        /// application signs in to only through the back end.
        /// </summary>
        public const string GitHubRelayClientName = "FakeGitHub";

        /// <summary>
        /// The path under which the fake provider answers the way Sign in with Apple does.
        /// </summary>
        public const string ApplePath = "/apple";

        /// <summary>
        /// The callback scheme that the device test application registers.
        /// </summary>
        public const string AppScheme = "dev.polhem.oauth2.devicetests";

        /// <summary>
        /// The redirect URI of a direct sign-in from the device test application.
        /// </summary>
        public const string AppRedirectUri = AppScheme + ":/oauth2redirect";

        /// <summary>
        /// The redirect URI through which the relay returns to the device test application.
        /// </summary>
        public const string RelayRedirectUri = AppScheme + ":/relay";

        /// <summary>
        /// The loopback redirect URI through which the relay returns to a desktop application, registered without a port so
        /// that any port is accepted.
        /// </summary>
        public static readonly string DesktopRelayRedirectUri = new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1") { Path = "callback" }.Uri.AbsoluteUri;

        /// <summary>
        /// The client name of the relay's web client for the OpenID Connect mode, which <c>OidcOAuth2Options</c> signs in with.
        /// </summary>
        public const string OidcRelayClientName = "FakeOidc";

        /// <summary>
        /// The path under which the fake provider is an OpenID Connect provider with a discovery document. The issuer is
        /// the origin followed by this path.
        /// </summary>
        public const string OidcPath = "/oidc";

        /// <summary>
        /// The client name of the relay's web client for the plain OAuth2 mode, which <c>OAuth2Options</c> signs in with.
        /// </summary>
        public const string OAuth2RelayClientName = "FakeOAuth2";

        /// <summary>
        /// The provider name of the plain OAuth2 mode.
        /// </summary>
        public const string OAuth2ProviderName = "Fake OAuth2";

        /// <summary>
        /// The path under which the fake provider is an OAuth2 provider without OpenID Connect.
        /// </summary>
        public const string OAuth2Path = "/oauth2";

        /// <summary>
        /// The numeric account ID under <c>/oauth2</c>.
        /// </summary>
        public const long OAuth2AccountId = 7654321;

        /// <summary>
        /// The path of the revocation endpoint that takes the parameters of LINE.
        /// </summary>
        public const string LineRevocationPath = "/line/revoke";

        /// <summary>
        /// The path under which every refresh replaces the refresh token, and under which an API needs the access token.
        /// </summary>
        public const string SessionPath = "/session";

        public const string UserId = "fake-user-1";
        public const string UserName = "Fake User";
        public const string Email = "fake.user@example.com";

        /// <summary>
        /// The numeric account ID under <c>/github</c>, where the user has no public email address.
        /// </summary>
        public const long GitHubUserId = 1234567;

        public const string GitHubLogin = "fake-user";
    }
}
