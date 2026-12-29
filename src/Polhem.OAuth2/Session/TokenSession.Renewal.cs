using System.Net;
using System.Text.Json;

namespace Polhem.OAuth2
{
    // The refresh that all callers share.
    public sealed partial class TokenSession
    {
        // A second refresh in one renewal happens only when another process replaced the refresh token in between.
        private const int MaxRefreshes = 2;

        private async Task<TokenRenewal> RunRenewalAsync(int generation, StoredToken start)
        {
            TokenRenewal result;
            try
            {
                result = await RenewAsync(generation, start).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Boundary: the callers share this task, and each of them throws the exception from the result.
                result = TokenRenewal.Failed(ex, IsTemporary(ex));
            }

            lock (_gate)
            {
                // After a sign-in or a sign-out, `_renewal` belongs to the new generation.
                if (_generation == generation)
                {
                    _renewal = null;
                    _failedAt = result.IsTemporary ? _timeProvider.GetUtcNow() : null;
                }
            }
            return result;
        }

        private async Task<TokenRenewal> RenewAsync(int generation, StoredToken start)
        {
            OAuth2Exception? refusal = null;
            string? refusedToken = null;
            int refreshes = 0;
            while (true)
            {
                if (await FollowStoreAsync(generation, start).ConfigureAwait(false) is { } followed)
                    return followed;
                if (GetCurrent(generation) is not { } token)
                    return TokenRenewal.Superseded(token: null);
                if (await StopAfterRefusalAsync(generation, token, refusal, refusedToken, refreshes).ConfigureAwait(false) is { } stopped)
                    return stopped;

                // The time is taken before the request, so that a device that sleeps meanwhile does not make the token look younger.
                var now = _timeProvider.GetUtcNow();
                if (!IsRejected(token, start.AccessToken) && IsUsable(token, now))
                    return TokenRenewal.Succeeded(token);
                if (token.RefreshToken is null)
                    return await EndAsync(generation, "The access token has expired, and there is no refresh token.", refusal).ConfigureAwait(false);

                (var response, refusal) = await SendRefreshAsync(token.RefreshToken).ConfigureAwait(false);
                if (response is not null)
                    return await KeepAsync(generation, StoredToken.FromResponse(response, now, token)).ConfigureAwait(false);
                refusedToken = token.RefreshToken;
                refreshes++;
            }
        }

        // Reads the store before a refresh. The result is null when the renewal goes on.
        private async Task<TokenRenewal?> FollowStoreAsync(int generation, StoredToken start)
        {
            StoreChange change;
            try
            {
                change = await ReadStoreAgainAsync(generation).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything. Without its answer the refresh token may be one that another process has
                // used already, so it is not sent. One that never reached the store is safe to send.
                bool canGoOn;
                lock (_gate)
                {
                    canGoOn = !IsStoreCurrent();
                }
                if (canGoOn || !start.IsExpired(_timeProvider.GetUtcNow()))
                    _onStoreError?.Invoke(ex);
                return canGoOn ? null : TokenRenewal.Failed(ex, isTemporary: true);
            }
            return change == StoreChange.None ? null : Follow(change);
        }

        // Decides what follows a refusal once the store was read again. The result is null when another refresh is worth it, or when
        // nothing was refused.
        private async Task<TokenRenewal?> StopAfterRefusalAsync(
            int generation, StoredToken token, OAuth2Exception? refusal, string? refusedToken, int refreshes)
        {
            if (refusal is null)
                return null;
            if (string.Equals(token.RefreshToken, refusedToken, StringComparison.Ordinal))
                return await EndAsync(generation, "The provider no longer accepts the refresh token.", refusal).ConfigureAwait(false);
            return refreshes == MaxRefreshes ? TokenRenewal.Failed(refusal, isTemporary: true) : null;
        }

        // Returns the new tokens, or the exception when the provider refused the refresh token. Any other failure propagates.
        private async Task<(TokenResponse? Response, OAuth2Exception? Refusal)> SendRefreshAsync(string refreshToken)
        {
            try
            {
                // IMPORTANT: The refresh is never canceled. Once the provider has the request, it may have invalidated the old refresh
                // token, and stopping before the new one is kept would sign the user out.
                var response = await _refresh(refreshToken, CancellationToken.None).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The refresh function returned null instead of the new tokens.");
                return (response, null);
            }
            catch (OAuth2Exception ex) when (IsRefusal(ex))
            {
                return (null, ex);
            }
        }

        // IMPORTANT: The new tokens go into memory first, then into the store, and only then to the callers. The provider may have
        // invalidated the old refresh token, so no step may lose the new one.
        private async Task<TokenRenewal> KeepAsync(int generation, StoredToken renewed)
        {
            bool wasStoreCurrent;
            lock (_gate)
            {
                if (_generation != generation)
                    return TokenRenewal.Superseded(renewed);
                wasStoreCurrent = IsStoreCurrent();
                _current = renewed;
            }
            try
            {
                var change = await WriteCurrentAsync(generation, wasStoreCurrent).ConfigureAwait(false);
                if (change != StoreChange.None)
                    return Follow(change);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything, and the new token works without it.
                _onStoreError?.Invoke(ex);
            }
            return GetCurrent(generation) is null ? TokenRenewal.Superseded(renewed) : TokenRenewal.Succeeded(renewed);
        }

        // The session already holds what the other process left. The callers of a refresh ask again after a new sign-in.
        private TokenRenewal Follow(StoreChange change)
        {
            RaiseChanged();
            return change == StoreChange.OtherSignIn
                ? TokenRenewal.Superseded(token: null)
                : TokenRenewal.Failed(
                    new SignInRequiredException("The token store no longer holds tokens that can be read, so another process has signed out."),
                    isTemporary: false);
        }

        private async Task<TokenRenewal> EndAsync(int generation, string message, OAuth2Exception? refusal)
        {
            int ended;
            lock (_gate)
            {
                if (_generation != generation)
                    return TokenRenewal.Superseded(token: null);
                ended = Reset(token: null);
            }
            try
            {
                await DeleteAsync(ended).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything. The provider refuses what is left in it, so the sign-in has ended all the same.
                _onStoreError?.Invoke(ex);
            }
            RaiseChanged();
            return TokenRenewal.Failed(new SignInRequiredException(message, refusal), isTemporary: false);
        }

        private StoredToken? GetCurrent(int generation)
        {
            lock (_gate)
            {
                return _generation == generation ? _current : null;
            }
        }

        // `bad_refresh_token` is the code of GitHub.
        private bool IsRefusal(OAuth2Exception exception)
        {
            return exception is SignInRequiredException or { Error: "invalid_grant" or "bad_refresh_token" }
                || _isSignInRequired?.Invoke(exception) == true;
        }

        // The failures of `RefreshTokenAsync` other than a refusal: no connection, a timeout, a server error, a response that cannot be
        // read, and an error code such as `invalid_client`, which a wrong setting causes. .NET for Android reports a lost connection as a
        // `WebException`. Anything else is an error in the application, which must not stay hidden behind the old token.
        private static bool IsTemporary(Exception exception)
        {
            return exception is OAuth2Exception or HttpRequestException or OperationCanceledException or TimeoutException
                or JsonException or WebException or IOException;
        }
    }
}
