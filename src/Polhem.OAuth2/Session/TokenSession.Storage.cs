namespace Polhem.OAuth2
{
    // The calls to the store. `_storeLock` lets one run at a time, and each checks the generation once it has the lock, so that a
    // refresh or a sign-in that was overtaken cannot bring back tokens after a sign-out.
    public sealed partial class TokenSession
    {
        private readonly SemaphoreSlim _storeLock = new(1, 1);

        private async Task EnsureLoadedAsync(CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (_isLoaded)
                    return;
            }

            await _storeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (_gate)
                {
                    if (_isLoaded)
                        return;
                }
                var stored = StoredToken.Deserialize(await _store!.ReadAsync(cancellationToken).ConfigureAwait(false));
                lock (_gate)
                {
                    // A sign-in or a sign-out during the read has already decided what the session holds.
                    if (_isLoaded)
                        return;
                    _current = stored;
                    _isLoaded = true;
                    _isStoreCurrent = stored is not null;
                }
            }
            finally
            {
                _storeLock.Release();
            }
        }

        /// <summary>
        /// Reads the store again and takes over tokens that another process has written.
        /// </summary>
        /// <param name="generation">The generation that the caller works for.</param>
        /// <returns>
        /// False when the store no longer has tokens that can be read. The session is then signed out, and the store is left as it is,
        /// because a later version may have written it.
        /// </returns>
        private async Task<bool> ReadStoreAgainAsync(int generation)
        {
            if (_store is null)
                return true;

            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                lock (_gate)
                {
                    // After a failed write the store holds older tokens than the session.
                    if (_generation != generation || !_isStoreCurrent)
                        return true;
                }
                var stored = StoredToken.Deserialize(await _store.ReadAsync(CancellationToken.None).ConfigureAwait(false));
                lock (_gate)
                {
                    if (_generation != generation)
                        return true;
                    if (stored is null)
                    {
                        Reset(token: null);
                        return false;
                    }
                    if (!stored.HasSameTokens(_current!))
                        _current = stored;
                    return true;
                }
            }
            finally
            {
                _storeLock.Release();
            }
        }

        /// <summary>
        /// Writes the tokens that the session holds by the time the store is free, which can be newer than those of the caller.
        /// </summary>
        /// <param name="generation">The generation that the caller works for.</param>
        private async Task WriteCurrentAsync(int generation)
        {
            if (_store is null)
                return;

            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (GetCurrent(generation) is not { } token)
                    return;
                await _store.WriteAsync(token.Serialize(), CancellationToken.None).ConfigureAwait(false);
                lock (_gate)
                {
                    if (ReferenceEquals(_current, token))
                        _isStoreCurrent = true;
                }
            }
            finally
            {
                _storeLock.Release();
            }
        }

        private async Task DeleteAsync(int generation)
        {
            if (_store is null)
                return;

            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                lock (_gate)
                {
                    // The user has signed in again, and the new tokens take the place of the old ones.
                    if (_generation != generation)
                        return;
                }
                await _store.DeleteAsync(CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                _storeLock.Release();
            }
        }

        // The caller can stop waiting, but the store operation goes on. Nobody would then see its exception.
        private async Task WaitForStoreAsync(Task operation, CancellationToken cancellationToken)
        {
            try
            {
                await operation.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !operation.IsCompleted)
            {
                _ = ReportFailureAsync(operation);
                throw;
            }
        }

        private async Task ReportFailureAsync(Task operation)
        {
            try
            {
                await operation.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything, and no caller waits for this task any longer.
                _onStoreError?.Invoke(ex);
            }
        }
    }
}
