namespace Polhem.OAuth2
{
    /// <summary>
    /// What the text of an <see cref="ITokenStore"/> is.
    /// </summary>
    internal enum StoredTextKind
    {
        /// <summary>
        /// There is no text.
        /// </summary>
        None,

        /// <summary>
        /// The text has tokens.
        /// </summary>
        Tokens,

        /// <summary>
        /// A later version of the library wrote the text. It is left alone until the next sign-in.
        /// </summary>
        LaterVersion,

        /// <summary>
        /// No version of the library writes such a text. It can be the first half of one.
        /// </summary>
        Damaged
    }
}
