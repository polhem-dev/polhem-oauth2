namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// A <see cref="TokenSession"/> with a clock, a store and a refresh function that the test controls.
    /// </summary>
    internal sealed class TokenSessionHarness
    {
        public TokenSessionHarness(bool withStore = true, Action<TokenSessionOptions>? configure = null)
            : this(new SessionTestClock(), withStore ? new FakeTokenStore() : null, configure)
        {
        }

        public TokenSessionHarness(SessionTestClock clock, FakeTokenStore? store, Action<TokenSessionOptions>? configure = null)
        {
            Clock = clock;
            StoreOrNull = store;
            var options = new TokenSessionOptions { TimeProvider = clock, OnStoreError = StoreErrors.Add };
            configure?.Invoke(options);
            Session = new TokenSession(Refresh.RefreshAsync, store, options);
            Session.Changed += (_, _) => Changes++;
        }

        public SessionTestClock Clock { get; }

        public FakeTokenStore Store => StoreOrNull ?? throw new InvalidOperationException("The session has no store.");

        public FakeRefresh Refresh { get; } = new();

        public List<Exception> StoreErrors { get; } = [];

        public TokenSession Session { get; }

        public int Changes { get; private set; }

        private FakeTokenStore? StoreOrNull { get; }

        /// <summary>
        /// Creates a response whose tokens are named after a number: <c>access-1</c> and <c>refresh-1</c>.
        /// </summary>
        public static TokenResponse Token(int number, int? lifetimeSeconds = 3600, bool withRefreshToken = true)
        {
            return new TokenResponse(
                "access-" + number,
                "Bearer",
                lifetimeSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null,
                withRefreshToken ? "refresh-" + number : null);
        }

        /// <summary>
        /// Creates another session, as a second process or the next run of the application has it, on the same store and clock.
        /// </summary>
        public TokenSessionHarness Another()
        {
            return new TokenSessionHarness(Clock, Store);
        }

        /// <summary>
        /// Refreshes the tokens in another session on the same store, as a second process does.
        /// </summary>
        /// <param name="number">The number of the new tokens.</param>
        public async Task RefreshElsewhereAsync(int number)
        {
            var other = Another();
            other.Refresh.Answer(Token(number));
            await other.Session.ReplaceAccessTokenAsync(StoredToken.Deserialize(Store.Value, out _)!.AccessToken);
        }
    }
}
