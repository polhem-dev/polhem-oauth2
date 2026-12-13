namespace Polhem.OAuth2.Wasm
{
    /// <summary>
    /// The steps of <see cref="BrowserPopup.AuthenticateAsync"/>, apart from the browser.
    /// </summary>
    internal static class PopupSignIn
    {
        /// <summary>
        /// Opens a popup synchronously, then waits for the callback.
        /// </summary>
        /// <param name="open">Opens an empty popup, or returns null when the browser blocks it.</param>
        /// <param name="authorizationUri">The authorization URL.</param>
        /// <param name="redirectUri">The address of the callback page.</param>
        /// <param name="cancellationToken">Closes the popup and cancels the sign-in.</param>
        /// <returns>The URL that the callback page received.</returns>
        public static Task<Uri> AuthenticateAsync(
            Func<IPopupWindow?> open, Uri authorizationUri, Uri redirectUri, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(authorizationUri);
            ArgumentNullException.ThrowIfNull(redirectUri);
            cancellationToken.ThrowIfCancellationRequested();

            // WARNING: The popup opens here, before the first await. A browser only lets a page open a popup shortly after
            // a click of the user, and an await can push the call past that moment.
            IPopupWindow window = open() ?? throw new PopupBlockedException();
            return WaitAsync(window, authorizationUri, redirectUri, cancellationToken);
        }

        private static async Task<Uri> WaitAsync(
            IPopupWindow window, Uri authorizationUri, Uri redirectUri, CancellationToken cancellationToken)
        {
            using (window)
            using (cancellationToken.Register(window.Close))
            {
                try
                {
                    string? callback = await window.NavigateAsync(authorizationUri, redirectUri).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    return callback is null
                        ? throw new OperationCanceledException("The user closed the sign-in window.")
                        : new Uri(callback);
                }
                finally
                {
                    window.Close();
                }
            }
        }
    }
}
