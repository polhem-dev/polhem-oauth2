using System.ComponentModel;

namespace Polhem.OAuth2.UnitTests
{
    public class LibraryUserAgentTests
    {
        [Fact]
        [DisplayName("In a browser the library adds no User-Agent, which would make every cross-origin request to a provider need a preflight")]
        public void AddTo_InBrowser_AddsNoUserAgent()
        {
            using var httpClient = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://provider.example.com/token");

            LibraryUserAgent.AddTo(httpClient, request, browser: true);

            Assert.False(request.Headers.Contains("User-Agent"));
        }

        [Fact]
        [DisplayName("Outside a browser the library names itself in the User-Agent")]
        public void AddTo_OutsideBrowser_AddsLibraryProduct()
        {
            using var httpClient = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://provider.example.com/token");

            LibraryUserAgent.AddTo(httpClient, request, browser: false);

            Assert.StartsWith("Polhem.OAuth2", request.Headers.UserAgent.ToString(), StringComparison.Ordinal);
        }
    }
}
