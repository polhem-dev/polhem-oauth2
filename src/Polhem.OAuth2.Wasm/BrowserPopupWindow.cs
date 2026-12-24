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
        private static int s_imports;

        private readonly JSObject _popup;
        private JSObject? _module;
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
            _module = await LoadModuleAsync().ConfigureAwait(false);
            if (_closed)
                return null;

            using (JSObject begin = GetFunction(_module, "begin"))
                _session = ApplyForObject(begin, _module, [_popup, authorizationUri.AbsoluteUri]);

            // IMPORTANT: The handle of the popup is released before the popup leaves this origin. Releasing it reads a
            // property of the window, which the browser refuses with a SecurityError once the window shows the provider's
            // page, and the sign-in would never complete. From here on only the module holds the popup.
            _popup.Dispose();
            using (JSObject navigate = GetFunction(_module, "navigate"))
                Apply(navigate, _module, [_session, redirectUri.AbsoluteUri]);
            using JSObject wait = GetFunction(_module, "wait");
            return await ApplyForStringAsync(wait, _module, [_session]).ConfigureAwait(false);
        }

        /// <inheritdoc/>
        public void Close()
        {
            if (_closed)
                return;
            _closed = true;
            if (_module is not null && _session is not null)
            {
                using JSObject abort = GetFunction(_module, "abort");
                Apply(abort, _module, [_session]);
            }
            else
            {
                // The popup's own method, not the module's, because the module may have failed to load.
                using JSObject close = GetFunction(_popup, "close");
                Apply(close, _popup, []);
            }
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
            // The runtime keeps the outcome of an import under the name of the module, a failure included, so an import
            // that failed is tried again under a new name. `JSImport` takes only a constant module name, which is why the
            // functions of the module are called through `Reflect.apply`.
            if (s_module is null or { IsFaulted: true } or { IsCanceled: true })
                s_module = JSHost.ImportAsync($"{ModuleName}#{++s_imports}", ModulePath);
            return s_module;
        }

        private static JSObject GetFunction(JSObject target, string name)
        {
            return target.GetPropertyAsJSObject(name)
                ?? throw new InvalidOperationException($"The JavaScript function {name} was not found.");
        }

        [JSImport("globalThis.open")]
        private static partial JSObject? OpenWindow(string url, string target, string features);

        [JSImport("globalThis.Reflect.apply")]
        private static partial void Apply(
            JSObject function, JSObject target, [JSMarshalAs<JSType.Array<JSType.Any>>] object?[] arguments);

        [JSImport("globalThis.Reflect.apply")]
        private static partial JSObject ApplyForObject(
            JSObject function, JSObject target, [JSMarshalAs<JSType.Array<JSType.Any>>] object?[] arguments);

        [JSImport("globalThis.Reflect.apply")]
        [return: JSMarshalAs<JSType.Promise<JSType.String>>]
        private static partial Task<string?> ApplyForStringAsync(
            JSObject function, JSObject target, [JSMarshalAs<JSType.Array<JSType.Any>>] object?[] arguments);
    }
}
