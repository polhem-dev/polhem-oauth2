namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// A device code that the fake provider issued, with the state of its sign-in.
    /// </summary>
    internal sealed class FakeDeviceCode(string clientId, string userCode, DateTimeOffset expiresAt)
    {
        private int _polls;

        public string ClientId { get; } = clientId;

        public string UserCode { get; } = userCode;

        public DateTimeOffset ExpiresAt { get; } = expiresAt;

        /// <summary>
        /// Gets or sets a value indicating whether the verification page was opened with the code.
        /// </summary>
        public bool IsVisited { get; set; }

        /// <summary>
        /// Counts a poll and returns its number, starting at 1.
        /// </summary>
        public int CountPoll()
        {
            return Interlocked.Increment(ref _polls);
        }
    }
}
