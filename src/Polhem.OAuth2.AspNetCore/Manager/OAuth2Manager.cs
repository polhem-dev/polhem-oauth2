using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Primitives;

namespace Polhem.OAuth2.AspNetCore
{
    /// <summary>
    /// Runs the OAuth2 sign-in of an ASP.NET Core application for the clients registered with
    /// <see cref="Microsoft.Extensions.DependencyInjection.OAuth2ServiceCollectionExtensions.AddOAuth2Client"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each sign-in keeps its state, PKCE code verifier and redirect URI in a cookie of its own, protected with ASP.NET Core
    /// data protection, so no session state is needed and sign-ins started in several tabs do not replace each other.
    /// Every server that can receive the callback must share the data protection key ring.
    /// </para>
    /// <para>The cookie is marked Secure, so the sign-in must start and end on HTTPS pages. It expires after 10 minutes.</para>
    /// <para>
    /// The cookie is <c>SameSite=Lax</c>, and <c>SameSite=None</c> for a client whose provider returns with a form POST
    /// from its own site (<see cref="OAuth2Client.UsesFormPostResponse"/>), because a browser leaves a Lax cookie out of
    /// that request. A cookie policy whose <c>MinimumSameSitePolicy</c> is stricter than None raises that cookie to the
    /// minimum, and the sign-in of such a client then fails because the browser does not send the cookie. Some older
    /// browsers, such as Safari on iOS 12, treat <c>SameSite=None</c> as Strict, so the sign-in of such a client fails there.
    /// </para>
    /// <para>
    /// With <see cref="Microsoft.Extensions.DependencyInjection.OAuth2ServiceCollectionExtensions.AddOAuth2AppRelay(Microsoft.Extensions.DependencyInjection.IServiceCollection, Action{OAuth2AppRelayOptions})"/>, the
    /// same clients also sign in mobile and desktop applications through the back-end relay of ADR-006:
    /// <see cref="RedirectToAppAuthorization"/>, <see cref="RedirectToAppAsync"/> and <see cref="RedeemAppCodeAsync"/>.
    /// </para>
    /// <para>
    /// The clients of an <see cref="IOAuth2ClientSource"/> sign in with the members whose names end in <c>Async</c>, because the
    /// source is asked for their options in each request. The other members that start a sign-in know the registered clients only.
    /// </para>
    /// <para>
    /// The public members are virtual, so a controller that depends on the manager can be tested with a class derived through
    /// the protected constructor.
    /// </para>
    /// </remarks>
    public partial class OAuth2Manager
    {
        private readonly Dictionary<string, OAuth2ClientRegistration> _registrations;
        private readonly OAuth2ClientSourceResolver? _source;
        private readonly IDataProtector _protector;
        private readonly IDataProtector _relayProtector;
        private readonly AppRelaySettings? _relay;
        private readonly IDistributedCache? _relayCache;
        private readonly TimeProvider _timeProvider;

        /// <summary>
        /// Initializes a manager with no clients and no relay, as the base of a test double that overrides the members a test
        /// needs. <see cref="Microsoft.Extensions.DependencyInjection.OAuth2ServiceCollectionExtensions.AddOAuth2Client"/>
        /// creates the manager that an application uses.
        /// </summary>
        /// <remarks>
        /// A member that the double does not override behaves as it does in such a manager: <see cref="GetClient"/> returns
        /// null, a sign-in cannot start because no client is registered, and the relay members report that the relay is not
        /// registered.
        /// </remarks>
        protected OAuth2Manager()
            : this([], new EphemeralDataProtectionProvider())
        {
        }

        internal OAuth2Manager(
            IEnumerable<OAuth2ClientRegistration> registrations,
            IDataProtectionProvider dataProtectionProvider,
            AppRelaySettings? relay = null,
            IDistributedCache? relayCache = null,
            TimeProvider? timeProvider = null,
            OAuth2ClientSourceResolver? source = null)
        {
            _registrations = registrations.ToDictionary(registration => registration.Name, StringComparer.Ordinal);
            _source = source;
            _protector = dataProtectionProvider.CreateProtector(PendingAuthorizationCookie.ProtectionPurpose);
            _relayProtector = dataProtectionProvider.CreateProtector(RelayProtectionPurpose);
            _relay = relay;
            _relayCache = relayCache;
            _timeProvider = timeProvider ?? TimeProvider.System;
        }

