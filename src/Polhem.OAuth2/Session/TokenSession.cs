using System.Runtime.ExceptionServices;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Keeps one user signed in to one provider: an application hands over the tokens of a sign-in once, and then only asks for an
    /// access token that works. The session refreshes the tokens when needed, keeps them in the <see cref="ITokenStore"/> of the
    /// application, and says when the user has to sign in again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is made for desktop, mobile, console and browser applications, whose tokens belong to one user. It does not fit a server,
    /// which needs a session for each user and a lock across its machines. Use one session for each user, provider and client.
    /// </para>
    /// <para>
    /// The session never opens a sign-in. When only a new one helps, it throws <see cref="SignInRequiredException"/>, and the application
    /// decides when to ask the user. It also refreshes only when somebody asks for a token, not in the background.
    /// </para>
    /// <para>
    /// Any number of callers can use a session at the same time. They share one refresh. A caller that cancels stops waiting, but the
    /// refresh goes on and its result is kept, because many providers invalidate the old refresh token as soon as they issue a new one.
    /// The time limit of a refresh is the <see cref="HttpClient.Timeout"/> of the client, so keep it finite.
    /// </para>
    /// <para>
    /// WARNING: When several processes share a store, the session reads it again before each refresh and after the provider refused the
    /// refresh token. That makes a conflict rare but does not rule it out. Two processes that refresh at the same moment can end the
    /// sign-in at a provider that issues a new refresh token each time. Let each process sign in by itself, or put a lock of your own
    /// around the refresh function.
    /// </para>
    /// </remarks>
    public sealed partial class TokenSession
    {
        // How long an access token that has not expired is used after a refresh failed, before the next attempt.
        private static readonly TimeSpan s_pauseAfterFailure = TimeSpan.FromSeconds(10);

        // An API that refuses a token this young refuses it for another reason than its age, and a new one would not help.
        private static readonly TimeSpan s_minimumAgeForRetry = TimeSpan.FromMinutes(1);

        private readonly Func<string, CancellationToken, Task<TokenResponse>> _refresh;
        private readonly ITokenStore? _store;
        private readonly TimeSpan _refreshBeforeExpiration;
        private readonly Func<OAuth2Exception, bool>? _isSignInRequired;
        private readonly Action<Exception>? _onStoreError;
        private readonly Func<string, TokenKind, CancellationToken, Task>? _revoke;
        private readonly TimeProvider _timeProvider;

        // Guards the fields below. It is never held during a call to the provider, the store or the application.
        private readonly object _gate = new();
        private StoredToken? _current;
        private bool _isLoaded;

        // The tokens of the current sign-in that the store held last, as far as this session knows, or null when it has held none. After a
        // failed write they are older than `_current`, and the store can be in any state. IMPORTANT: Without a successful write, only another
        // sign-in, other tokens than these, or the text of a later version may replace `_current`.
        private StoredToken? _lastStored;

        // Changes with every sign-in and sign-out. Work that began under an earlier number does not change the tokens or the store.
        private int _generation;
        private Task<TokenRenewal>? _renewal;
        private DateTimeOffset? _failedAt;

        /// <summary>
        /// Initializes a new instance of the <see cref="TokenSession"/> class.
        /// </summary>
        /// <param name="refresh">
        /// The function that obtains new tokens with a refresh token, usually the <c>RefreshTokenAsync</c> method of the client that
        /// the user signs in with. A function of your own reports that the user has to sign in again with an
        /// <see cref="OAuth2Exception"/> whose <see cref="OAuth2Exception.Error"/> is <c>invalid_grant</c>, and a lost connection with an
        /// <see cref="HttpRequestException"/>. It is called on a thread pool thread, with a cancellation token that is never canceled.
        /// </param>
        /// <param name="store">
        /// Where the tokens are kept between runs of the application, or null to keep them in memory only.
        /// </param>
        /// <param name="options">The settings, or null for the defaults. They are copied.</param>
        /// <exception cref="ArgumentNullException"><paramref name="refresh"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <see cref="TokenSessionOptions.RefreshBeforeExpiration"/> is negative, or <see cref="TokenSessionOptions.TimeProvider"/> is null.
        /// </exception>
        public TokenSession(
            Func<string, CancellationToken, Task<TokenResponse>> refresh,
            ITokenStore? store = null,
            TokenSessionOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(refresh);
            options ??= new TokenSessionOptions();
            if (options.RefreshBeforeExpiration < TimeSpan.Zero)
                throw new ArgumentException($"{nameof(TokenSessionOptions.RefreshBeforeExpiration)} cannot be negative.", nameof(options));

            _refresh = refresh;
            _store = store;
            _refreshBeforeExpiration = options.RefreshBeforeExpiration;
            _isSignInRequired = options.IsSignInRequired;
            _onStoreError = options.OnStoreError;
            _revoke = options.Revoke;
            _timeProvider = options.TimeProvider
                ?? throw new ArgumentException($"{nameof(TokenSessionOptions.TimeProvider)} cannot be null.", nameof(options));
            _isLoaded = store is null;
        }

        /// <summary>
        /// Occurs after <see cref="StartAsync"/>, <see cref="SignOutAsync"/> and <see cref="RevokeAndSignOutAsync"/> changed who is signed
        /// in, and when the session finds that the sign-in has ended or that another process with the same store has signed in again.
        /// </summary>
        /// <remarks>
        /// It does not occur when the tokens are refreshed. The handlers can run on any thread, so an application with a user interface
        /// dispatches to its UI thread itself. A handler must not throw.
        /// </remarks>
        public event EventHandler? Changed;

        /// <summary>
        /// Starts the session with the tokens of a sign-in, in place of any earlier ones, and keeps them in the store.
        /// </summary>
        /// <param name="token">The tokens, such as <see cref="AuthorizationResult.Token"/> of a successful result.</param>
        /// <param name="cancellationToken">
        /// Ends the wait for the store. Once the method has begun, the session uses the new tokens and still writes them.
        /// </param>
        /// <returns>A task that completes when the store has kept the tokens.</returns>
        /// <remarks>
        /// When the store fails, its exception propagates. The session then works with the new tokens, but the store may still hold those
        /// of an earlier user, which the next run of the application would read.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="token"/> is null.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public async Task StartAsync(TokenResponse token, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(token);
            cancellationToken.ThrowIfCancellationRequested();

            int generation;
            lock (_gate)
            {
                generation = Reset(StoredToken.FromResponse(token, _timeProvider.GetUtcNow(), previous: null));
            }
            try
            {
                await WaitForStoreAsync(WriteCurrentAsync(generation, wasStoreCurrent: null), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                RaiseChanged();
            }
        }

        /// <summary>
        /// Gets a value indicating whether the user is signed in, as far as the kept tokens tell. No request is sent.
        /// </summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>
        /// True when the session has tokens that work or can be refreshed. The provider may have ended the sign-in all the same.
        /// </returns>
        /// <remarks>The first call reads the store. An exception of the store propagates, and the next call reads it again.</remarks>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public async Task<bool> IsSignedInAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                return _current is { } token && (token.RefreshToken is not null || !token.IsExpired(_timeProvider.GetUtcNow()));
            }
        }

        /// <summary>
        /// Gets an access token to send with a request, and refreshes it first when it is about to expire.
        /// </summary>
        /// <param name="cancellationToken">
        /// Ends the wait. A refresh that has begun goes on, and its result is kept for the next caller.
        /// </param>
        /// <returns>The access token.</returns>
        /// <remarks>
        /// <para>
        /// When the refresh fails and the access token has not expired yet, the method returns that token and tries again after 10
        /// seconds. Otherwise the exceptions of the refresh function propagate, and the user stays signed in. Those of
        /// <c>RefreshTokenAsync</c> are an <see cref="OAuth2Exception"/>, an <see cref="HttpRequestException"/>, a
        /// <see cref="System.Text.Json.JsonException"/>, and an <see cref="OperationCanceledException"/> for a timeout.
        /// </para>
        /// <para>
        /// An access token without an expiration time is used until an API refuses it. Pass the refused token to
        /// <see cref="ReplaceAccessTokenAsync"/> then, or let <see cref="TokenSessionHandler"/> do it.
        /// </para>
        /// <para>
        /// The first call reads the store. An exception of the store propagates, and the next call reads it again. When the store fails
        /// to keep refreshed tokens, the method returns the new token, and <see cref="TokenSessionOptions.OnStoreError"/> gets the exception.
        /// </para>
        /// </remarks>
        /// <exception cref="SignInRequiredException">
        /// Nobody is signed in, the access token has expired and there is no refresh token, or the provider no longer accepts the
        /// refresh token. The tokens are deleted.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, or the refresh timed out.</exception>
        public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
        {
            return (await GetTokenCoreAsync(rejected: null, signInId: null, cancellationToken).ConfigureAwait(false))!.AccessToken;
        }

        /// <summary>
        /// Gets another access token after an API refused one with status 401.
        /// </summary>
        /// <param name="rejectedAccessToken">The access token that the API refused.</param>
        /// <param name="cancellationToken">Ends the wait, as for <see cref="GetAccessTokenAsync"/>.</param>
        /// <returns>
        /// The current access token when it is no longer the refused one, because another caller has refreshed it. Otherwise the result of a
        /// refresh.
        /// </returns>
        /// <remarks>
        /// The failures are those of <see cref="GetAccessTokenAsync"/>, but the refused token is not returned after a
        /// failed refresh. Send the request again only once: an API can answer 401 for other reasons than the age of the token. When somebody
        /// has signed in since the request, the token is that of the new user, so do not send a request of the earlier one again.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="rejectedAccessToken"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="rejectedAccessToken"/> is empty.</exception>
        /// <exception cref="SignInRequiredException">
        /// Nobody is signed in, there is no refresh token, or the provider no longer accepts it. The tokens are deleted, except when the
        /// session has no refresh token and the access token has not expired, because the answer of an API does not end a sign-in.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, or the refresh timed out.</exception>
        public async Task<string> ReplaceAccessTokenAsync(string rejectedAccessToken, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(rejectedAccessToken);
            if (rejectedAccessToken.Length == 0)
                throw new ArgumentException("The access token cannot be empty.", nameof(rejectedAccessToken));

            return (await GetTokenCoreAsync(rejectedAccessToken, signInId: null, cancellationToken).ConfigureAwait(false))!.AccessToken;
        }

        /// <summary>
        /// Gets the tokens to send with a request, for <see cref="TokenSessionHandler"/>.
        /// </summary>
        /// <param name="cancellationToken">Ends the wait.</param>
        /// <returns>The tokens.</returns>
        /// <exception cref="SignInRequiredException">
        /// Nobody is signed in any longer, or somebody else has signed in during the wait: the request belongs to the earlier user.
        /// </exception>
        internal async Task<StoredToken> GetTokenForRequestAsync(CancellationToken cancellationToken)
        {
            string signInId;
            await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                signInId = _current?.SignInId ?? throw new SignInRequiredException("Nobody is signed in.");
            }
            return await GetTokenCoreAsync(rejected: null, signInId, cancellationToken).ConfigureAwait(false)
                ?? throw new SignInRequiredException("The request was not sent, because somebody has signed in again since it began.");
        }

        /// <summary>
        /// Gets the tokens to repeat a request with after an API refused some, for <see cref="TokenSessionHandler"/>.
        /// </summary>
        /// <param name="rejected">The tokens that the request was sent with.</param>
        /// <param name="cancellationToken">Ends the wait.</param>
        /// <returns>
        /// The tokens, or null when a refresh is not possible or would not help, because the refused token was issued less than a
        /// minute ago, or when somebody has signed in since: the request belongs to the earlier user.
        /// </returns>
        internal Task<StoredToken?> GetTokenForRetryAsync(StoredToken rejected, CancellationToken cancellationToken)
        {
            return GetTokenCoreAsync(rejected.AccessToken, rejected.SignInId, cancellationToken);
        }

        // `signInId` is set for a request, which is sent and repeated only for the sign-in that it began with. The result is null otherwise.
        private async Task<StoredToken?> GetTokenCoreAsync(string? rejected, string? signInId, CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);

                var (renewal, answer, generation) = JoinRenewal(rejected, signInId);
                if (renewal is null)
                    return answer;

                TokenRenewal result = await renewal.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (result.IsSuperseded)
                    continue;
                if (result.Token is { } renewed)
                    return signInId is not null && IsRejected(renewed, rejected) ? null : renewed;

                if (!CanGoOnAfterFailure(generation, result, rejected, out var usable))
                    ExceptionDispatchInfo.Capture(result.Failure!).Throw();
                if (usable is not null)
                    return usable;
            }
        }

        // Returns the refresh to wait for, which all callers share, or no refresh and the answer for the caller.
        private (Task<TokenRenewal>? Renewal, StoredToken? Answer, int Generation) JoinRenewal(string? rejected, string? signInId)
        {
            lock (_gate)
            {
                if (_current is not { } token)
                    throw new SignInRequiredException("Nobody is signed in.");
                int generation = _generation;
                if (!NeedsRenewal(token, rejected, signInId, out bool isAnswer))
                    return (null, isAnswer ? token : null, generation);

                _renewal ??= Task.Run(() => RunRenewalAsync(generation, token), CancellationToken.None);
                return (_renewal, null, generation);
            }
        }

        // False when the caller gets the exception of the refresh. Otherwise `usable` is a token that has not expired yet, or null when
        // the caller asks again, because the tokens were replaced meanwhile.
        private bool CanGoOnAfterFailure(int generation, TokenRenewal failed, string? rejected, out StoredToken? usable)
        {
            usable = null;
            lock (_gate)
            {
                if (generation != _generation)
                    return _current is not null || failed.IsTemporary;
                if (failed.IsTemporary && _current is { } token && !token.IsExpired(_timeProvider.GetUtcNow()) && !IsRejected(token, rejected))
                    usable = token;
                return usable is not null;
            }
        }

        /// <summary>
        /// Decides whether a caller has to wait for a refresh. The caller holds <see cref="_gate"/>.
        /// </summary>
        /// <param name="token">The current tokens.</param>
        /// <param name="rejected">The access token that an API refused, or null.</param>
        /// <param name="signInId">The sign-in that a request belongs to, or null when the caller takes any.</param>
        /// <param name="isAnswer">Without a refresh: true to use the current tokens, false when the request must not be sent.</param>
        private bool NeedsRenewal(StoredToken token, string? rejected, string? signInId, out bool isAnswer)
        {
            isAnswer = false;
            if (signInId is not null && !string.Equals(token.SignInId, signInId, StringComparison.Ordinal))
                return false;

            var now = _timeProvider.GetUtcNow();
            if (!IsRejected(token, rejected))
            {
                isAnswer = IsUsable(token, now) || (IsPaused(now) && !token.IsExpired(now));
                return !isAnswer;
            }
            if (signInId is not null)
                return CanRetry(token, now);
            if (token.RefreshToken is null && !token.IsExpired(now))
                throw new SignInRequiredException("The access token was refused, and there is no refresh token to obtain another one.");
            return true;
        }

        private static bool IsRejected(StoredToken token, string? rejected)
        {
            return string.Equals(token.AccessToken, rejected, StringComparison.Ordinal);
        }

        private bool IsUsable(StoredToken token, DateTimeOffset now)
        {
            return !token.NeedsRefresh(now, _refreshBeforeExpiration) || (token.RefreshToken is null && !token.IsExpired(now));
        }

        // A clock that was set back must not prolong the pause, so a failure in the future does not count.
        private bool IsPaused(DateTimeOffset now)
        {
            return _failedAt is { } failedAt && now >= failedAt && now - failedAt < s_pauseAfterFailure;
        }

        private bool CanRetry(StoredToken token, DateTimeOffset now)
        {
            if (token.RefreshToken is null)
                return false;
            return _renewal is not null || now < token.ObtainedAt || now - token.ObtainedAt >= s_minimumAgeForRetry;
        }

        /// <summary>
        /// Replaces the tokens after a sign-in or a sign-out. The caller holds <see cref="_gate"/>.
        /// </summary>
        /// <param name="token">The tokens, or null after a sign-out.</param>
        /// <returns>The new generation.</returns>
        private int Reset(StoredToken? token)
        {
            _current = token;
            _isLoaded = true;
            _lastStored = null;
            _renewal = null;
            _failedAt = null;
            return ++_generation;
        }

        private void RaiseChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
