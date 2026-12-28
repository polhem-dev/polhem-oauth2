namespace Polhem.OAuth2
{
    /// <summary>
    /// The answer of the token endpoint to one poll with a device code: the tokens, or the error that the provider reports.
    /// </summary>
    internal sealed class DeviceTokenResponse
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DeviceTokenResponse"/> class with tokens.
        /// </summary>
        /// <param name="token">The tokens.</param>
        public DeviceTokenResponse(TokenResponse token)
        {
            Token = token;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="DeviceTokenResponse"/> class with an error.
        /// </summary>
        /// <param name="error">The error.</param>
        /// <param name="interval">The new interval in the response, or null when it has none.</param>
        /// <param name="isServerError">Whether the status code is 500 or higher.</param>
        public DeviceTokenResponse(OAuth2Exception error, TimeSpan? interval, bool isServerError)
        {
            Error = error;
            Interval = interval;
            IsServerError = isServerError;
        }

        /// <summary>
        /// Gets the tokens, or null when the response is an error.
        /// </summary>
        public TokenResponse? Token { get; }

        /// <summary>
        /// Gets the error, or null when the response has tokens.
        /// </summary>
        public OAuth2Exception? Error { get; }

        /// <summary>
        /// Gets the new interval that GitHub sends with <c>slow_down</c>, or null.
        /// </summary>
        public TimeSpan? Interval { get; }

        /// <summary>
        /// Gets a value indicating whether the status code of an error is 500 or higher.
        /// </summary>
        public bool IsServerError { get; }
    }
}
