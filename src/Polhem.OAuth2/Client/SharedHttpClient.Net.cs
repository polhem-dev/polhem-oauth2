namespace Polhem.OAuth2
{
    internal static partial class SharedHttpClient
    {
        internal static partial HttpMessageHandler CreateHandler()
        {
            return CreateHandler(BrowserRuntime.IsCurrent);
        }

        /// <summary>
        /// Creates the handler for the browser or for any other platform.
        /// </summary>
        /// <param name="browser">Whether the process runs on WebAssembly in a browser.</param>
        /// <returns>A new handler.</returns>
        internal static HttpMessageHandler CreateHandler(bool browser)
        {
            // SocketsHttpHandler does not run in the browser. HttpClientHandler sends through the browser's fetch there, and
            // the browser manages its own connections, so there is no connection lifetime to set.
            if (browser)
                return new HttpClientHandler { AllowAutoRedirect = false };

            // A pooled connection is replaced after five minutes, so that a long-running process follows DNS changes of the
            // provider host names. The value is written here instead of in a static field, whose initializer might run after
            // the one in the other part of this class.
            return new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AllowAutoRedirect = false };
        }

        internal static partial void UseEndpoint(string endpoint)
        {
            // The handler replaces its pooled connections itself.
        }
    }
}
