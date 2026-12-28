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
        /// The tokens stay valid at the provider, and the user stays signed in to the provider in the browser. See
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
        /// Cancels the revocation. It does not interrupt the sign-out from this application, once that has begun.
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
        /// <exception cref="AggregateException">Both the store and the revocation failed. A single failure propagates as it is.</exception>
        public async Task RevokeAndSignOutAsync(CancellationToken cancellationToken = default)
        {
            if (_revoke is null)
                throw new InvalidOperationException($"Set {nameof(TokenSessionOptions)}.{nameof(TokenSessionOptions.Revoke)} to revoke tokens.");
            cancellationToken.ThrowIfCancellationRequested();

            var failures = new List<Exception>();
            StoredToken? token = null;
            Exception? readFailure = null;
            try
            {
                await EnsureLoadedAsync(CancellationToken.None).ConfigureAwait(false);
                int before;
                bool isRenewing;
                lock (_gate)
                {
                    token = _current;
                    before = _generation;
                    isRenewing = _renewal is not null;
                }
                // Another process may have replaced the refresh token. A renewal that is running finds that out itself.
                if (!isRenewing)
                    await ReadStoreAgainAsync(before).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything, and the user is signed out all the same.
                readFailure = ex;
            }

            int generation;
            Task<TokenRenewal>? renewal;
            lock (_gate)
            {
                token = _current ?? token;
                renewal = _renewal;
                generation = Reset(token: null);
            }
            if (readFailure is not null)
            {
                if (token is null)
                    failures.Add(readFailure);
                else
                    _onStoreError?.Invoke(readFailure);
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
            RaiseChanged();

            if (token is not null)
            {
                try
                {
                    // The old token may be invalid already, while the one that the refresh brings is not.
                    if (renewal is not null)
                        token = (await renewal.WaitAsync(cancellationToken).ConfigureAwait(false)).Token ?? token;
                    await (token.RefreshToken is { } refreshToken
                        ? _revoke(refreshToken, TokenKind.RefreshToken, cancellationToken)
                        : _revoke(token.AccessToken, TokenKind.AccessToken, cancellationToken)).ConfigureAwait(false);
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
    }
}