        /// <summary>
        /// Gets the client registered under a name, for example to refresh tokens. It does not ask an
        /// <see cref="IOAuth2ClientSource"/>; <see cref="GetClientAsync"/> does.
        /// </summary>
        /// <param name="clientName">The name that identifies the client.</param>
        /// <returns>The client, or null if no client is registered under that name.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="clientName"/> is null.</exception>
        public virtual OAuth2Client? GetClient(string clientName)
        {
            ArgumentNullException.ThrowIfNull(clientName);

            return _registrations.TryGetValue(clientName, out var registration) ? registration.Client : null;
        }

        /// <summary>
        /// Gets the client registered under a name, or else the client that the <see cref="IOAuth2ClientSource"/> supplies under
        /// it, for example to refresh tokens.
        /// </summary>
        /// <param name="clientName">The name that identifies the client.</param>
        /// <param name="cancellationToken">Cancels the lookup.</param>
        /// <returns>
        /// The client, or null if there is none under that name. A client of the source has the options that the source returned
        /// now, so ask again for each request instead of keeping it.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The name can stand for another provider than before. A token that the application kept must go only to the provider that
        /// issued it, so keep the issuer or the token endpoint with the token, and compare it with the current settings before
        /// <see cref="OAuth2Client.RefreshTokenAsync"/> or <see cref="OAuth2Client.RevokeTokenAsync"/>. Only a sign-in in progress is
        /// checked by the library.
        /// </para>
        /// <para>
        /// The members that start or complete a sign-in do not call this method, so a test double overrides them as well.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// The source returned options that are not valid, or that have the provider name of a registered client of another provider.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public virtual async Task<OAuth2Client?> GetClientAsync(string clientName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(clientName);

            return (await ResolveClientAsync(clientName, cancellationToken).ConfigureAwait(false))?.Client;
        }

        /// <summary>
        /// Starts a sign-in: keeps its pending values in a cookie on the response, and returns the authorization URL.
        /// </summary>
        /// <param name="context">The HTTP context of the request that starts the sign-in.</param>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <returns>The URL to redirect the user to.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">No client is registered under <paramref name="clientName"/>.</exception>
        public virtual string CreateAuthorizationUrl(HttpContext context, string clientName)
        {
            return StartSignIn(context, clientName, appRedirectUri: null, appCodeChallenge: null);
        }

        /// <summary>
        /// Starts a sign-in and redirects the response to the authorization URL.
        /// </summary>
        /// <param name="context">The HTTP context of the request that starts the sign-in.</param>
        /// <param name="clientName">The name the client is registered under.</param>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">No client is registered under <paramref name="clientName"/>.</exception>
        public virtual void RedirectToAuthorization(HttpContext context, string clientName)
        {
            string url = CreateAuthorizationUrl(context, clientName);
            context.Response.Redirect(url);
        }

        /// <summary>
        /// Starts a sign-in as <see cref="CreateAuthorizationUrl"/> does, also with a client of the <see cref="IOAuth2ClientSource"/>.
        /// </summary>
        /// <param name="context">The HTTP context of the request that starts the sign-in.</param>
        /// <param name="clientName">The name of the client.</param>
        /// <param name="cancellationToken">Cancels the lookup of the client, which is also canceled when the request is aborted.</param>
        /// <returns>The URL to redirect the user to.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// There is no client under <paramref name="clientName"/>, or the source returned options for it that cannot be used, as
        /// <see cref="GetClientAsync"/> describes. Look the client up with <see cref="GetClientAsync"/> first when the name comes
        /// from the request.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, or the request was aborted.</exception>
        public virtual Task<string> CreateAuthorizationUrlAsync(HttpContext context, string clientName, CancellationToken cancellationToken = default)
        {
            return StartSignInAsync(context, clientName, appRedirectUri: null, appCodeChallenge: null, cancellationToken);
        }

        /// <summary>
        /// Starts a sign-in as <see cref="CreateAuthorizationUrlAsync"/> does, and redirects the response to the authorization URL.
        /// </summary>
        /// <param name="context">The HTTP context of the request that starts the sign-in.</param>
        /// <param name="clientName">The name of the client.</param>
        /// <param name="cancellationToken">Cancels the lookup of the client, which is also canceled when the request is aborted.</param>
        /// <returns>A task that completes when the response is set.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="clientName"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// There is no client under <paramref name="clientName"/>, or the source returned options for it that cannot be used, as
        /// <see cref="GetClientAsync"/> describes.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, or the request was aborted.</exception>
        public virtual async Task RedirectToAuthorizationAsync(HttpContext context, string clientName, CancellationToken cancellationToken = default)
        {
            string url = await CreateAuthorizationUrlAsync(context, clientName, cancellationToken).ConfigureAwait(false);
            context.Response.Redirect(url);
        }

