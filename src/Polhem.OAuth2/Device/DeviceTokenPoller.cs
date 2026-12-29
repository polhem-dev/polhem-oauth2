using System.Text.Json;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Polls the token endpoint until the user has approved a sign-in, declined it, or let its code expire (RFC 8628,
    /// sections 3.4 and 3.5).
    /// </summary>
    internal sealed class DeviceTokenPoller
    {
        private static readonly TimeSpan s_slowDownStep = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan s_maxBackOff = TimeSpan.FromSeconds(60);

        // A long wait is split, because a timer does not advance while the device sleeps on some platforms, and the clock is
        // read again after each part.
        private static readonly TimeSpan s_maxDelay = TimeSpan.FromSeconds(60);

        private readonly DeviceClock _clock;
        private readonly Func<CancellationToken, Task<DeviceTokenResponse>> _pollAsync;
        private readonly DateTimeOffset _expiresAt;
        private TimeSpan _interval;

        /// <summary>
        /// Initializes a new instance of the <see cref="DeviceTokenPoller"/> class.
        /// </summary>
        /// <param name="clock">The clock to wait with.</param>
        /// <param name="pollAsync">Sends one request to the token endpoint.</param>
        /// <param name="interval">The time to wait before each poll, longer than zero.</param>
        /// <param name="expiresAt">The time the code expires.</param>
        public DeviceTokenPoller(
            DeviceClock clock, Func<CancellationToken, Task<DeviceTokenResponse>> pollAsync, TimeSpan interval, DateTimeOffset expiresAt)
        {
            _clock = clock;
            _pollAsync = pollAsync;
            _interval = interval;
            _expiresAt = expiresAt;
        }

        /// <summary>
        /// Polls until the provider returns tokens or an error that ends the sign-in.
        /// </summary>
        /// <param name="cancellationToken">Ends the polling.</param>
        /// <returns>The tokens.</returns>
        /// <remarks>
        /// Only the error code decides, not the status code: providers answer a pending sign-in with 200, 400, 403 or 428, and
        /// <c>slow_down</c> also with 429. While the provider cannot be reached, answers with something else than JSON, or reports
        /// a server error, each wait is twice as long as the one before, up to a minute; the next answer restores the interval.
        /// </remarks>
        /// <exception cref="OAuth2Exception">The user declined, or the provider reports another error that ends the sign-in.</exception>
        /// <exception cref="TimeoutException">The code expired.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public async Task<TokenResponse> RunAsync(CancellationToken cancellationToken)
        {
            TimeSpan wait = _interval;
            Exception? lastFailure = null;
            while (true)
            {
                await WaitAsync(wait, lastFailure, cancellationToken).ConfigureAwait(false);
                lastFailure = null;
                try
                {
                    DeviceTokenResponse response = await _pollAsync(cancellationToken).ConfigureAwait(false);
                    if (response.Token is { } token)
                        return token;
                    if (!ContinuesAfter(response))
                        lastFailure = response.Error;
                }
                catch (Exception ex) when (IsTransient(ex, cancellationToken))
                {
                    lastFailure = ex;
                }
                wait = lastFailure is null ? _interval : Max(_interval, Min(wait + wait, s_maxBackOff));
            }
        }

        // Returns true when the provider answered that the user has not finished yet, false when the server failed for now, and
        // throws when the sign-in is over.
        private bool ContinuesAfter(DeviceTokenResponse response)
        {
            OAuth2Exception error = response.Error!;
            switch (error.Error)
            {
                case "authorization_pending":
                    return true;
                case "slow_down":
                    _interval = Max(_interval + s_slowDownStep, response.Interval ?? TimeSpan.Zero);
                    return true;
                case "expired_token":
                    throw CreateExpiredException(error);
                default:
                    return response.IsServerError ? false : throw error;
            }
        }

        // The end of the code is read from the clock instead of adding up the waits, because the application can be suspended
        // while it waits, as it is on iOS while the user enters the code in the browser of the same device.
        private async Task WaitAsync(TimeSpan wait, Exception? lastFailure, CancellationToken cancellationToken)
        {
            while (true)
            {
                TimeSpan lifetime = _expiresAt - _clock.UtcNow;
                if (lifetime <= TimeSpan.Zero)
                    throw CreateExpiredException(lastFailure);
                if (wait <= TimeSpan.Zero)
                    return;

                TimeSpan delay = RoundUpToMilliseconds(Min(Min(wait, lifetime), s_maxDelay));
                await _clock.DelayAsync(delay, cancellationToken).ConfigureAwait(false);
                wait -= delay;
            }
        }

        // `Task.Delay` drops the part of a time below a millisecond. Without the rounding, a shorter wait would end at once and still
        // count as time that passed, so the client would spin and poll sooner than the interval.
        private static TimeSpan RoundUpToMilliseconds(TimeSpan time)
        {
            long remainder = time.Ticks % TimeSpan.TicksPerMillisecond;
            return remainder == 0 ? time : TimeSpan.FromTicks(time.Ticks - remainder + TimeSpan.TicksPerMillisecond);
        }

        private static bool IsTransient(Exception exception, CancellationToken cancellationToken)
        {
            return exception is HttpRequestException or JsonException
                || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);
        }

        private static TimeoutException CreateExpiredException(Exception? innerException)
        {
            return new TimeoutException("The code expired before the sign-in was approved.", innerException);
        }

        private static TimeSpan Min(TimeSpan first, TimeSpan second)
        {
            return first < second ? first : second;
        }

        private static TimeSpan Max(TimeSpan first, TimeSpan second)
        {
            return first > second ? first : second;
        }
    }
}
