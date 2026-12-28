namespace Polhem.OAuth2
{
    /// <summary>
    /// The kind of a token that <see cref="OAuth2Client.RevokeTokenAsync"/> revokes.
    /// </summary>
    public enum TokenKind
    {
        /// <summary>
        /// A refresh token, <see cref="TokenResponse.RefreshToken"/>.
        /// </summary>
        RefreshToken = 0,

        /// <summary>
        /// An access token, <see cref="TokenResponse.AccessToken"/>.
        /// </summary>
        AccessToken = 1
    }
}
