using System.Collections.Concurrent;
using System.Net.Http;
using System.Security.Cryptography;
using System.Web;
using System.Web.Security;

namespace Polhem.OAuth2.AspNet
{
    /// <summary>
    /// Registers OAuth2 clients and runs their sign-in for ASP.NET applications on System.Web.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each sign-in keeps its state, PKCE code verifier and redirect URI in a cookie of its own, protected with
    /// <see cref="MachineKey"/>, so no session state is needed and sign-ins started in several tabs do not replace each other.
    /// Every server that can receive the callback must use the same machine key.
    /// </para>
    /// <para>The cookie is marked Secure, so the sign-in must start and end on HTTPS pages. It expires after 10 minutes.</para>
    /// <para>
    /// The cookie is <c>SameSite=Lax</c>, and <c>SameSite=None</c> for a client whose provider returns with a form POST
    /// from its own site (<see cref="OAuth2Client.UsesFormPostResponse"/>), because a browser leaves a Lax cookie out of
    /// that request. System.Web writes <c>SameSite=None</c> only with the November 2019 update of .NET Framework 4.7.2 or
    /// later, and not when the <c>aspnet:SupressSameSiteNone</c> application setting, spelled that way, is true. Without the
    /// attribute, browsers that treat such a cookie as Lax leave it out of the POST, so the sign-in of such a client can fail
    /// depending on the browser. Some older browsers, such as Safari on iOS 12, treat <c>SameSite=None</c> as Strict.
    /// </para>
    /// </remarks>
    public static class OAuth2Manager
    {
        private static readonly ConcurrentDictionary<string, OAuth2Client> s_clients = new ConcurrentDictionary<string, OAuth2Client>(StringComparer.Ordinal);
        private static readonly List<ProviderIdentity> s_providers = [];
        private static readonly object s_registrationLock = new object();

        /// <summary>
        /// Registers an OAuth2 client under a name. Register every client when the application starts, for example in
        /// <c>Application_Start</c>.
        /// </summary>
        /// <param name="clientName">The name that identifies the client, such as <c>Google</c>.</param>
        /// <param name="options">The OAuth2 options. Their type selects the provider, and they are copied.</param>
        /// <param name="httpClient">
        /// The HTTP client for requests to the provider, or null to use a shared instance. The client does not dispose it.
        /// </param>
        /// <exception cref="ArgumentException">
        /// <paramref name="clientName"/> is null, empty or white space, or <paramref name="options"/> is not valid.
        /// </exception>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// A client is already registered under <paramref name="clientName"/>, or the options are <see cref="OidcOAuth2Options"/>
        /// or <see cref="OAuth2Options"/> with the provider name of a client registered before but another provider: another issuer,
        /// another token endpoint, or options of the other type.
        /// </exception>
        public static void RegisterClient(string clientName, OAuth2OptionsBase options, HttpClient? httpClient = null)
        {
            if (string.IsNullOrWhiteSpace(clientName))
                throw new ArgumentException("The client name cannot be null, empty or white space.", nameof(clientName));

            var client = new OAuth2Client(options, httpClient);
            var provider = ProviderIdentity.From(clientName, options);
            // The conflict check and the registration happen together, so that two calls at once cannot both pass the check.
            lock (s_registrationLock)
            {
                if (provider is not null && s_providers.Select(provider.GetConflictError).FirstOrDefault(error => error is not null) is { } conflict)
                    throw new InvalidOperationException(conflict);
                if (!s_clients.TryAdd(clientName, client))
                    throw new InvalidOperationException($"An OAuth2 client is already registered under the name '{clientName}'.");
                if (provider is not null)
                    s_providers.Add(provider);
            }
        }

        /// <summary>
        /// Gets the client registered under a name, for example to refresh tokens.
        /// </summary>
        /// <param name="clientName">The name that identifies the client.</param>
        /// <returns>The client, or null if no client is registered under that name.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="clientName"/> is null.</exception>
        public static OAuth2Client? GetClient(string clientName)
        {
            if (clientName is null)
                throw new ArgumentNullException(nameof(clientName));

            return s_clients.TryGetValue(clientName, out var client) ? client : null;
        }

        /// <summary>
        /// Starts a sign-in in the current request: keeps its pending values in a cookie on the response, and returns the
        /// authorization URL.
        /// </summary>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <returns>The URL to redirect the user to.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// There is no current HTTP context, or no client is registered under <paramref name="clientName"/>.
        /// </exception>
        public static string CreateAuthorizationUrl(string clientName)
        {
            return CreateAuthorizationUrl(GetCurrentContext(), clientName);
        }

