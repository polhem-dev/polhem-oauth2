using System.Runtime.Versioning;

namespace Polhem.OAuth2.Wasm
{
    /// <summary>
    /// Opens the authorization URL in a popup window of the browser, for <see cref="AppOAuth2Client"/> in an application
    /// that runs on WebAssembly in the browser and has no back end.
    /// </summary>
    /// <remarks>
    /// Pass <see cref="AuthenticateAsync"/> to the constructor of <see cref="AppOAuth2Client"/>. The client makes the
    /// authorization request, checks the state, exchanges the authorization code with PKCE and reads the user, so the
    /// popup works with the options of any provider that the client accepts. The provider must accept a public client in
    /// the browser: the code exchange carries no client secret, and its token endpoint must allow cross-origin requests.
    /// <para>
    /// The redirect URI is the callback page of this package on the application's own https origin. The package ships it
    /// as <c>_content/Polhem.OAuth2.Wasm/callback.html</c>, together with <c>callback.js</c>, which the page loads. Register
    /// that URL with the provider, or copy both files to another path of the same origin and register that.
    /// </para>
    /// </remarks>
    [SupportedOSPlatform("browser")]
    public static class BrowserPopup
    {
        /// <summary>
        /// Opens the authorization URL in a popup and waits for the callback page to hand back the URL it was redirected to.
        /// </summary>
        /// <param name="authorizationUri">The authorization URL.</param>
        /// <param name="redirectUri">The redirect URI: the address of the callback page.</param>
        /// <param name="cancellationToken">Closes the popup and cancels the sign-in.</param>
        /// <returns>The URL that the callback page received, with its query and fragment.</returns>
        /// <remarks>
        /// IMPORTANT: Browsers block a popup that a page opens without a recent click of the user. Call
        /// <see cref="AppOAuth2Client.SignInAsync"/> or <see cref="AppOAuth2Client.AuthorizeAsync"/> from the click handler,
        /// before anything that awaits: the client opens the popup before its own first await. When the browser blocks it,
        /// this method throws <see cref="PopupBlockedException"/>, which the client returns as a failed result. Ask the user
        /// to click again.
        /// <para>
        /// When the user closes the popup, the method throws <see cref="OperationCanceledException"/>, which the client also
        /// returns as a failed result. A provider page that sets <c>Cross-Origin-Opener-Policy</c> to cut the popup off from
        /// this page would make it look closed while the user is still signing in; the providers tested do not.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="authorizationUri"/> or <paramref name="redirectUri"/> is null.</exception>
        /// <exception cref="PopupBlockedException">The browser blocked the popup.</exception>
        /// <exception cref="OperationCanceledException">The user closed the popup, or the token was canceled.</exception>
        public static Task<Uri> AuthenticateAsync(Uri authorizationUri, Uri redirectUri, CancellationToken cancellationToken)
        {
            return PopupSignIn.AuthenticateAsync(BrowserPopupWindow.Open, authorizationUri, redirectUri, cancellationToken);
        }
    }
}
