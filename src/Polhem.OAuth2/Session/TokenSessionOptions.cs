namespace Polhem.OAuth2
{
    /// <summary>
    /// The settings of a <see cref="TokenSession"/>.
    /// </summary>
    public sealed class TokenSessionOptions
    {
        /// <summary>
        /// Gets or sets how long before its expiration an access token is refreshed. The default is 5 minutes.
        /// </summary>
        /// <remarks>
        /// The session uses at most half the lifetime of the token, so that a token with a short lifetime is not refreshed for every
        /// request.
        /// </remarks>
        public TimeSpan RefreshBeforeExpiration { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>
        /// Gets or sets a function that recognizes further errors of the provider that mean that the refresh token is no longer
        /// valid, or null.
        /// </summary>
        /// <remarks>
        /// The session recognizes <c>invalid_grant</c>, and <c>bad_refresh_token</c> of GitHub. For these errors, and for those the
        /// function returns true for, it deletes the tokens and throws <see cref="SignInRequiredException"/>. Leave out errors that
        /// a wrong setting causes, such as <c>invalid_client</c>: they would sign out every user until the setting is corrected.
        /// GitHub answers <c>incorrect_client_credentials</c> to an application that sends no client secret, which has to add that code.
        /// </remarks>
        public Func<OAuth2Exception, bool>? IsSignInRequired { get; set; }

        /// <summary>
        /// Gets or sets a function that receives the exceptions of the <see cref="ITokenStore"/> that no caller gets, or null.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The main one is a store that fails to keep refreshed tokens. The caller gets the new access token all the same, and the
        /// session keeps working, but after a restart the user may have to sign in again. An exception that a method of the session
        /// throws is not reported here.
        /// </para>
        /// <para>
        /// The function can run on any thread. It must not throw, and it must not block until a method of the session completes: that
        /// method may wait for the function.
        /// </para>
        /// </remarks>
        public Action<Exception>? OnStoreError { get; set; }

        /// <summary>
        /// Gets or sets the function that revokes a token, usually the <c>RevokeTokenAsync</c> method of the client, or null when
        /// <see cref="TokenSession.RevokeAndSignOutAsync"/> is not used.
        /// </summary>
        /// <remarks>
        /// IMPORTANT: Revoking one token of Google removes everything that the user granted to the whole Google Cloud project. See
        /// <see cref="OAuth2Client.RevokeTokenAsync"/>.
        /// </remarks>
        public Func<string, TokenKind, CancellationToken, Task>? Revoke { get; set; }

        /// <summary>
        /// Gets or sets the clock. Replace it in a test, to let a token expire without waiting.
        /// </summary>
        public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
    }
}
