namespace Polhem.OAuth2
{
    /// <summary>
    /// How a renewal of the tokens of a <see cref="TokenSession"/> ended. Every caller that waited for it reads the same instance.
    /// </summary>
    internal sealed class TokenRenewal
    {
        private TokenRenewal(StoredToken? token, Exception? failure, bool isTemporary, bool isSuperseded)
        {
            Token = token;
            Failure = failure;
            IsTemporary = isTemporary;
            IsSuperseded = isSuperseded;
        }

        /// <summary>
        /// Gets the tokens, or null after a failure. A renewal that was superseded has them when the provider had already issued new
        /// ones, which <see cref="TokenSession.RevokeAndSignOutAsync"/> revokes.
        /// </summary>
        public StoredToken? Token { get; }

        /// <summary>
        /// Gets the exception for the callers, or null.
        /// </summary>
        public Exception? Failure { get; }

        /// <summary>
        /// Gets a value indicating whether a later attempt may succeed, so an access token that has not expired can still be used.
        /// </summary>
        public bool IsTemporary { get; }

        /// <summary>
        /// Gets a value indicating whether the user signed out or in while the renewal ran. Its result then does not apply.
        /// </summary>
        public bool IsSuperseded { get; }

        public static TokenRenewal Succeeded(StoredToken token) => new(token, failure: null, isTemporary: false, isSuperseded: false);

        public static TokenRenewal Superseded(StoredToken? token) => new(token, failure: null, isTemporary: false, isSuperseded: true);

        public static TokenRenewal Failed(Exception failure, bool isTemporary) => new(token: null, failure, isTemporary, isSuperseded: false);
    }
}
