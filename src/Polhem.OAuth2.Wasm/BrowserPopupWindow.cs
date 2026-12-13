using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Polhem.OAuth2.Wasm
{
    /// <summary>
    /// A popup window of the browser, driven by the JavaScript module <c>popup.js</c> of this package.
    /// </summary>
    /// <remarks>
    /// Unit tests cannot run it, because it needs a browser: the steps around it are in <see cref="PopupSignIn"/>, which they
    /// test, and the manual check in <c>maintainers/browser-sign-in-check.md</c> covers it in a browser.
    /// </remarks>
    [SupportedOSPlatform("browser")]
    [ExcludeFromCodeCoverage(Justification = "Runs only in a browser; covered by the manual browser check.")]
    internal sealed partial class BrowserPopupWindow : IPopupWindow
    {
        private const string ModuleName = "Polhem.OAuth2.Wasm";

        // The path is relative to the _framework folder that the runtime loads from, so it also holds for an application
        // served under a sub-path.
        private const string ModulePath = "../_content/Polhem.OAuth2.Wasm/popup.js";

        private static Task<JSObject>? s_module;

        private readonly JSObject _popup;
        private JSObject? _session;
        private bool _closed;

        private BrowserPopupWindow(JSObject popup)
        {
            _popup = popup;
        }

        /// <summary>
        /// Opens an empty popup. It is navigated to the provider once the module listens for the callback, so that a
        /// provider that redirects at once cannot answer before anyone listens.
        /// </summary>
        /// <returns>The popup, or null when the browser blocked it.</returns>
        public static IPopupWindow? Open()
        {
            JSObject? popup = OpenWindow(string.Empty, "_blank", "popup,width=500,height=650");
            return popup is null ? null : new BrowserPopupWindow(popup);
        }

        /// <inheritdoc/>
        public async Task<string?> NavigateAsync(Uri authorizationUri, Uri redirectUri)
        {
            await LoadModuleAsync().ConfigureAwait(false);
            if (_closed)
            {
                // Close was called while the module loaded, when it could not close the popup yet.
                ClosePopup(_popup);
                return null;
            }

            _session = Begin(_popup, authorizationUri.AbsoluteUri);

            // IMPORTANT: The handle of the popup is released before the popup leaves this origin. Releasing it reads a
            // property of the window, which the browser refuses with a SecurityError once the window shows the provider's
            // page, and the sign-in would never complete. From here on only the module holds the popup.
            _popup.Dispose();
            Navigate(_session, redirectUri.AbsoluteUri);
            return await Wait(_session).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public void Close()
        {
            if (_closed)
                return;
            _closed = true;
            if (_session is not null)
                Abort(_session);
            else if (s_module is { IsCompletedSuccessfully: true })
                ClosePopup(_popup);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _session?.Dispose();
            if (!_popup.IsDisposed)
                _popup.Dispose();
        }

        private static Task<JSObject> LoadModuleAsync()
        {
            return s_module ??= JSHost.ImportAsync(ModuleName, ModulePath);
        }

        [JSImport("globalThis.open")]
        private static partial JSObject? OpenWindow(string url, string target, string features);

        [JSImport("begin", ModuleName)]
        private static partial JSObject Begin(JSObject popup, string authorizationUrl);

        [JSImport("navigate", ModuleName)]
        private static partial void Navigate(JSObject session, string redirectUrl);

        [JSImport("wait", ModuleName)]
        [return: JSMarshalAs<JSType.Promise<JSType.String>>]
        private static partial Task<string?> Wait(JSObject session);

        [JSImport("abort", ModuleName)]
        private static partial void Abort(JSObject session);

        [JSImport("close", ModuleName)]
        private static partial void ClosePopup(JSObject popup);
    }
}
