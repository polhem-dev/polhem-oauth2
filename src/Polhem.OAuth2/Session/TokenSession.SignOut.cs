using System.Runtime.ExceptionServices;

namespace Polhem.OAuth2
{
    // Signing out, with and without revoking the tokens.
    public sealed partial class TokenSession
    {
        /// <summary>
        /// Signs the user out of this application: forgets the tokens and deletes them from the store.
        /// </summary>
        /// <param name="cancellationToken">
        /// Ends the wait for the store. Once the method has begun, the session is signed out and still deletes the tokens.
        /// </param>
        /// <returns>A task that completes when the store has deleted the tokens.</returns>
        /// <remarks>
        /// <para>
        /// The store is cleared whatever is in it, also when another process that shares it has signed in again. The tokens stay valid at the
        /// provider, and the user stays signed in to the provider in the browser. See
        /// <see cref="RevokeAndSignOutAsync"/> for an application that unlinks or deletes the account.
        /// </para>
        /// <para>
        /// A refresh that is still running does not bring the tokens back. When the store fails, its exception propagates. The session is
        /// signed out all the same, but the store may still hold the tokens, and the next run of the application would read them.
        /// </para>
        /// </remarks>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public async Task SignOutAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int generation;
            lock (_gate)
            {
                generation = Reset(token: null);
            }
            try
            {
                await WaitForStoreAsync(DeleteAsync(generation), cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                RaiseChanged();
            }
        }

        /// <summary>
        /// Signs the user out of this application, as <see cref="SignOutAsync"/> does, and then revokes the tokens at the provider. Use it
        /// when the user unlinks or deletes the account, not to sign out of one device.
        /// </summary>
        /// <param name="cancellationToken">
        /// Cancels the revocation, and ends the wait for the store. Once the method has begun, the session is signed out and still deletes the
        /// tokens.
        /// </param>
        /// <returns>A task that completes when the provider has accepted the request. It completes at once when nobody is signed in.</returns>
        /// <remarks>
        /// <para>
        /// IMPORTANT: Revoking one token of Google removes everything that the user granted to the whole Google Cloud project, on every
        /// device and for every client of the project.
        /// </para>
        /// <para>
        /// The session revokes the refresh token, or the access token when it has no refresh token. When a refresh is running, it waits and
        /// revokes the new token.
        /// </para>
        /// <para>
        /// The user is signed out of this application whatever happens, also without a connection. After an exception, the tokens may
        /// still be valid at the provider, and the application no longer has them to try again. The user can then remove the
        /// application on the account page of the provider.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">
        /// <see cref="TokenSessionOptions.Revoke"/> is not set. The user stays signed in.
        /// </exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled, or the request timed out.</exception>
        /// <exception cref="AggregateException">
        /// More than one step failed, such as the store and the revocation. A single failure propagates as it is.
        /// </exception>
        public async Task RevokeAndSignOutAsync(CancellationToken cancellationToken = default)
        {
            if (_revoke is null)
                throw new InvalidOperationException($"Set {nameof(TokenSessionOptions)}.{nameof(TokenSessionOptions.Revoke)} to revoke tokens.");
            cancellationToken.ThrowIfCancellationRequested();

            // The user is signed out before anything that can fail or take long.
            StoredToken? token;
            Task<TokenRenewal>? renewal;
            bool readsStore;
            int generation;
            lock (_gate)
            {
                token = _current;
                renewal = _renewal;
                // After a failed write the store holds older tokens than the session.
                readsStore = !_isLoaded || IsStoreCurrent();
                generation = Reset(token: null);
            }

            var clearing = ClearStoreAsync(generation, token, readsStore);
            List<Exception> failures;
            try
            {
                (token, failures) = await clearing.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The store is still cleared, and nobody else would see what fails there.
                _ = ReportFailuresAsync(clearing);
                RaiseChanged();
                throw;
            }
            Collect(failures, RaiseChanged);

            if (token is not null)
            {
                try
                {
                    await RevokeAsync(token, renewal, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    // Boundary: the exception is thrown below, together with that of the store.
                    failures.Add(ex);
                }
            }

            if (failures.Count == 1)
                ExceptionDispatchInfo.Capture(failures[0]).Throw();
            if (failures.Count > 1)
                throw new AggregateException("Signing out and revoking the tokens failed.", failures);
        }

        /// <summary>
        /// Deletes the tokens from the store. It never throws, so that the caller can still revoke them.
        /// </summary>
        /// <param name="generation">The generation of the sign-out.</param>
        /// <param name="known">The tokens that the session held, or null when it held none or had not read the store yet.</param>
        /// <param name="readsStore">Whether the store can have newer tokens, which another process has written.</param>
        /// <returns>The newest tokens of the sign-in that ended, and what failed.</returns>
        private async Task<(StoredToken? Newest, List<Exception> Failures)> ClearStoreAsync(int generation, StoredToken? known, bool readsStore)
        {
            var newest = known;
            var failures = new List<Exception>();
            Exception? readFailure = null;
            if (_store is not null && readsStore)
            {
                try
                {
                    newest = await ReadEndedSignInAsync(known).ConfigureAwait(false) ?? known;
                }
                catch (Exception ex)
                {
                    // Boundary: a store can throw anything, and it is cleared all the same.
                    readFailure = ex;
                }
            }
            try
            {
                await DeleteAsync(generation).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything. The exception is thrown after the revocation, which is tried all the same.
                failures.Add(ex);
            }

            // Without the read, the tokens that the session held are revoked. Without those either, nothing can be.
            if (readFailure is not null && known is null)
                failures.Insert(0, readFailure);
            else if (readFailure is not null)
                Collect(failures, () => _onStoreError?.Invoke(readFailure));
            return (newest, failures);
        }

        // Somebody may have signed in since the sign-out, here or in another process. Those tokens are not the ones to revoke.
        private async Task<StoredToken?> ReadEndedSignInAsync(StoredToken? known)
        {
            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var stored = StoredToken.Deserialize(await _store!.ReadAsync(CancellationToken.None).ConfigureAwait(false), out _);
                lock (_gate)
                {
                    bool hasEnded = known is null ? stored?.HasSameSignIn(_current) == false : stored?.HasSameSignIn(known) == true;
                    return hasEnded ? stored : null;
                }
            }
            finally
            {
                _storeLock.Release();
            }
        }

        private async Task RevokeAsync(StoredToken token, Task<TokenRenewal>? renewal, CancellationToken cancellationToken)
        {
            // The old token may be invalid already, while the one that the refresh brings is not.
            if (renewal is not null)
                token = (await renewal.WaitAsync(cancellationToken).ConfigureAwait(false)).Token ?? token;
            await (token.RefreshToken is { } refreshToken
                ? _revoke!(refreshToken, TokenKind.RefreshToken, cancellationToken)
                : _revoke!(token.AccessToken, TokenKind.AccessToken, cancellationToken)).ConfigureAwait(false);
        }

        private async Task ReportFailuresAsync(Task<(StoredToken? Newest, List<Exception> Failures)> clearing)
        {
            foreach (var failure in (await clearing.ConfigureAwait(false)).Failures)
                _onStoreError?.Invoke(failure);
        }

        private static void Collect(List<Exception> failures, Action callback)
        {
            try
            {
                callback();
            }
            catch (Exception ex)
            {
                // Boundary: a callback must not throw. One that does must not keep the tokens from being deleted and revoked.
                failures.Add(ex);
            }
        }
    }
}
