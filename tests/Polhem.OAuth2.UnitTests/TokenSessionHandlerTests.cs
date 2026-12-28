using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
#if NET
using System.Net.Http.Json;
#endif

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests where <see cref="TokenSessionHandler"/> sends the access token, and when it repeats a request (ADR-016).
    /// </summary>
    public class TokenSessionHandlerTests
    {
        private const string Api = "https://api.example.com";

        [Theory]
        [DisplayName("The token goes to an allowed origin, whatever the case of the host and the way the port is written")]
        [InlineData("https://api.example.com/items?id=1")]
        [InlineData("https://API.example.com:443/")]
        [InlineData("https://other.example.com:8443/")]
        public async Task Send_AllowedOrigin_AddsToken(string address)
        {
            var (test, handler, client) = await StartAsync();
            handler.Respond(HttpStatusCode.OK, "{}");

            using var response = await client.GetAsync(address);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("Bearer access-1", Assert.Single(handler.Requests).Authorization!.ToString());
            Assert.Empty(test.Refresh.Sent);
        }

        [Theory]
        [DisplayName("A request to any other origin throws before it is sent")]
        [InlineData("http://api.example.com/")]
        [InlineData("https://api.example.com:8443/")]
        [InlineData("https://example.com/")]
        [InlineData("https://sub.api.example.com/")]
        [InlineData("https://api.example.com.evil.example/")]
        [InlineData("https://api.example.com@evil.example/")]
        [InlineData("https://api.example.com./")]
        [InlineData("https://xn--pi-7ka.example.com/")]
        public async Task Send_OtherOrigin_Throws(string address)
        {
            var (_, handler, client) = await StartAsync();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAsync(address));

            Assert.Empty(handler.Requests);
            Assert.DoesNotContain("access-1", exception.ToString());
        }

        [Fact]
        [DisplayName("An Authorization header of the request is replaced")]
        public async Task Send_AuthorizationHeader_IsReplaced()
        {
            var (_, handler, client) = await StartAsync();
            handler.Respond(HttpStatusCode.OK, "{}");
            using var request = new HttpRequestMessage(HttpMethod.Get, Api);
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", "other");

            await client.SendAsync(request);

            Assert.Equal("Bearer access-1", Assert.Single(handler.Requests).Authorization!.ToString());
        }

        public static TheoryData<string> RepeatableContents =>
#if NET
            ["none", "bytes", "text", "form", "multipart", "json", "memory"];
#else
            ["none", "bytes", "text", "form", "multipart"];
