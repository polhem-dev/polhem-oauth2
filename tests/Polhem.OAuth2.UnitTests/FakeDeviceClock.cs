namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// A clock that moves only when the client waits, so that a sign-in with a device code is tested without waiting.
    /// </summary>
    internal sealed class FakeDeviceClock : DeviceClock
    {
        private DateTimeOffset _now = Start;

        public static DateTimeOffset Start { get; } = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset UtcNow => _now;

        /// <summary>
        /// Gets the time since the start, in seconds.
        /// </summary>
        public double Seconds => (_now - Start).TotalSeconds;

        /// <summary>
        /// Gets or sets an action that runs at the start of each wait, with the seconds since the start.
        /// </summary>
        public Action<double>? OnDelay { get; set; }

        /// <summary>
        /// Gets or sets whether a wait drops the part of its time below a millisecond, as the timer of the system does. Such a wait
        /// still takes a moment.
        /// </summary>
        public bool WaitsWholeMilliseconds { get; set; }

        /// <summary>
        /// Gets the number of waits.
        /// </summary>
        public int Delays { get; private set; }

        /// <summary>
        /// Moves the time on without a wait, as when the device was suspended.
        /// </summary>
        public void Advance(TimeSpan time)
        {
            _now += time;
        }

        public override Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            OnDelay?.Invoke(Seconds);
            cancellationToken.ThrowIfCancellationRequested();
            Assert.InRange(delay, TimeSpan.FromTicks(1), TimeSpan.FromDays(1));
            Delays++;
            if (WaitsWholeMilliseconds)
                delay = TimeSpan.FromTicks(Math.Max(1, delay.Ticks - delay.Ticks % TimeSpan.TicksPerMillisecond));
            _now += delay;
            return Task.CompletedTask;
        }
    }
}
