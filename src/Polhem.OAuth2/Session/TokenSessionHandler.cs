using System.Net;
using System.Net.Http.Headers;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Adds the access token of a <see cref="TokenSession"/> to the requests of an <see cref="HttpClient"/>, and repeats a request once with
    /// a new token when the API answers with status 401.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The access token goes only to the origins that the application lists. A request to another address throws
    /// <see cref="InvalidOperationException"/>, so use another <see cref="HttpClient"/> for it. The handler replaces an
    /// <c>Authorization</c> header that the request already has.
    /// </para>
    /// <para>
    /// A request without a body is repeated, and one whose body can be read again: <see cref="ByteArrayContent"/> and the types that derive
    /// from it, such as <see cref="StringContent"/> and <see cref="FormUrlEncodedContent"/>, on .NET also <c>JsonContent</c> and
    /// <c>ReadOnlyMemoryContent</c>, and a <see cref="MultipartContent"/> made of these. After a 401 to another request, such as one with a
    /// <see cref="StreamContent"/>, the handler refreshes the token and returns the answer, so that the application can send the request again.
    /// The answer to a request that was redirected is returned as it is, and so is one to a request that a handler below changed.
    /// In the browser .NET does not report a redirect. The request is then repeated at its own address, and the browser does not
    /// pass the token on to another origin.
    /// </para>
    /// <para>
    /// The handler returns the 401 when a new token would not help: there is no refresh token, the refused one was issued less than a
    /// minute ago, somebody has signed in since the request, or the API refuses the second one too. The user stays signed in, because
    /// only the provider's token endpoint can say that the sign-in has ended.
    /// </para>
    /// <para>
    /// The handler does not own the session, and disposing it leaves the session as it is.
    /// </para>
    /// </remarks>
    public sealed partial class TokenSessionHandler : DelegatingHandler
    {
        private readonly TokenSession _session;
        private readonly HashSet<string> _allowedOrigins = new(StringComparer.Ordinal);

        /// <summary>
        /// Initializes a new instance of the <see cref="TokenSessionHandler"/> class. Set <see cref="DelegatingHandler.InnerHandler"/> to the
        /// handler that sends the requests, unless a factory does it.
        /// </summary>
        /// <param name="session">The session whose access token is sent.</param>
        /// <param name="allowedOrigins">
        /// The origins that may receive the access token: the scheme <c>https</c>, the host and the port, such as
        /// <c>https://api.github.com</c>. A subdomain is another origin.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="allowedOrigins"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="allowedOrigins"/> is empty, or has a value that is not an absolute https URI or that has more than an origin, such
        /// as a path.
        /// </exception>
        public TokenSessionHandler(TokenSession session, IEnumerable<Uri> allowedOrigins)
        {
            ArgumentNullException.ThrowIfNull(session);
            ArgumentNullException.ThrowIfNull(allowedOrigins);

            _session = session;
            foreach (Uri origin in allowedOrigins)
            {
                // A path would look like a restriction, which the handler does not apply.
                if (origin is null || !IsHttps(origin) || origin.PathAndQuery != "/" || origin.Fragment.Length > 0 || origin.UserInfo.Length > 0)
                    throw new ArgumentException("Each allowed origin must be an absolute https URI with a host and no path, such as https://api.example.com.", nameof(allowedOrigins));
                _allowedOrigins.Add(GetOrigin(origin));
            }
            if (_allowedOrigins.Count == 0)
                throw new ArgumentException("Name at least one origin that may receive the access token.", nameof(allowedOrigins));
        }

        /// <summary>
        /// Sends a request with the access token of the session.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">Cancels the request. A refresh that has begun goes on for the next request.</param>
        /// <returns>The response.</returns>
        /// <exception cref="InvalidOperationException">The request goes to an origin that is not allowed.</exception>
        /// <exception cref="SignInRequiredException">
        /// The user has to sign in again, or somebody else has signed in while the request waited for a token.
        /// </exception>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            Uri address = GetAllowedAddress(request);
            HttpMethod method = request.Method;
            HttpContent? content = request.Content;

            StoredToken token = await _session.GetTokenForRequestAsync(cancellationToken).ConfigureAwait(false);
            HttpResponseMessage response = await SendAsync(request, token.AccessToken, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
                return response;

            // IMPORTANT: The handler that follows a redirect changes the request to the new address. The 401 can then come from a host that
            // must not see the token, and repeating the request would send it there.
            if (WasRedirected(request, address, method, content) || WasRedirected(response.RequestMessage, address, method, content))
                return response;

            StoredToken? newToken;
            try
            {
                newToken = await _session.GetTokenForRetryAsync(token, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                response.Dispose();
                throw;
            }
            if (newToken is null || !CanSendAgain(content))
                return response;

            response.Dispose();
            return await SendAsync(request, newToken.AccessToken, cancellationToken).ConfigureAwait(false);
        }

        private Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string accessToken, CancellationToken cancellationToken)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return base.SendAsync(request, cancellationToken);
        }

        private Uri GetAllowedAddress(HttpRequestMessage request)
        {
            if (request.RequestUri is not { } address || !IsHttps(address) || !_allowedOrigins.Contains(GetOrigin(address)))
            {
                throw new InvalidOperationException(
                    $"The request goes to an origin that is not one of the allowed origins of {nameof(TokenSessionHandler)}, so the access token is not sent. "
                    + "Add the origin if it belongs to the API, or use another HttpClient.");
            }
            return address;
        }

        private static bool IsHttps(Uri uri)
        {
            return uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps;
        }

        private static string GetOrigin(Uri uri)
        {
            return uri.IdnHost.ToLowerInvariant() + ":" + uri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // A redirect to the same address is one too when it turned a POST into a GET without a body.
        private static bool WasRedirected(HttpRequestMessage? request, Uri address, HttpMethod method, HttpContent? content)
        {
            return request is not null
                && (request.RequestUri?.AbsoluteUri != address.AbsoluteUri || request.Method != method || !ReferenceEquals(request.Content, content));
        }

        private static bool CanSendAgain(HttpContent? content)
        {
            return content switch
            {
                null or ByteArrayContent => true,
                MultipartContent parts => parts.All(CanSendAgain),
                _ => IsRepeatablePlatformContent(content)
            };
        }

        private static partial bool IsRepeatablePlatformContent(HttpContent content);
    }
}
