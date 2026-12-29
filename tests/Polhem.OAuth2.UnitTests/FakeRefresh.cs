namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// A refresh function whose answers a test queues, and holds back when it has to.
    /// </summary>
    internal sealed class FakeRefresh
    {
        private readonly object _gate = new();
        private readonly Queue<Func<Task<TokenResponse>>> _answers = new();
        private readonly List<string> _sent = [];
        private readonly TaskCompletionSource<bool> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Gets the refresh tokens that were sent, in order.
        /// </summary>
        public IReadOnlyList<string> Sent
        {
            get
            {
                lock (_gate)
                {
                    return [.. _sent];
                }
            }
        }

        /// <summary>
        /// Gets a task that completes when the first refresh has begun.
        /// </summary>
        public Task Started => _started.Task;

        public bool WasCancelable { get; private set; }

        public FakeRefresh Answer(TokenResponse token) => Enqueue(() => Task.FromResult(token));

        public FakeRefresh Answer(Action before, TokenResponse token)
        {
            return Enqueue(() =>
            {
                before();
                return Task.FromResult(token);
            });
        }

        public FakeRefresh Fail(Exception exception) => Enqueue(() => Task.FromException<TokenResponse>(exception));

        public FakeRefresh Fail(Action before, Exception exception)
        {
            return Enqueue(() =>
            {
                before();
                return Task.FromException<TokenResponse>(exception);
            });
        }

        /// <summary>
        /// Queues an answer that the test gives later.
        /// </summary>
        public TaskCompletionSource<TokenResponse> Hold()
        {
            var answer = new TaskCompletionSource<TokenResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            Enqueue(() => answer.Task);
            return answer;
        }

        public Task<TokenResponse> RefreshAsync(string refreshToken, CancellationToken cancellationToken)
        {
            Func<Task<TokenResponse>> answer;
            lock (_gate)
            {
                _sent.Add(refreshToken);
                WasCancelable |= cancellationToken.CanBeCanceled;
                answer = _answers.Count > 0 ? _answers.Dequeue() : throw new InvalidOperationException("No answer is queued for this refresh.");
            }
            _started.TrySetResult(true);
            return answer();
        }

        private FakeRefresh Enqueue(Func<Task<TokenResponse>> answer)
        {
            lock (_gate)
            {
                _answers.Enqueue(answer);
            }
            return this;
        }
    }
}
