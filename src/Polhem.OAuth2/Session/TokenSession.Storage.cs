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

            Task load = LoadAsync(cancellationToken);
            try
            {
                await load.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // A store can go on after the cancellation. Its failure is of no interest, because the next call reads it again.
                _ = load.ContinueWith(
                    static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                throw;
            }
        }

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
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
        /// Reads the store again and takes over what another process has written.
        /// </summary>
        /// <param name="generation">The generation that the caller works for.</param>
        /// <returns>What the other process did. After anything but <see cref="StoreChange.None"/> the session has a new generation.</returns>
        private async Task<StoreChange> ReadStoreAgainAsync(int generation)
        {
            if (_store is null)
                return StoreChange.None;

            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                lock (_gate)
                {
                    // After a failed write the store holds older tokens than the session.
                    if (_generation != generation || !_isStoreCurrent)
                        return StoreChange.None;
                }
                var stored = StoredToken.Deserialize(await _store.ReadAsync(CancellationToken.None).ConfigureAwait(false));
                lock (_gate)
                {
                    var change = TakeOver(generation, stored);
                    if (change == StoreChange.None && _generation == generation && !stored!.HasSameTokens(_current!))
                        _current = stored;
                    return change;
                }
            }
            finally
            {
                _storeLock.Release();
            }
        }

        /// <summary>
        /// Follows another process that signed out or in. The caller holds <see cref="_gate"/>.
        /// </summary>
        /// <param name="generation">The generation that the caller works for.</param>
        /// <param name="stored">What the store holds. When it is null, the store is left as it is, because a later version may have written it.</param>
        /// <returns>What the other process did.</returns>
        private StoreChange TakeOver(int generation, StoredToken? stored)
        {
            if (_generation != generation || stored?.HasSameSignIn(_current) == true)
                return StoreChange.None;

            Reset(stored);
            _isStoreCurrent = stored is not null;
            return stored is null ? StoreChange.SignedOut : StoreChange.OtherSignIn;
        }

        /// <summary>
        /// Writes the tokens that the session holds by the time the store is free, which can be newer than those of the caller.
        /// </summary>
        /// <param name="generation">The generation that the caller works for.</param>
        /// <param name="expectSameSignIn">
        /// True after a refresh. When another process has signed out or in during the refresh, its change stays, and nothing is written.
        /// </param>
        /// <returns>What another process did.</returns>
        private async Task<StoreChange> WriteCurrentAsync(int generation, bool expectSameSignIn)
        {
            if (_store is null)
                return StoreChange.None;

            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (expectSameSignIn)
                {
                    var change = await CheckSignInAsync(generation).ConfigureAwait(false);
                    if (change != StoreChange.None)
                        return change;
                }
                if (GetCurrent(generation) is not { } token)
                    return StoreChange.None;
                await _store.WriteAsync(token.Serialize(), CancellationToken.None).ConfigureAwait(false);
                lock (_gate)
                {
                    if (ReferenceEquals(_current, token))
                        _isStoreCurrent = true;
                }
                return StoreChange.None;
            }
            finally
            {
                _storeLock.Release();
            }
        }

        // The caller holds `_storeLock`.
        private async Task<StoreChange> CheckSignInAsync(int generation)
        {
            StoredToken? stored;
            try
            {
                stored = StoredToken.Deserialize(await _store!.ReadAsync(CancellationToken.None).ConfigureAwait(false));
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything. Losing the new tokens would be worse than overwriting a change that is unlikely.
                _onStoreError?.Invoke(ex);
                return StoreChange.None;
            }
            lock (_gate)
            {
                return TakeOver(generation, stored);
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
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // It may have ended in the meantime. The caller sees the cancellation all the same, so a failure is still reported.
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
