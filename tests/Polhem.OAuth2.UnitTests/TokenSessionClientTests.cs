using System.ComponentModel;
using System.Net;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests that the methods of every client fit a <see cref="TokenSession"/> as they are, also for a custom provider (ADR-016).
    /// </summary>
    public class TokenSessionClientTests
    {
        private const string RedirectUri = "https://app.example.com/callback";

        public static TheoryData<string> Clients => ["web", "loopback", "app", "device"];

        [Theory]
        [DisplayName("A session refreshes and revokes through each client, with a custom provider")]
        [MemberData(nameof(Clients))]
        public async Task Session_CustomProvider_RefreshesAndRevokes(string client)
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access-2","token_type":"bearer","expires_in":3600,"refresh_token":"refresh-2"}""")
                .Respond(HttpStatusCode.OK, string.Empty);
            var options = TestOptions.CreateOAuth2(client == "loopback" ? "http://127.0.0.1/callback" : RedirectUri);
            options.RevocationEndpoint = "https://oauth2.example.com/revoke";
            options.DeviceAuthorizationEndpoint = "https://oauth2.example.com/device";
            var clock = new SessionTestClock();
            var store = new FakeTokenStore();
            var session = Create(client, options, handler.CreateClient(), clock, store);
            await session.StartAsync(TokenSessionHarness.Token(1));
            clock.Advance(TimeSpan.FromHours(2));

            Assert.Equal("access-2", await session.GetAccessTokenAsync());
            await session.RevokeAndSignOutAsync();

            Assert.Equal(2, handler.Requests.Count);
            Assert.Equal("https://oauth2.example.com/token", handler.Requests[0].Uri.AbsoluteUri);
            Assert.Equal("refresh-1", handler.Requests[0].FormValue("refresh_token"));
            Assert.Equal("https://oauth2.example.com/revoke", handler.Requests[1].Uri.AbsoluteUri);
            Assert.Equal("refresh-2", handler.Requests[1].FormValue("token"));
            Assert.Null(store.Value);
        }

        [Theory]
        [DisplayName("GitHub reports a refresh token that is no longer valid with status 200, and the session ends the sign-in")]
        [InlineData("bad_refresh_token", true)]
        [InlineData("incorrect_client_credentials", false)]
        public async Task Session_GitHubError_EndsSignInOnlyForRefreshToken(string code, bool ends)
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, $$"""{"error":"{{code}}","error_description":"Details."}""");
            var clock = new SessionTestClock();
            var client = new DeviceOAuth2Client(TestOptions.Create("GitHub", string.Empty), handler.CreateClient());
            var session = new TokenSession(client.RefreshTokenAsync, options: new TokenSessionOptions { TimeProvider = clock });
            await session.StartAsync(TokenSessionHarness.Token(1));
            clock.Advance(TimeSpan.FromHours(2));

            var exception = await Assert.ThrowsAnyAsync<OAuth2Exception>(() => session.GetAccessTokenAsync());

            Assert.Equal(code, exception.Error);
            Assert.Equal(ends, exception is SignInRequiredException);
            Assert.Equal(!ends, await session.IsSignedInAsync());
        }

        private static TokenSession Create(string client, OAuth2Options options, HttpClient httpClient, SessionTestClock clock, ITokenStore store)
        {
            Func<string, CancellationToken, Task<TokenResponse>> refresh;
            Func<string, TokenKind, CancellationToken, Task> revoke;
            switch (client)
            {
                case "web":
                    var web = new OAuth2Client(options, httpClient);
                    (refresh, revoke) = (web.RefreshTokenAsync, web.RevokeTokenAsync);
                    break;
                case "loopback":
                    var loopback = new LoopbackOAuth2Client(options, httpClient);
                    (refresh, revoke) = (loopback.RefreshTokenAsync, loopback.RevokeTokenAsync);
                    break;
                case "app":
                    var app = new AppOAuth2Client(options, (_, _, _) => throw new InvalidOperationException(), httpClient);
                    (refresh, revoke) = (app.RefreshTokenAsync, app.RevokeTokenAsync);
                    break;
                default:
                    var device = new DeviceOAuth2Client(options, httpClient);
                    (refresh, revoke) = (device.RefreshTokenAsync, device.RevokeTokenAsync);
                    break;
            }
            return new TokenSession(refresh, store, new TokenSessionOptions { TimeProvider = clock, Revoke = revoke });
        }
    }
}