        /// <summary>
        /// Starts a sign-in: keeps its pending values in a cookie on the response, and returns the authorization URL.
        /// </summary>
        /// <param name="context">The HTTP context of the request that starts the sign-in.</param>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <returns>The URL to redirect the user to.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">No client is registered under <paramref name="clientName"/>.</exception>
        public static string CreateAuthorizationUrl(HttpContextBase context, string clientName)
        {
            if (context is null)
                throw new ArgumentNullException(nameof(context));

            var client = GetClient(clientName)
                ?? throw new InvalidOperationException($"No OAuth2 client is registered under the name '{clientName}'.");

            var request = client.CreateAuthorizationRequest();
            byte[] payload = PendingAuthorizationCookie.Serialize(clientName, request.Pending, DateTimeOffset.UtcNow);
            string value = HttpServerUtility.UrlTokenEncode(MachineKey.Protect(payload, PendingAuthorizationCookie.ProtectionPurpose));
            string cookieName = PendingAuthorizationCookie.NamePrefix + request.Pending.State;
            context.Response.Cookies.Add(CreateCookie(cookieName, value, DateTime.UtcNow.Add(PendingAuthorizationCookie.Lifetime), client.UsesFormPostResponse));
            return request.Url;
        }

        /// <summary>
        /// Starts a sign-in in the current request and redirects the response to the authorization URL.
        /// </summary>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <remarks>
        /// The request is completed without ending the thread, so return from the page or action after calling this method.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// There is no current HTTP context, or no client is registered under <paramref name="clientName"/>.
        /// </exception>
        public static void RedirectToAuthorization(string clientName)
        {
            RedirectToAuthorization(GetCurrentContext(), clientName);
        }

        /// <summary>
        /// Starts a sign-in and redirects the response to the authorization URL.
        /// </summary>
        /// <param name="context">The HTTP context of the request that starts the sign-in.</param>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <remarks>
        /// The request is completed without ending the thread, so return from the page or action after calling this method.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">No client is registered under <paramref name="clientName"/>.</exception>
        public static void RedirectToAuthorization(HttpContextBase context, string clientName)
        {
            string url = CreateAuthorizationUrl(context, clientName);

            // Redirect(url) ends the response by throwing ThreadAbortException. Completing the request lets the caller return normally.
            context.Response.Redirect(url, endResponse: false);
            context.ApplicationInstance?.CompleteRequest();
        }

        /// <summary>
        /// Completes the sign-in that the current callback request belongs to. The requests to the provider cannot be canceled.
        /// </summary>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// The failures that become a failed result are described on
        /// <see cref="CompleteAuthorizationAsync(HttpContextBase, CancellationToken)"/>.
        /// </remarks>
        /// <exception cref="InvalidOperationException">
        /// There is no current HTTP context, or the sign-in names a client that is no longer registered.
        /// </exception>
        public static Task<AuthorizationResult> CompleteAuthorizationAsync()
        {
            return CompleteAuthorizationAsync(GetCurrentContext(), CancellationToken.None);
        }

        /// <summary>
        /// Completes the sign-in that the callback request belongs to: finds its cookie by the returned state, exchanges the
        /// authorization code for tokens, and retrieves the user information.
        /// </summary>
        /// <param name="context">The HTTP context of the callback request.</param>
        /// <param name="cancellationToken">Cancels the requests to the provider.</param>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// <para>
        /// In addition to the failures described on <see cref="OAuth2Client.CompleteAuthorizationAsync"/>, these become a
        /// failed result: an <see cref="OAuth2Exception"/> when the state is missing or no sign-in cookie matches it, or the
        /// sign-in started more than 10 minutes ago; and a <see cref="CryptographicException"/> when the cookie cannot be
        /// decrypted. Any other exception propagates.
        /// </para>
        /// <para>
        /// The parameters come from the query of a GET request, and from the form of a POST request, which a provider sends
        /// when <see cref="OAuth2Client.UsesFormPostResponse"/> is true, as Sign in with Apple does. Accept both methods at
        /// the callback, and leave it out of antiforgery validation: the provider's site cannot send a token, and the state
        /// protects the callback instead. The form is read without request validation.
        /// </para>
        /// <para>
        /// The response removes the sign-in cookie before the code is exchanged, so the browser cannot complete the same
        /// sign-in twice.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The sign-in names a client that is no longer registered.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public static async Task<AuthorizationResult> CompleteAuthorizationAsync(HttpContextBase context, CancellationToken cancellationToken = default)
        {
            if (context is null)
                throw new ArgumentNullException(nameof(context));

            string? state = GetCallbackValue(context.Request, "state");

            PendingSignIn signIn;
            try
            {
                signIn = TakePendingAuthorization(context, state);
            }
            catch (OAuth2Exception ex)
            {
                return AuthorizationResult.Failure(ex);
            }
            catch (CryptographicException ex)
            {
                return AuthorizationResult.Failure(ex);
            }

            var client = GetClient(signIn.ClientName)
                ?? throw new InvalidOperationException($"The sign-in was started with the OAuth2 client '{signIn.ClientName}', which is no longer registered.");

            var request = context.Request;
            var callback = new AuthorizationCallback(
                GetCallbackValue(request, "code"), state, GetCallbackValue(request, "error"), GetCallbackValue(request, "error_description"),
                GetCallbackValue(request, "user"), GetIssuer(request));

            // WARNING: The HTTP context is not used after this await, which does not resume on the request's synchronization context.
            return await client.CompleteAuthorizationAsync(callback, signIn.Pending, cancellationToken).ConfigureAwait(false);
        }

