namespace Polhem.OAuth2
{
    /// <summary>
    /// What another process did to the store that a <see cref="TokenSession"/> uses.
    /// </summary>
    internal enum StoreChange
    {
        /// <summary>
        /// The sign-in is the same. Its tokens may be newer.
        /// </summary>
        None,

        /// <summary>
        /// The store no longer has tokens that can be read.
        /// </summary>
        SignedOut,

        /// <summary>
        /// The store has the tokens of another sign-in, possibly of another user.
        /// </summary>
        OtherSignIn
    }
}
