namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// A token store in memory that can fail and wait, and that reports operations that run at the same time.
    /// </summary>
    internal sealed class FakeTokenStore : ITokenStore
    {
        private int _running;

        public string? Value { get; set; }

        public Exception? ReadFailure { get; set; }

        public Exception? WriteFailure { get; set; }

        public Exception? DeleteFailure { get; set; }

        /// <summary>
        /// Gets or sets a task that every write waits for before it takes effect.
        /// </summary>
        public Task? WriteGate { get; set; }

        /// <summary>
        /// Gets or sets a task that every read waits for before it returns.
        /// </summary>
        public Task? ReadGate { get; set; }

        /// <summary>
        /// Gets a task that completes when a write has begun.
        /// </summary>
        public TaskCompletionSource<bool> WriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Gets a task that completes when a delete has taken effect.
        /// </summary>
        public TaskCompletionSource<bool> Deleted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Reads { get; private set; }

        public int Writes { get; private set; }

        public int Deletes { get; private set; }

        public bool Overlapped { get; private set; }

        public async Task<string?> ReadAsync(CancellationToken cancellationToken)
        {
            Enter();
            try
            {
                Reads++;
                await Task.Yield();
                if (ReadGate is { } gate)
                    await gate;
                cancellationToken.ThrowIfCancellationRequested();
                return ReadFailure is null ? Value : throw ReadFailure;
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }

        public async Task WriteAsync(string value, CancellationToken cancellationToken)
        {
            Enter();
            try
            {
                Writes++;
                WriteStarted.TrySetResult(true);
                await Task.Yield();
                if (WriteGate is { } gate)
                    await gate;
                cancellationToken.ThrowIfCancellationRequested();
                if (WriteFailure is not null)
                    throw WriteFailure;
                Value = value;
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }

        public async Task DeleteAsync(CancellationToken cancellationToken)
        {
            Enter();
            try
            {
                Deletes++;
                await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                if (DeleteFailure is not null)
                    throw DeleteFailure;
                Value = null;
                Deleted.TrySetResult(true);
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }

        private void Enter()
        {
            if (Interlocked.Increment(ref _running) > 1)
                Overlapped = true;
        }
    }
}