#endif

        [Theory]
        [DisplayName("After a 401 the token is refreshed and the request is sent once more with the same body")]
        [MemberData(nameof(RepeatableContents))]
        public async Task Send_Unauthorized_RefreshesAndRepeats(string kind)
        {
            var (test, handler, client) = await StartAsync();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            handler.Respond(HttpStatusCode.Unauthorized, "first").Respond(HttpStatusCode.OK, "second");
            using var request = new HttpRequestMessage(HttpMethod.Post, Api) { Content = CreateContent(kind) };

            using var response = await client.SendAsync(request);

            Assert.Equal("second", await response.Content.ReadAsStringAsync());
            Assert.Equal(["Bearer access-1", "Bearer access-2"], handler.Requests.Select(sent => sent.Authorization!.ToString()));
            Assert.Equal(handler.Requests[0].Body, handler.Requests[1].Body);
            Assert.Equal(kind == "none", handler.Requests[0].Body is null);
        }

        [Theory]
        [DisplayName("A body that can be read only once is not repeated, but the token is refreshed for the next request")]
        [InlineData("stream")]
        [InlineData("multipart with stream")]
        public async Task Send_UnauthorizedStream_RefreshesAndReturns401(string kind)
        {
            var (test, handler, client) = await StartAsync();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            handler.Respond(HttpStatusCode.Unauthorized, "first").Respond(HttpStatusCode.OK, "second");

            using var response = await client.PostAsync(Api, CreateContent(kind));

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("first", await response.Content.ReadAsStringAsync());
            Assert.Single(handler.Requests);
            await client.GetAsync(Api);
            Assert.Equal("Bearer access-2", handler.Requests[1].Authorization!.ToString());
        }

        [Fact]
        [DisplayName("A second 401 is returned, and the user stays signed in")]
        public async Task Send_UnauthorizedTwice_Returns401()
        {
            var (test, handler, client) = await StartAsync();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            handler.Respond(HttpStatusCode.Unauthorized, "first").Respond(HttpStatusCode.Unauthorized, "second");

            using var response = await client.GetAsync(Api);

            Assert.Equal("second", await response.Content.ReadAsStringAsync());
            Assert.Equal(2, handler.Requests.Count);
            Assert.True(await test.Session.IsSignedInAsync());
        }

        [Fact]
        [DisplayName("A token that is less than a minute old is not refreshed after a 401")]
        public async Task Send_UnauthorizedNewToken_DoesNotRefresh()
        {
            var (test, handler, client) = await StartAsync();
            await test.Session.StartAsync(TokenSessionHarness.Token(5));
            test.Clock.Advance(TimeSpan.FromSeconds(59));
            handler.Respond(HttpStatusCode.Unauthorized, "first");

            using (var response = await client.GetAsync(Api))
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Empty(test.Refresh.Sent);

            test.Clock.Advance(TimeSpan.FromSeconds(1));
            test.Refresh.Answer(TokenSessionHarness.Token(6));
            handler.Respond(HttpStatusCode.Unauthorized, "first").Respond(HttpStatusCode.OK, "second");
            using var repeated = await client.GetAsync(Api);
            Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
        }

        [Fact]
        [DisplayName("Without a refresh token a 401 is returned, and the user stays signed in")]
        public async Task Send_UnauthorizedNoRefreshToken_Returns401()
        {
            var (test, handler, client) = await StartAsync();
            await test.Session.StartAsync(TokenSessionHarness.Token(1, withRefreshToken: false));
            test.Clock.Advance(TimeSpan.FromMinutes(10));
            handler.Respond(HttpStatusCode.Unauthorized, "first");

            using var response = await client.GetAsync(Api);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.True(await test.Session.IsSignedInAsync());
        }

        [Fact]
        [DisplayName("When the refresh after a 401 fails, its exception tells a lost connection from an ended sign-in")]
        public async Task Send_UnauthorizedRefreshFails_Throws()
        {
            var (test, handler, client) = await StartAsync();
            test.Refresh.Fail(new HttpRequestException()).Fail(new OAuth2Exception("Refused.", "invalid_grant", null));
            handler.Respond(HttpStatusCode.Unauthorized, "first").Respond(HttpStatusCode.Unauthorized, "second");

            await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(Api));
            Assert.True(await test.Session.IsSignedInAsync());
            await Assert.ThrowsAsync<SignInRequiredException>(() => client.GetAsync(Api));
            Assert.False(await test.Session.IsSignedInAsync());
            await Assert.ThrowsAsync<SignInRequiredException>(() => client.GetAsync(Api));
            Assert.Equal(2, handler.Requests.Count);
        }

        [Fact]
        [DisplayName("A request of one user is not repeated with the token of the next")]
        public async Task Send_OtherUserSignsInMeanwhile_IsNotRepeated()
        {
            var (test, handler, client) = await StartAsync();
            Task? signIn = null;
            handler.Respond(HttpStatusCode.Unauthorized, "first", () => signIn = test.Session.StartAsync(TokenSessionHarness.Token(7)));

            using var response = await client.PostAsync(Api, new StringContent("note of the first user"));

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Single(handler.Requests);
            await signIn!;
            Assert.Equal("access-7", await test.Session.GetAccessTokenAsync());
        }

        [Theory]
        [DisplayName("A request that waits for a token is not sent as somebody who signs in meanwhile, here or in another process")]
        [InlineData(false)]
        [InlineData(true)]
        public async Task Send_OtherUserSignsInDuringRefresh_IsNotSent(bool inOtherProcess)
        {
            var (test, handler, client) = await StartAsync();
            test.Clock.Advance(TimeSpan.FromHours(1));
            var refresh = test.Refresh.Hold();
            var call = client.PostAsync(Api, new StringContent("note of the first user"));
            await test.Refresh.Started.WithTimeout();

            await (inOtherProcess ? test.Another() : test).Session.StartAsync(TokenSessionHarness.Token(7));
            refresh.SetResult(TokenSessionHarness.Token(2));

            await Assert.ThrowsAsync<SignInRequiredException>(() => call.WithTimeout());
            Assert.Empty(handler.Requests);
            handler.Respond(HttpStatusCode.OK, "accepted");
            using var response = await client.GetAsync(Api);
            Assert.Equal("access-7", Assert.Single(handler.Requests).Authorization!.Parameter);
        }

        [Fact]
        [DisplayName("Parallel requests that are refused share one refresh, also when the clock was set back")]
        public async Task Send_ManyUnauthorized_RefreshOnce()
        {
            var (test, handler, client) = await StartAsync();
            test.Clock.Advance(TimeSpan.FromHours(-1));
            var refresh = test.Refresh.Hold();
            for (int i = 0; i < 3; i++)
                handler.Respond(HttpStatusCode.Unauthorized, "refused");
            for (int i = 0; i < 3; i++)
                handler.Respond(HttpStatusCode.OK, "accepted");

            var calls = Enumerable.Range(0, 3).Select(_ => client.GetAsync(Api)).ToArray();
            await test.Refresh.Started.WithTimeout();
            refresh.SetResult(TokenSessionHarness.Token(2));

            foreach (var response in await Task.WhenAll(calls).WithTimeout())
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                response.Dispose();
            }
            Assert.Equal(["refresh-1"], test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("When a refresh brings the refused token again, the request is not repeated")]
        public async Task Send_RefreshReturnsSameToken_Returns401()
        {
            var (test, handler, client) = await StartAsync();
            test.Refresh.Answer(TokenSessionHarness.Token(1));
            handler.Respond(HttpStatusCode.Unauthorized, "first");

            using var response = await client.GetAsync(Api);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Single(handler.Requests);
        }

        [Theory]
        [DisplayName("A 401 to a request that the inner handler redirected is returned without a refresh")]
        [InlineData("https://evil.example/", false)]
        [InlineData("https://api.example.com/elsewhere", false)]
        [InlineData("https://api.example.com/", true)]
        public async Task Send_UnauthorizedAfterRedirect_IsNotRepeated(string target, bool becomesGet)
        {
            var (test, handler, client) = await StartAsync(new RedirectingHandler(new Uri(target), becomesGet));
            handler.Respond(HttpStatusCode.Unauthorized, "first");

            using var response = await client.PostAsync(Api, new StringContent("body"));

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Single(handler.Requests);
            Assert.Empty(test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("Repeating a redirected request from outside the handler does not send the token to the other host")]
        public async Task Send_RedirectedRequestSentAgain_Throws()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, "{}");
            using var invoker = new HttpMessageInvoker(new TokenSessionHandler(test.Session, [new Uri(Api)]) { InnerHandler = handler });
            using var request = new HttpRequestMessage(HttpMethod.Get, Api);
            await invoker.SendAsync(request, CancellationToken.None);

            request.RequestUri = new Uri("https://evil.example/");
            await Assert.ThrowsAsync<InvalidOperationException>(() => invoker.SendAsync(request, CancellationToken.None));

            Assert.Single(handler.Requests);
        }

