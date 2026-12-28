namespace Polhem.OAuth2
{
    /// <summary>
    /// The response of the device authorization endpoint (RFC 8628, section 3.2).
    /// </summary>
    internal sealed class DeviceAuthorization
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DeviceAuthorization"/> class.
        /// </summary>
        /// <param name="deviceCode">The secret code that the token endpoint is polled with.</param>
        /// <param name="userCode">The code that the user enters.</param>
        /// <param name="verificationUri">The address that the user opens.</param>
        /// <param name="verificationUriComplete">The address that contains the code, or null.</param>
        /// <param name="lifetime">How long the codes are valid.</param>
        /// <param name="interval">The time to wait between two polls.</param>
        public DeviceAuthorization(
            string deviceCode, string userCode, Uri verificationUri, Uri? verificationUriComplete, TimeSpan lifetime, TimeSpan interval)
        {
            DeviceCode = deviceCode;
            UserCode = userCode;
            VerificationUri = verificationUri;
            VerificationUriComplete = verificationUriComplete;
            Lifetime = lifetime;
            Interval = interval;
        }

        /// <summary>
        /// Gets the secret code that the token endpoint is polled with. Whoever has it receives the tokens of the sign-in, so it
        /// stays out of <see cref="DeviceCodeInfo"/> and of exception messages.
        /// </summary>
        public string DeviceCode { get; }

        /// <summary>
        /// Gets the code that the user enters.
        /// </summary>
        public string UserCode { get; }

        /// <summary>
        /// Gets the address that the user opens, an absolute https URI.
        /// </summary>
        public Uri VerificationUri { get; }

        /// <summary>
        /// Gets the address that contains the code, an absolute https URI, or null.
        /// </summary>
        public Uri? VerificationUriComplete { get; }

        /// <summary>
        /// Gets how long the codes are valid.
        /// </summary>
        public TimeSpan Lifetime { get; }

        /// <summary>
        /// Gets the time to wait between two polls, which is longer than zero.
        /// </summary>
        public TimeSpan Interval { get; }
    }
}