        /// <summary>
        /// Completes the sign-in that the callback request belongs to: finds its cookie by the returned state, exchanges the
        /// authorization code for tokens, and retrieves the user information.
        /// </summary>
        /// <param name="context">The HTTP context of the callback request.</param>
        /// <param name="cancellationToken">
        /// Cancels the requests to the provider. They are also canceled when the callback request is aborted.
        /// </param>
        /// <returns>A successful result with the tokens and user information, or a failed result that carries the exception.</returns>
        /// <remarks>
        /// <para>
        /// In addition to the failures described on <see cref="OAuth2Client.CompleteAuthorizationAsync"/>, these become a
        /// failed result: an <see cref="OAuth2Exception"/> when the state is missing or no sign-in cookie matches it, or the
        /// sign-in started more than 10 minutes ago, or the form of a POST callback exceeds the form limits or cannot be read,
        /// for example because the body exceeds the request size limit or ends early; and a
        /// <see cref="CryptographicException"/> when the cookie cannot be decrypted. Any other exception propagates.
        /// </para>
        /// <para>
        /// The result also fails with an <see cref="OAuth2Exception"/>, before the code is sent anywhere, when the client has
        /// another provider, client ID, endpoint or issuer than when the sign-in started, or when the
        /// <see cref="IOAuth2ClientSource"/> no longer has it, returns options that cannot be used, or throws an
        /// <see cref="OAuth2Exception"/>. The user starts again. A new client secret does not end a sign-in.
        /// </para>
        /// <para>
        /// Any other exception of the source propagates, for example when its database cannot be reached. For a relayed sign-in,
        /// catch it and pass <see cref="AuthorizationResult.Failure(Exception)"/> to <see cref="RedirectToAppAsync"/>, so that the
        /// application does not wait for a redirect that never comes.
        /// </para>
        /// <para>
        /// The parameters come from the query of a GET request, and from the form of a POST request, which a provider sends
        /// when <see cref="OAuth2Client.UsesFormPostResponse"/> is true, as Sign in with Apple does. Map the callback endpoint
        /// for both methods, and leave it out of antiforgery validation: the provider's site cannot send a token, and the
        /// state protects the callback instead. Only a body of type <c>application/x-www-form-urlencoded</c> in UTF-8 is read;
        /// any other POST has no parameters, so its sign-in fails because the state is missing.
        /// </para>
        /// <para>
        /// The response removes the sign-in cookie before the code is exchanged, so the browser cannot complete the same
        /// sign-in twice.
        /// </para>
        /// <para>
        /// A relayed sign-in completes the same way. Call <see cref="RedirectToAppAsync"/> with the result afterwards to
        /// return it to the application.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
        /// <exception cref="InvalidOperationException">
        /// The sign-in names a client that is no longer registered, and there is no <see cref="IOAuth2ClientSource"/>.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, or the request was aborted.</exception>
        public virtual async Task<AuthorizationResult> CompleteAuthorizationAsync(HttpContext context, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(context);

            // A relayed sign-in that an earlier call in this request left behind must not be returned for this one.
            context.Items.Remove(s_appSignInKey);

            using (var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, context.RequestAborted))
            {
                Func<string, StringValues> getValues;
                try
                {
                    getValues = await ReadCallbackParametersAsync(context.Request, requestCancellation.Token).ConfigureAwait(false);
                }
                catch (InvalidDataException ex)
                {
                    return AuthorizationResult.Failure(new OAuth2Exception("The form of the callback cannot be read.", ex));
                }
                catch (IOException ex) when (!requestCancellation.IsCancellationRequested)
                {
                    // A body over the request size limit, or one cut short, is what the sender posted, as a form over the
                    // form limits is. Kestrel reports both with BadHttpRequestException, an IOException.
                    return AuthorizationResult.Failure(new OAuth2Exception("The form of the callback cannot be read.", ex));
                }
                catch (IOException ex)
                {
                    // The request was aborted while its body was read, which ADR-003 reports as a cancellation.
                    throw new OperationCanceledException("The callback request was aborted.", ex, requestCancellation.Token);
                }

                string? state = GetSingleValue(getValues("state"));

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

                // Kept before the client is looked up, so that an application whose source throws can still return the failure to
                // the mobile or desktop application that waits for it.
                string clientName = signIn.ClientName;
                if (signIn.AppRedirectUri is { } appRedirectUri && signIn.AppCodeChallenge is { } appCodeChallenge)
                    context.Items[s_appSignInKey] = new AppSignIn(clientName, appRedirectUri, appCodeChallenge);

                OAuth2Client client;
                try
                {
                    client = await ResolveCallbackClientAsync(clientName, signIn.SettingsFingerprint, requestCancellation.Token).ConfigureAwait(false);
                }
                catch (OAuth2Exception ex)
                {
                    return AuthorizationResult.Failure(ex);
                }

                var callback = new AuthorizationCallback(
                    GetSingleValue(getValues("code")), state, GetSingleValue(getValues("error")),
                    GetSingleValue(getValues("error_description")), GetSingleValue(getValues("user")), GetIssuer(getValues("iss")));

                return await client.CompleteAuthorizationAsync(callback, signIn.Pending, requestCancellation.Token).ConfigureAwait(false);
            }
        }

        // A provider that returns with a form POST (response_mode=form_post) sends the parameters in the body, and any other in
        // the query of a GET request. A POST reads only its form, so a parameter cannot come from the query of a POST.
        private static async Task<Func<string, StringValues>> ReadCallbackParametersAsync(HttpRequest request, CancellationToken cancellationToken)
        {
            if (!HttpMethods.IsPost(request.Method))
            {
                var query = request.Query;
                return name => query[name];
            }

            // A provider posts application/x-www-form-urlencoded in UTF-8. Any other body is not read, so that a request from
            // anyone cannot make the server buffer a multipart upload or fail on a charset it does not support.
            if (!IsUtf8FormContent(request.ContentType))
                return _ => StringValues.Empty;

            var form = await request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
            return name => form[name];
        }

        private string StartSignIn(HttpContext context, string clientName, string? appRedirectUri, string? appCodeChallenge)
        {
            ArgumentNullException.ThrowIfNull(context);

            var registered = FindRegisteredClient(clientName)
                ?? throw new InvalidOperationException(
                    $"No OAuth2 client is registered under the name '{clientName}'."
                    + (_source is null ? string.Empty : " A client of the client source signs in with the method whose name ends in Async."));
            return StartSignIn(context, clientName, registered, appRedirectUri, appCodeChallenge);
        }

        private async Task<string> StartSignInAsync(
            HttpContext context, string clientName, string? appRedirectUri, string? appCodeChallenge, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(clientName);

            using (var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, context.RequestAborted))
            {
                var client = await ResolveClientAsync(clientName, requestCancellation.Token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException($"There is no OAuth2 client under the name '{clientName}'.");
                return StartSignIn(context, clientName, client, appRedirectUri, appCodeChallenge);
            }
        }

        // `GetClient` is called rather than the registrations read, because a test double may override it.
        private ResolvedClient? FindRegisteredClient(string clientName)
        {
            if (GetClient(clientName) is not { } client)
                return null;
            string? settingsFingerprint = _registrations.TryGetValue(clientName, out var registration) && ReferenceEquals(registration.Client, client)
                ? registration.SettingsFingerprint
                : null;
            return new ResolvedClient(client, settingsFingerprint, isFromSource: false);
        }

        private async Task<ResolvedClient?> ResolveClientAsync(string clientName, CancellationToken cancellationToken)
        {
            return FindRegisteredClient(clientName)
                ?? (_source is null ? null : await _source.FindAsync(clientName, cancellationToken).ConfigureAwait(false));
        }

        // With a source, an administrator can remove, change or break a client at any time, so those are expected failures. The code
        // must not reach the token endpoint of a provider that did not issue it.
        private async Task<OAuth2Client> ResolveCallbackClientAsync(string clientName, string? startedWith, CancellationToken cancellationToken)
        {
            var resolved = FindRegisteredClient(clientName);
            if (resolved is null)
            {
                if (_source is null)
                    throw new InvalidOperationException($"The sign-in was started with the OAuth2 client '{clientName}', which is no longer registered.");

                var options = await _source.GetOptionsAsync(clientName, cancellationToken).ConfigureAwait(false)
                    ?? throw new OAuth2Exception($"The OAuth2 client '{clientName}' was removed after the sign-in started.");
                try
                {
                    resolved = _source.CreateClient(clientName, options);
                }
                catch (InvalidOperationException ex)
                {
                    throw new OAuth2Exception($"The settings of the OAuth2 client '{clientName}' cannot be used any more.", ex);
                }
            }
            if (!resolved.CanComplete(startedWith))
                throw new OAuth2Exception($"The settings of the OAuth2 client '{clientName}' changed after the sign-in started. Start it again.");
            return resolved.Client;
        }

        private string StartSignIn(HttpContext context, string clientName, ResolvedClient resolved, string? appRedirectUri, string? appCodeChallenge)
        {
            var client = resolved.Client;
            var request = client.CreateAuthorizationRequest();
            DateTimeOffset now = _timeProvider.GetUtcNow();
            byte[] payload = appRedirectUri is not null && appCodeChallenge is not null
                ? PendingAuthorizationCookie.SerializeRelayed(clientName, request.Pending, now, appRedirectUri, appCodeChallenge, resolved.SettingsFingerprint)
                : PendingAuthorizationCookie.Serialize(clientName, request.Pending, now, resolved.SettingsFingerprint);
            string cookieName = PendingAuthorizationCookie.NamePrefix + request.Pending.State;
            var cookieOptions = CreateCookieOptions(PendingAuthorizationCookie.Lifetime, crossSitePost: client.UsesFormPostResponse);
            context.Response.Cookies.Append(cookieName, WebEncoders.Base64UrlEncode(_protector.Protect(payload)), cookieOptions);
            return request.Url;
        }

        private PendingSignIn TakePendingAuthorization(HttpContext context, string? state)
        {
            if (string.IsNullOrEmpty(state))
                throw new OAuth2Exception("The state is missing.");

            string cookieName = PendingAuthorizationCookie.GetName(state)
                ?? throw new OAuth2Exception("The state is not valid.");
            string cookieValue = context.Request.Cookies[cookieName]
                ?? throw new OAuth2Exception("No sign-in started in this browser matches the state. It may have expired.");

            context.Response.Cookies.Delete(cookieName, CreateCookieOptions(maxAge: null, crossSitePost: HttpMethods.IsPost(context.Request.Method)));
            return PendingAuthorizationCookie.Deserialize(Unprotect(cookieValue), _timeProvider.GetUtcNow());
        }

        // A cookie that is not valid base64url is reported like one that fails decryption, because both mean it was altered.
        private byte[] Unprotect(string cookieValue)
        {
            byte[] protectedPayload;
            try
            {
                protectedPayload = WebEncoders.Base64UrlDecode(cookieValue);
            }
            catch (FormatException ex)
            {
                throw new CryptographicException("The sign-in cookie is not valid.", ex);
            }
            return _protector.Unprotect(protectedPayload);
        }

        private static CookieOptions CreateCookieOptions(TimeSpan? maxAge, bool crossSitePost)
        {
            return new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                // Most providers redirect back with a top-level GET request, which carries a SameSite=Lax cookie. A browser
                // leaves a Lax cookie out of the form POST from the provider's site that response_mode=form_post makes, so only
                // such a client gets SameSite=None. The state still binds the callback to this browser (ADR-005).
                SameSite = crossSitePost ? SameSiteMode.None : SameSiteMode.Lax,
                Path = "/",
                MaxAge = maxAge,
                // Without this, a cookie consent policy would drop the cookie and every sign-in would fail.
                IsEssential = true
            };
        }

        private static bool IsUtf8FormContent(string? contentType)
        {
            return Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var mediaType)
                && string.Equals(mediaType.MediaType.Value, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
                && (!mediaType.Charset.HasValue
                    || Microsoft.Net.Http.Headers.HeaderUtilities.RemoveQuotes(mediaType.Charset).Equals("utf-8", StringComparison.OrdinalIgnoreCase));
        }

        // A repeated parameter is treated as missing: joining the values would produce a state that matches nothing.
        private static string? GetSingleValue(StringValues values)
        {
            return values.Count == 1 ? values[0] : null;
        }

        // WARNING: A repeated issuer is not treated as missing, which would skip its check. No issuer equals an empty string.
        private static string? GetIssuer(StringValues values)
        {
            return values.Count > 1 ? string.Empty : GetSingleValue(values);
        }
    }
}
