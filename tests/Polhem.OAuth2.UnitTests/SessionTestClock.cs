namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// A clock that a test moves, so that tokens expire without waiting.
    /// </summary>
    internal sealed class SessionTestClock : TimeProvider
    {
        private readonly object _gate = new();
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _now;
            }
        }

        public void Advance(TimeSpan time)
        {
            lock (_gate)
            {
                _now += time;
            }
        }
    }
}
