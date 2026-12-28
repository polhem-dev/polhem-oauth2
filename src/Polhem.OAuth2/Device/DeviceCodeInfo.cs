namespace Polhem.OAuth2
{
    /// <summary>
    /// What an application shows the user of a sign-in with <see cref="DeviceOAuth2Client"/>: the code to enter, and the address
    /// to enter it at.
    /// </summary>
    /// <remarks>
    /// The secret code that the client polls the provider with, the <c>device_code</c> of RFC 8628, is not part of it.
    /// </remarks>
    public sealed class DeviceCodeInfo
    {
        internal DeviceCodeInfo(string userCode, Uri verificationUri, Uri? verificationUriComplete, DateTimeOffset expiresAt)
        {
            UserCode = userCode;
            VerificationUri = verificationUri;
            VerificationUriComplete = verificationUriComplete;
            ExpiresAt = expiresAt;
        }

        /// <summary>
        /// Gets the code that the user enters at <see cref="VerificationUri"/>. Show it as the provider wrote it.
        /// </summary>
        public string UserCode { get; }

        /// <summary>
        /// Gets the address that the user opens in a browser, on this device or on another one. It is an absolute https URI.
        /// </summary>
        public Uri VerificationUri { get; }

        /// <summary>
        /// Gets the address that already contains the code, for a link or a QR code, or null when the provider returned none that
        /// is an absolute https URI.
        /// </summary>
        /// <remarks>
        /// Show <see cref="UserCode"/> next to it, so that the user can compare it with the code on the page of the provider
        /// (RFC 8628, section 3.3.1).
        /// </remarks>
        public Uri? VerificationUriComplete { get; }

        /// <summary>
        /// Gets the time the code expires, by the clock of this device. The sign-in then fails with a
        /// <see cref="TimeoutException"/>.
        /// </summary>
        public DateTimeOffset ExpiresAt { get; }
    }
}
