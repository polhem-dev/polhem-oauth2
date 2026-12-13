using System.Net.Http.Headers;
using System.Reflection;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The <c>User-Agent</c> product that names this library and its version in each request to a provider, except in a browser.
    /// </summary>
    internal static class LibraryUserAgent
    {
        private const string ProductName = "Polhem.OAuth2";

        private static readonly string? s_version = ReadVersion();

        /// <summary>
        /// Creates the product, <c>Polhem.OAuth2/&lt;version&gt;</c>, or the name alone when the assembly version cannot
        /// be written in the header.
        /// </summary>
        /// <returns>A new instance for one request.</returns>
        public static ProductInfoHeaderValue Create()
        {
            return new ProductInfoHeaderValue(ProductName, s_version);
        }

        /// <summary>
        /// Sends a request with an HTTP client after adding this library to its <c>User-Agent</c> header, after the products
        /// of the client's own <c>User-Agent</c>. In a browser the header is left as it is.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <param name="completionOption">
        /// When the task completes: after the whole response is read, the default, or after its headers, so that the caller
        /// can limit how much of the body it reads.
        /// </param>
        /// <returns>The response, which the caller disposes.</returns>
        /// <exception cref="HttpRequestException">The request failed.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public static Task<HttpResponseMessage> SendAsync(
            HttpClient httpClient, HttpRequestMessage request, CancellationToken cancellationToken,
            HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead)
        {
            AddTo(httpClient, request, BrowserRuntime.IsCurrent);
            return httpClient.SendAsync(request, completionOption, cancellationToken);
        }

        /// <summary>
        /// Adds this library to the <c>User-Agent</c> header of a request, after the products of the client's own
        /// <c>User-Agent</c>, except in a browser.
        /// </summary>
        /// <param name="httpClient">The HTTP client that sends the request.</param>
        /// <param name="request">The request.</param>
        /// <param name="browser">Whether the process runs on WebAssembly in a browser.</param>
        internal static void AddTo(HttpClient httpClient, HttpRequestMessage request, bool browser)
        {
            // In a browser the header is left out (ADR-012). It is not a CORS-safelisted header, so it would make every
            // cross-origin request to a provider need a preflight, which a provider is not obliged to allow. The browser
            // sends its own User-Agent.
            if (browser)
                return;

            // The header is set on the request rather than on the client, so that it also reaches a provider through an
            // HttpClient that the application passes in. The GitHub API refuses a request without it. A request header
            // replaces the default header of the client, so the application's own User-Agent comes first, as it was set:
            // a value added without validation is not a list of products, and would be lost by parsing it.
            string library = Create().ToString();
            request.Headers.TryAddWithoutValidation(
                "User-Agent",
                httpClient.DefaultRequestHeaders.TryGetValues("User-Agent", out var values) ? string.Join(" ", values) + " " + library : library);
        }

        // The informational version is the package version, followed by `+` and the commit when SourceLink adds it. The commit
        // is left out. A version that is not a valid HTTP token is dropped, because a malformed header would fail every request.
        private static string? ReadVersion()
        {
            var assembly = typeof(LibraryUserAgent).Assembly;
            string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString(3);
            if (version is null)
                return null;

            int metadata = version.IndexOf('+');
            if (metadata >= 0)
                version = version.Substring(0, metadata);
            return ProductHeaderValue.TryParse(ProductName + "/" + version, out _) ? version : null;
        }
    }
}