        private static HttpContextWrapper GetCurrentContext()
        {
            return HttpContext.Current is { } current
                ? new HttpContextWrapper(current)
                : throw new InvalidOperationException("There is no current HTTP context.");
        }

        private static PendingSignIn TakePendingAuthorization(HttpContextBase context, string? state)
        {
            if (string.IsNullOrEmpty(state))
                throw new OAuth2Exception("The state is missing.");

            string cookieName = PendingAuthorizationCookie.GetName(state)
                ?? throw new OAuth2Exception("The state is not valid.");
            string cookieValue = context.Request.Cookies[cookieName]?.Value
                ?? throw new OAuth2Exception("No sign-in started in this browser matches the state. It may have expired.");

            context.Response.Cookies.Add(CreateCookie(cookieName, string.Empty, DateTime.UtcNow.AddDays(-1), IsPost(context.Request)));
            var signIn = PendingAuthorizationCookie.Deserialize(Unprotect(cookieValue), DateTimeOffset.UtcNow);
            // System.Web has no back-end relay (ADR-006), so a relayed sign-in is refused rather than completed as a web sign-in.
            if (signIn.AppRedirectUri is not null)
                throw new OAuth2Exception("The sign-in was relayed to an application, which this package does not support.");
            return signIn;
        }

        // A cookie that is not a valid URL token is reported like one that fails decryption, because both mean it was altered.
        private static byte[] Unprotect(string cookieValue)
        {
            byte[]? protectedPayload;
            try
            {
                protectedPayload = HttpServerUtility.UrlTokenDecode(cookieValue);
            }
            catch (FormatException ex)
            {
                throw new CryptographicException("The sign-in cookie is not valid.", ex);
            }

            if (protectedPayload is null)
                throw new CryptographicException("The sign-in cookie is not valid.");

            return MachineKey.Unprotect(protectedPayload, PendingAuthorizationCookie.ProtectionPurpose)
                ?? throw new CryptographicException("The sign-in cookie is not valid.");
        }

        private static HttpCookie CreateCookie(string name, string value, DateTime expires, bool crossSitePost)
        {
            return new HttpCookie(name, value)
            {
                // The constructor copies the domain of <httpCookies> in web.config, and a browser rejects a __Host- cookie
                // that names a domain, which would make every sign-in fail.
                Domain = null,
                HttpOnly = true,
                Secure = true,
                // Most providers redirect back with a top-level GET request, which carries a SameSite=Lax cookie. A browser
                // leaves a Lax cookie out of the form POST from the provider's site that response_mode=form_post makes, so only
                // such a client gets SameSite=None. The state still binds the callback to this browser (ADR-005).
                SameSite = crossSitePost ? SameSiteMode.None : SameSiteMode.Lax,
                Path = "/",
                Expires = expires
            };
        }

        private static bool IsPost(HttpRequestBase request)
        {
            return string.Equals(request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase);
        }

        // A provider that returns with a form POST (response_mode=form_post) sends the parameters in the body, and any other in
        // the query of a GET request. A POST reads only its form, so a parameter cannot come from the query of a POST. The form
        // is read without request validation, because the user parameter of Sign in with Apple holds JSON and a name that the
        // user typed; the library only compares or parses these values, and never writes them into a page.
        // A repeated parameter is treated as missing: joining the values would produce a state that matches nothing.
        private static string? GetCallbackValue(HttpRequestBase request, string name)
        {
            return GetCallbackValues(request, name) is { Length: 1 } values ? values[0] : null;
        }

        // WARNING: A repeated issuer is not treated as missing, which would skip its check. No issuer equals an empty string.
        private static string? GetIssuer(HttpRequestBase request)
        {
            // System.Web keeps a parameter without an equals sign as a value of the null name.
            bool hasNoValue = GetCallbackValues(request, null)?.Contains("iss", StringComparer.OrdinalIgnoreCase) == true;
            return hasNoValue || GetCallbackValues(request, "iss") is { Length: > 1 } ? string.Empty : GetCallbackValue(request, "iss");
        }

        private static string[]? GetCallbackValues(HttpRequestBase request, string? name)
        {
            return IsPost(request) ? request.Unvalidated.Form.GetValues(name) : request.QueryString.GetValues(name);
        }
    }
}
