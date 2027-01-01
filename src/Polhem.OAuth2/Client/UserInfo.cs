using System.Text.Json.Serialization;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The user information returned by a provider.
    /// </summary>
    /// <remarks>
    /// Identify a user by <see cref="UserId"/> together with the provider name, not by <see cref="Email"/>: an email address
    /// can change.
    /// </remarks>
    public sealed class UserInfo
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="UserInfo"/> class.
        /// </summary>
        /// <param name="userId">The user identifier issued by the provider, or null if the response does not include one.</param>
        /// <param name="userName">The user's display name, or null if the response does not include one.</param>
        /// <param name="email">The user's email address, or null if the response does not include one.</param>
        /// <param name="rawJson">The raw JSON returned by the user information endpoint.</param>
        /// <exception cref="ArgumentNullException"><paramref name="rawJson"/> is null.</exception>
        public UserInfo(string? userId, string? userName, string? email, string rawJson)
            : this(userId, userName, email, rawJson, issuer: null, idTokenClaimsJson: null)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="UserInfo"/> class with the values of a checked ID token.
        /// </summary>
        /// <param name="userId">The user identifier issued by the provider, or null if the response does not include one.</param>
        /// <param name="userName">The user's display name, or null if the response does not include one.</param>
        /// <param name="email">The user's email address, or null if the response does not include one.</param>
        /// <param name="rawJson">The raw JSON returned by the user information endpoint.</param>
        /// <param name="issuer">The issuer of the ID token, or null if it was not checked.</param>
        /// <param name="idTokenClaimsJson">The payload of the ID token, or null if none was checked.</param>
        /// <exception cref="ArgumentNullException"><paramref name="rawJson"/> is null.</exception>
        // With two public constructors, System.Text.Json reads a user back only when one of them is marked.
        [JsonConstructor]
        public UserInfo(string? userId, string? userName, string? email, string rawJson, string? issuer, string? idTokenClaimsJson)
        {
            UserId = userId;
            UserName = userName;
            Email = email;
            RawJson = rawJson ?? throw new ArgumentNullException(nameof(rawJson));
            Issuer = issuer;
            IdTokenClaimsJson = idTokenClaimsJson;
        }

        /// <summary>
        /// Gets the user identifier issued by the provider, or null if the response does not include one. A sign-in with
        /// <see cref="OAuth2Options"/> fails instead of returning a user without one.
        /// </summary>
        public string? UserId { get; }

        /// <summary>
        /// Gets the user's display name, or null if the response does not include one: the name the provider returns, or
        /// the given and family names joined when it returns those but no name. Auth0 falls back to the nickname and Okta
        /// to the preferred user name after that, and <see cref="OidcOAuth2Options"/> to the preferred user name and then
        /// the nickname. GitHub falls back to the login, and Sign in with Apple takes the name from
        /// <see cref="AuthorizationCallback.UserJson"/>, which Apple sends only the first time the user authorizes the
        /// application.
        /// </summary>
        public string? UserName { get; }

        /// <summary>
        /// Gets the user's email address, or null if the response does not include one.
        /// </summary>
        /// <remarks>
        /// An OpenID Connect provider leaves the address out when its <c>email_verified</c> claim is false, and GitHub
        /// returns only a public or verified primary address. Other providers do not say whether the address is verified, so
        /// identify a user by <see cref="UserId"/> rather than by this address.
        /// </remarks>
        public string? Email { get; }

        /// <summary>
        /// Gets the raw JSON returned by the user information endpoint, or the payload of the ID token when the user is
        /// read from it, as by Sign in with Apple and by <see cref="OidcOAuth2Options"/> without a user information endpoint.
        /// </summary>
        /// <remarks>
        /// For GitHub it is the response of <c>/user</c>, which does not contain an address read from <c>/user/emails</c>.
        /// </remarks>
        public string RawJson { get; }

        /// <summary>
        /// Gets the issuer of the ID token of the sign-in, such as <c>https://idp.example.com/realms/demo</c>, or null when no
        /// issuer was checked.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The library sets it only when the ID token was issued to the client, its <c>iss</c> claim is the issuer that the
        /// options expect, and its subject is <see cref="UserId"/>. The issuer together with <see cref="UserId"/> then
        /// identifies the user, whatever name the client or the provider has in the application. An application that relies
        /// on it refuses a user without one, and sets <see cref="OidcOAuth2Options.RequireIdToken"/>.
        /// </para>
        /// <para>
        /// It is null without an ID token, for a provider that has none, and for <see cref="AzureOAuth2Options"/>,
        /// <see cref="OktaOAuth2Options"/> and <see cref="OidcOAuth2Options"/> without an issuer, whose ID token is checked
        /// without its issuer. Google writes its issuer in two ways, which are both returned as <c>https://accounts.google.com</c>.
        /// With <see cref="OAuth2Options"/> it is what the mapping function of the application sets.
        /// </para>
        /// <para>
        /// The ID token is trusted because it came over TLS from the token endpoint of the options; its signature is not checked. So
        /// whoever can set <see cref="OAuth2OptionsBase.TokenEndpoint"/> and the issuer of the options can sign in as any user of that
        /// issuer. Take both from the discovery document, with <see cref="OidcOAuth2Options.FromDiscoveryAsync"/>, when they are
        /// settings, and let only administrators who are trusted with every account change them.
        /// </para>
        /// </remarks>
        public string? Issuer { get; }

        /// <summary>
        /// Gets the payload of the ID token of the sign-in as JSON, or null when the library did not check an ID token for an
        /// OpenID Connect provider.
        /// </summary>
        /// <remarks>
        /// The ID token was issued to the client and names <see cref="UserId"/> as its subject. Its issuer was checked only
        /// when <see cref="Issuer"/> is not null. The library has not checked the meaning of any other claim, such as
        /// <c>tid</c> of Microsoft Entra ID or <c>email_verified</c>.
        /// </remarks>
        public string? IdTokenClaimsJson { get; }
    }
}
