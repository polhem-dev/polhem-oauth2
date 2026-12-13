using System.Runtime.InteropServices;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Tells whether the library runs on WebAssembly in a browser, where requests go through the browser's <c>fetch</c>.
    /// </summary>
    internal static class BrowserRuntime
    {
        /// <summary>
        /// Gets a value indicating whether the current process runs on WebAssembly in a browser.
        /// </summary>
        /// <remarks>
        /// This is the check that <c>OperatingSystem.IsBrowser</c> makes on .NET, written so that netstandard2.0, which lacks
        /// that method, compiles it too.
        /// </remarks>
        public static bool IsCurrent { get; } = RuntimeInformation.IsOSPlatform(OSPlatform.Create("BROWSER"));
    }
}
