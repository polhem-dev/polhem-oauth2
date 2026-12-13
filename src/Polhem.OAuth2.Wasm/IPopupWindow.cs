namespace Polhem.OAuth2.Wasm
{
    /// <summary>
    /// A popup window that <see cref="PopupSignIn"/> drives, so that its logic is tested without a browser.
    /// </summary>
    internal interface IPopupWindow : IDisposable
    {
        /// <summary>
        /// Starts listening for the callback page, then navigates the popup to the authorization URL.
        /// </summary>
        /// <param name="authorizationUri">The authorization URL.</param>
        /// <param name="redirectUri">The address of the callback page.</param>
        /// <returns>The URL that the callback page received, or null when the popup was closed first.</returns>
        Task<string?> NavigateAsync(Uri authorizationUri, Uri redirectUri);

        /// <summary>
        /// Closes the popup, which completes a pending <see cref="NavigateAsync"/> with null. Closing twice does nothing.
        /// </summary>
        void Close();
    }
}
