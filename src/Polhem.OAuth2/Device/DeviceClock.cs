namespace Polhem.OAuth2
{
    /// <summary>
    /// The time that <see cref="DeviceOAuth2Client"/> reads and waits with, which a test replaces.
    /// </summary>
    internal class DeviceClock
    {
        /// <summary>
        /// Gets the clock of the system.
        /// </summary>
        public static DeviceClock System { get; } = new DeviceClock();

        /// <summary>
        /// Gets the current time.
        /// </summary>
        public virtual DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

        /// <summary>
        /// Waits for a time span.
        /// </summary>
        /// <param name="delay">The time to wait.</param>
        /// <param name="cancellationToken">Ends the wait early.</param>
        /// <returns>A task that completes after the time span.</returns>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public virtual Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            return Task.Delay(delay, cancellationToken);
        }
    }
}
