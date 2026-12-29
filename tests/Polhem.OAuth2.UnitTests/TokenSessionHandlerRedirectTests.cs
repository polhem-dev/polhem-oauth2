using System.ComponentModel;
using System.Net;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests <see cref="TokenSessionHandler"/> on the handler of the platform, against servers on two origins. On Windows the tests also
    /// run on .NET Framework, whose handler follows redirects with code of its own (ADR-016).
    /// </summary>
    public class TokenSessionHandlerRedirectTests
    {
        [Theory]
        [DisplayName("A redirect to another host or port does not take the access token along")]
        [InlineData("302 Found", "GET", "localhost")]
        [InlineData("302 Found", "GET", "127.0.0.1")]
        [InlineData("307 Temporary Redirect", "POST", "localhost")]
        [InlineData("307 Temporary Redirect", "POST", "127.0.0.1")]
        public async Task Redirect_OtherOrigin_DoesNotSendToken(string status, string method, string otherHost)
        {
            using var other = new TestHttpsServer(_ => "200 OK");
            using var api = new TestHttpsServer(_ => status + "\r\nLocation: " + other.GetUri(otherHost, "/target").AbsoluteUri);
            var test = await StartAsync();
            using var client = CreateClient(test, api);
            using var request = CreateRequest(method, api);

            using var response = await client.SendAsync(request).WithTimeout();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("Bearer access-1", Assert.Single(api.Requests).Authorization);
            Assert.Null(Assert.Single(other.Requests).Authorization);
        }

        [Theory]
        [DisplayName("A 401 from the host of a redirect starts no refresh, and the request is not sent there with a new token")]
        [InlineData("302 Found", "GET", "localhost")]
        [InlineData("302 Found", "GET", "127.0.0.1")]
        [InlineData("307 Temporary Redirect", "POST", "localhost")]
        public async Task Redirect_OtherOriginAnswers401_DoesNotRepeat(string status, string method, string otherHost)
        {
            using var other = new TestHttpsServer(_ => "401 Unauthorized");
            using var api = new TestHttpsServer(_ => status + "\r\nLocation: " + other.GetUri(otherHost, "/target").AbsoluteUri);
            var test = await StartAsync();
            using var client = CreateClient(test, api);
            using var request = CreateRequest(method, api);

            using var response = await client.SendAsync(request).WithTimeout();

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Single(api.Requests);
            Assert.Null(Assert.Single(other.Requests).Authorization);
            Assert.Empty(test.Refresh.Sent);
        }

        [Theory]
        [DisplayName("The platform sends the same request a second time, with its body and the new token")]
        [InlineData("GET", "")]
        [InlineData("POST", "body")]
        public async Task Unauthorized_IsRepeatedOnPlatform(string method, string body)
        {
            using var api = new TestHttpsServer(request => request.Authorization == "Bearer access-2" ? "200 OK" : "401 Unauthorized\r\nWWW-Authenticate: Bearer");
            var test = await StartAsync();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            using var client = CreateClient(test, api);
            using var request = CreateRequest(method, api);

            using var response = await client.SendAsync(request).WithTimeout();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(["Bearer access-1", "Bearer access-2"], api.Requests.Select(received => received.Authorization));
            Assert.All(api.Requests, received => Assert.Equal((method, body), (received.Method, received.Body)));
        }

        private static async Task<TokenSessionHarness> StartAsync()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(TimeSpan.FromMinutes(10));
            return test;
        }

        private static HttpClient CreateClient(TokenSessionHarness test, TestHttpsServer api)
        {
            return new HttpClient(new TokenSessionHandler(test.Session, [api.Origin]) { InnerHandler = TestHttpsServer.CreateHandler() });
        }

        private static HttpRequestMessage CreateRequest(string method, TestHttpsServer api)
        {
            return new HttpRequestMessage(new HttpMethod(method), api.GetUri("127.0.0.1", "/start"))
            {
                Content = method == "POST" ? new StringContent("body") : null
            };
        }
    }
}
