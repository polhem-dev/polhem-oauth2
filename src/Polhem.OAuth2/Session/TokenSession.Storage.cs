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
                var stored = StoredToken.Deserialize(await _store!.ReadAsync(cancellationToken).ConfigureAwait(false), out _);
                lock (_gate)
                {
                    // A sign-in or a sign-out during the read has already decided what the session holds.
                    if (_isLoaded)
                        return;
                    _current = stored;
                    _isLoaded = true;
                    _lastStored = stored;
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
                    if (_generation != generation || _lastStored is null)
                        return StoreChange.None;
                }
                var stored = StoredToken.Deserialize(await _store.ReadAsync(CancellationToken.None).ConfigureAwait(false), out var kind);
                lock (_gate)
                {
                    var change = TakeOver(generation, stored, kind, IsStoreCurrent());
                    // After a failed write the store usually still holds the tokens from before it. Any others come from another process. The
                    // times do not tell which are newer, because the clock can have been set back.
                    if (change == StoreChange.None && _generation == generation && stored is not null && !stored.HasSameTokens(_lastStored!))
                    {
                        if (!stored.HasSameTokens(_current!))
                            _current = stored;
                        _lastStored = _current;
                    }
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
        /// <param name="stored">
        /// What the store holds. When it is null, the store is left as it is, because a later version may have written it.
        /// </param>
        /// <param name="kind">What the text of the store is.</param>
        /// <param name="wasStoreCurrent">
        /// Whether the last write of this session succeeded. If not, that write may be the reason for a store without tokens.
        /// </param>
        /// <returns>What the other process did.</returns>
        private StoreChange TakeOver(int generation, StoredToken? stored, StoredTextKind kind, bool wasStoreCurrent)
        {
            if (_generation != generation || stored?.HasSameSignIn(_current) == true)
                return StoreChange.None;
            if (!wasStoreCurrent && (kind is StoredTextKind.None or StoredTextKind.Damaged))
                return StoreChange.None;

            Reset(stored);
            _lastStored = stored;
            return stored is null ? StoreChange.SignedOut : StoreChange.OtherSignIn;
        }

        // The caller holds `_gate`.
        private bool IsStoreCurrent()
        {
            return _current is not null && ReferenceEquals(_lastStored, _current);
        }

        /// <summary>
        /// Writes the tokens that the session holds by the time the store is free, which can be newer than those of the caller.
        /// </summary>
        /// <param name="generation">The generation that the caller works for.</param>
        /// <param name="wasStoreCurrent">
        /// After a refresh, whether the store held the tokens from before it. When another process has signed out or in during the refresh, its
        /// change stays, and nothing is written. Null after a sign-in, which replaces whatever the store holds.
        /// </param>
        /// <returns>What another process did.</returns>
        private async Task<StoreChange> WriteCurrentAsync(int generation, bool? wasStoreCurrent)
        {
            if (_store is null)
                return StoreChange.None;

            Exception? readFailure = null;
            await _storeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (wasStoreCurrent is { } isClear)
                {
                    (var change, readFailure) = await CheckSignInAsync(generation, isClear).ConfigureAwait(false);
                    if (change != StoreChange.None)
                        return change;
                }
                if (GetCurrent(generation) is not { } token)
                    return StoreChange.None;
                await _store.WriteAsync(token.Serialize(), CancellationToken.None).ConfigureAwait(false);
                lock (_gate)
                {
                    if (_generation == generation)
                        _lastStored = token;
                }
            }
            finally
            {
                _storeLock.Release();
            }
            // The application hears of it only now, so that nothing it does keeps the tokens from being written.
            if (readFailure is not null)
                _onStoreError?.Invoke(readFailure);
            return StoreChange.None;
        }

        // The caller holds `_storeLock`. IMPORTANT: The provider may have invalidated the old refresh token, so only an answer that is clear may
        // keep the new one from being written: no text, or a text of another sign-in or of a later version.
        private async Task<(StoreChange Change, Exception? Failure)> CheckSignInAsync(int generation, bool wasStoreCurrent)
        {
            lock (_gate)
            {
                if (_lastStored is null)
                    return (StoreChange.None, null);
            }
            StoredToken? stored;
            StoredTextKind kind;
            try
            {
                stored = StoredToken.Deserialize(await _store!.ReadAsync(CancellationToken.None).ConfigureAwait(false), out kind);
            }
            catch (Exception ex)
            {
                // Boundary: a store can throw anything, and the write may still succeed.
                return (StoreChange.None, ex);
            }
            lock (_gate)
            {
                return (kind == StoredTextKind.Damaged ? StoreChange.None : TakeOver(generation, stored, kind, wasStoreCurrent), null);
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