#if NET
        [Fact]
        [DisplayName("A synchronous request throws instead of being sent without the token")]
        public async Task Send_Synchronous_Throws()
        {
            var (_, handler, client) = await StartAsync();
            using var request = new HttpRequestMessage(HttpMethod.Get, Api);

            Assert.Throws<NotSupportedException>(() => client.Send(request));

            Assert.Empty(handler.Requests);
        }
#endif

        [Theory]
        [DisplayName("An allowed origin must be an https origin and nothing more")]
        [InlineData("http://api.example.com")]
        [InlineData("https://api.example.com/v1")]
        [InlineData("https://api.example.com/?a=b")]
        [InlineData("https://api.example.com/#part")]
        [InlineData("https://user@api.example.com")]
        [InlineData("/relative")]
        public void Constructor_InvalidOrigin_Throws(string origin)
        {
            var session = new TokenSession(Unused);

            Assert.Throws<ArgumentException>(() => new TokenSessionHandler(session, [new Uri(origin, UriKind.RelativeOrAbsolute)]));
        }

        [Fact]
        [DisplayName("The session and at least one origin are required")]
        public void Constructor_MissingArguments_Throws()
        {
            var session = new TokenSession(Unused);

            Assert.Throws<ArgumentNullException>(() => new TokenSessionHandler(null!, [new Uri(Api)]));
            Assert.Throws<ArgumentNullException>(() => new TokenSessionHandler(session, null!));
            Assert.Throws<ArgumentException>(() => new TokenSessionHandler(session, []));
            Assert.Throws<ArgumentException>(() => new TokenSessionHandler(session, [null!]));
        }

        private static Task<TokenResponse> Unused(string refreshToken, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("No refresh is expected.");
        }

        private static async Task<(TokenSessionHarness Test, StubHttpMessageHandler Handler, HttpClient Client)> StartAsync(DelegatingHandler? between = null)
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            // A token that has just been issued is not refreshed after a 401.
            test.Clock.Advance(TimeSpan.FromMinutes(10));
            var stub = new StubHttpMessageHandler();
            HttpMessageHandler inner = stub;
            if (between is not null)
            {
                between.InnerHandler = stub;
                inner = between;
            }
            var handler = new TokenSessionHandler(test.Session, [new Uri(Api), new Uri("https://other.example.com:8443")]) { InnerHandler = inner };
            return (test, stub, new HttpClient(handler));
        }

        private static HttpContent? CreateContent(string kind)
        {
            return kind switch
            {
                "none" => null,
                "bytes" => new ByteArrayContent([65, 66]),
                "text" => new StringContent("text"),
                "form" => new FormUrlEncodedContent(new Dictionary<string, string> { ["a"] = "b" }),
                "multipart" => new MultipartFormDataContent("boundary") { { new StringContent("text"), "a" } },
                "stream" => new StreamContent(new MemoryStream([65, 66])),
                "multipart with stream" => new MultipartFormDataContent("boundary") { { new StringContent("text"), "a" }, { new StreamContent(new MemoryStream([65])), "b" } },
#if NET
                "json" => JsonContent.Create(new[] { 1, 2 }),
                "memory" => new ReadOnlyMemoryContent(new byte[] { 65, 66 }),
#endif
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
        }

        /// <summary>
        /// Changes the request the way a platform handler does when it follows a redirect.
        /// </summary>
        private sealed class RedirectingHandler(Uri target, bool becomesGet) : DelegatingHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                request.RequestUri = target;
                request.Headers.Authorization = null;
                if (becomesGet)
                {
                    request.Method = HttpMethod.Get;
                    request.Content = null;
                }
                return base.SendAsync(request, cancellationToken);
            }
        }
    }
}
