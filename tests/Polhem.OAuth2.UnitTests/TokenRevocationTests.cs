using System.ComponentModel;
using System.Net;
using System.Text;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests <c>RevokeTokenAsync</c> of the four clients (RFC 7009, ADR-015).
    /// </summary>
    public class TokenRevocationTests
    {
        private const string Token = "secret-token-value";
        private const string RedirectUri = "https://app.example.com/callback";

        [Theory]
        [DisplayName("The standard request names the token, its kind and the client, and nothing of it is in the address")]
        [InlineData(TokenKind.RefreshToken, "refresh_token")]
        [InlineData(TokenKind.AccessToken, "access_token")]
        public async Task RevokeTokenAsync_StandardProvider_SendsTokenAndHint(TokenKind kind, string hint)
        {
            var handler = Success();
            var client = new OAuth2Client(TestOptions.Create("Google", RedirectUri, "secret"), handler.CreateClient());

            await client.RevokeTokenAsync(Token, kind);

            var request = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://oauth2.googleapis.com/revoke", request.Uri.AbsoluteUri);
            Assert.Equal(Token, request.FormValue("token"));
            Assert.Equal(hint, request.FormValue("token_type_hint"));
            Assert.Equal("client-id", request.FormValue("client_id"));
            Assert.Equal("secret", request.FormValue("client_secret"));
            Assert.StartsWith("Polhem.OAuth2/", request.Header("User-Agent"), StringComparison.Ordinal);
        }

        [Theory]
        [DisplayName("LINE gets the token in a parameter named after its kind, and no standard parameter")]
        [InlineData(TokenKind.RefreshToken, "refresh_token", "access_token")]
        [InlineData(TokenKind.AccessToken, "access_token", "refresh_token")]
        public async Task RevokeTokenAsync_Line_UsesOwnParameters(TokenKind kind, string used, string other)
        {
            var handler = Success();
            var client = new OAuth2Client(TestOptions.Create("LINE", RedirectUri, "secret"), handler.CreateClient());

            await client.RevokeTokenAsync(Token, kind);

            var request = Assert.Single(handler.Requests);
            Assert.Equal("https://api.line.me/oauth2/v2.1/revoke", request.Uri.AbsoluteUri);
            Assert.Equal(Token, request.FormValue(used));
            Assert.Null(request.FormValue(other));
            Assert.Null(request.FormValue("token"));
            Assert.Null(request.FormValue("token_type_hint"));
            Assert.Equal("client-id", request.FormValue("client_id"));
            Assert.Equal("secret", request.FormValue("client_secret"));
        }

        [Fact]
        [DisplayName("Apple gets the client secret that the library signs")]
        public async Task RevokeTokenAsync_Apple_SendsSignedSecret()
        {
            using var key = new TestAppleKey();
            var handler = Success();
            var options = new AppleOAuth2Options
            {
                ClientId = "com.example.web",
                ClientSecret = "ignored",
                RedirectUri = RedirectUri,
                TeamId = "TEAM123456",
                KeyId = "KEY1234567",
                PrivateKey = key.Pem
            };

            await new OAuth2Client(options, handler.CreateClient()).RevokeTokenAsync(Token, TokenKind.RefreshToken);

            var request = Assert.Single(handler.Requests);
            Assert.Equal("https://appleid.apple.com/auth/revoke", request.Uri.AbsoluteUri);
            Assert.Equal(Token, request.FormValue("token"));
            Assert.Equal("com.example.web", request.FormValue("client_id"));
            Assert.Equal(3, request.FormValue("client_secret")!.Split('.').Length);
        }

        [Fact]
        [DisplayName("With ClientSecretBasic the credentials are in the header and not in the body")]
        public async Task RevokeTokenAsync_ClientSecretBasic_SendsBasicHeader()
        {
            var handler = Success();
            var options = TestOptions.Create("Okta", RedirectUri, "secret");
            options.ClientAuthentication = ClientAuthenticationMethod.ClientSecretBasic;

            await new OAuth2Client(options, handler.CreateClient()).RevokeTokenAsync(Token, TokenKind.RefreshToken);

            var request = Assert.Single(handler.Requests);
            Assert.Equal("client-id:secret", Encoding.UTF8.GetString(Convert.FromBase64String(request.Authorization!.Parameter!)));
            Assert.Null(request.FormValue("client_id"));
            Assert.Null(request.FormValue("client_secret"));
            Assert.Equal(Token, request.FormValue("token"));
        }

        [Theory]
        [DisplayName("A public client sends a client secret that is set only to a provider that requires one")]
        [InlineData("Google", true)]
        [InlineData("LINE", true)]
        [InlineData("Auth0", false)]
        [InlineData("Okta", false)]
        public async Task RevokeTokenAsync_PublicClients_FollowProvider(string providerName, bool sendsSecret)
        {
            var handler = Success().Respond(HttpStatusCode.OK, string.Empty).Respond(HttpStatusCode.OK, string.Empty);
            var http = handler.CreateClient();
            var loopback = new LoopbackOAuth2Client(TestOptions.Create(providerName, "http://127.0.0.1:0/callback", "secret"), http);
            var app = new AppOAuth2Client(TestOptions.Create(providerName, "com.example.app:/callback", "secret"), (_, _, _) => throw new InvalidOperationException(), http);
            var deviceOptions = TestOptions.Create(providerName, string.Empty, "secret");
            deviceOptions.DeviceAuthorizationEndpoint = new Uri(new Uri(deviceOptions.TokenEndpoint), "/device").AbsoluteUri;
            var device = new DeviceOAuth2Client(deviceOptions, http);

            await loopback.RevokeTokenAsync(Token, TokenKind.RefreshToken);
            await app.RevokeTokenAsync(Token, TokenKind.RefreshToken);
            await device.RevokeTokenAsync(Token, TokenKind.RefreshToken);

            Assert.Equal(3, handler.Requests.Count);
            Assert.All(handler.Requests, request =>
            {
                Assert.Equal(Token, request.FormValue(providerName == "LINE" ? "refresh_token" : "token"));
                Assert.Equal("client-id", request.FormValue("client_id"));
                Assert.Equal(sendsSecret ? "secret" : null, request.FormValue("client_secret"));
            });
        }

        [Fact]
        [DisplayName("A custom OAuth2 provider revokes at the endpoint that the options name, on any host and with its query")]
        public async Task RevokeTokenAsync_CustomProvider_UsesEndpointOfOptions()
        {
            var handler = Success();
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.RevocationEndpoint = "https://revoke.example.net/v1?tenant=a";

            await new OAuth2Client(options, handler.CreateClient()).RevokeTokenAsync(Token, TokenKind.RefreshToken);

            Assert.Equal("https://revoke.example.net/v1?tenant=a", Assert.Single(handler.Requests).Uri.AbsoluteUri);
        }

        [Theory]
        [DisplayName("A provider without a revocation endpoint reports NotSupportedException through the task, and sends nothing")]
        [InlineData("Facebook")]
        [InlineData("Azure")]
        [InlineData("GitHub")]
        [InlineData("OpenID Connect")]
        [InlineData("Example")]
        public async Task RevokeTokenAsync_NoEndpoint_ThrowsNotSupportedException(string providerName)
        {
            var handler = new StubHttpMessageHandler();
            var options = providerName == "Example" ? TestOptions.CreateOAuth2(RedirectUri) : TestOptions.Create(providerName, RedirectUri);

            var client = new OAuth2Client(options, handler.CreateClient());

            Task revocation = client.RevokeTokenAsync(Token, TokenKind.RefreshToken);

            var exception = await Assert.ThrowsAsync<NotSupportedException>(() => revocation);
            Assert.Contains(client.ProviderName, exception.Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("A built-in provider whose token endpoint was moved does not send the token to the public provider")]
        public async Task RevokeTokenAsync_EndpointsOnTwoHosts_ThrowsInvalidOperationException()
        {
            var handler = new StubHttpMessageHandler();
            var options = TestOptions.Create("Google", RedirectUri, "secret");
            options.TokenEndpoint = "https://proxy.example.com/token";
            var client = new OAuth2Client(options, handler.CreateClient());

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => client.RevokeTokenAsync(Token, TokenKind.RefreshToken));

            Assert.Contains(nameof(OAuth2OptionsBase.RevocationEndpoint), exception.Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }

        [Theory]
        [DisplayName("A success status completes the task when the body names no error")]
        [InlineData(200, "")]
        [InlineData(200, "<html>")]
        [InlineData(200, "{}")]
        [InlineData(200, "[]")]
        [InlineData(200, """{"error":null}""")]
        [InlineData(200, """{"error":""}""")]
        [InlineData(204, "")]
        public async Task RevokeTokenAsync_SuccessStatus_Completes(int status, string body)
        {
            var handler = new StubHttpMessageHandler().Respond((HttpStatusCode)status, body);

            await CreateClient(handler).RevokeTokenAsync(Token, TokenKind.RefreshToken);

            Assert.Single(handler.Requests);
        }

        [Theory]
        [DisplayName("The code invalid_token with status 400 or a success status completes the task, because the token is already invalid")]
        [InlineData(400)]
        [InlineData(200)]
        public async Task RevokeTokenAsync_InvalidToken_Completes(int status)
        {
            var handler = new StubHttpMessageHandler().Respond((HttpStatusCode)status, """{"error":"invalid_token","error_description":"Token expired or revoked"}""");

            await CreateClient(handler).RevokeTokenAsync(Token, TokenKind.RefreshToken);

            Assert.Single(handler.Requests);
        }

        [Theory]
        [DisplayName("Any other code of the provider throws OAuth2Exception, also one that may mean an invalid token")]
        [InlineData(200, "invalid_client")]
        [InlineData(200, "server_error")]
        [InlineData(400, "invalid_request")]
        [InlineData(400, "unsupported_token_type")]
        [InlineData(401, "invalid_client")]
        [InlineData(401, "invalid_token")]
        [InlineData(429, "invalid_token")]
        [InlineData(500, "invalid_token")]
        [InlineData(403, "unauthorized_client")]
        [InlineData(500, "server_error")]
        public async Task RevokeTokenAsync_OtherCode_ThrowsOAuth2Exception(int status, string code)
        {
            var handler = new StubHttpMessageHandler().Respond((HttpStatusCode)status, $$"""{"error":"{{code}}","error_description":"about {{Token}}"}""");

            var exception = await Assert.ThrowsAsync<OAuth2Exception>(() => CreateClient(handler).RevokeTokenAsync(Token, TokenKind.RefreshToken));

            Assert.Equal(code, exception.Error);
            AssertNoSecret(exception);
            Assert.Single(handler.Requests);
        }

        [Theory]
        [DisplayName("Status 503, and an unsuccessful status without a code, throw HttpRequestException and are not repeated")]
        [InlineData(503, "")]
        [InlineData(503, """{"error":"invalid_token"}""")]
        [InlineData(503, """{"error":"temporarily_unavailable"}""")]
        [InlineData(302, "")]
        [InlineData(400, "{}")]
        [InlineData(400, """{"error":"\ud800"}""")]
        [InlineData(404, "<html>")]
        [InlineData(500, "")]
        public async Task RevokeTokenAsync_NoCodeOrUnavailable_ThrowsHttpRequestException(int status, string body)
        {
            var handler = new StubHttpMessageHandler().Respond((HttpStatusCode)status, body);

            var exception = await Assert.ThrowsAsync<HttpRequestException>(() => CreateClient(handler).RevokeTokenAsync(Token, TokenKind.RefreshToken));

            Assert.Contains($"{status}", exception.Message, StringComparison.Ordinal);
            AssertNoSecret(exception);
            Assert.Single(handler.Requests);
        }

        [Fact]
        [DisplayName("A failed connection throws HttpRequestException, also when .NET for Android reports it as WebException")]
        public async Task RevokeTokenAsync_ConnectionFails_ThrowsHttpRequestException()
        {
            var handler = new StubHttpMessageHandler().Fail(new HttpRequestException("offline")).Fail(new WebException("connection reset"));
            var client = CreateClient(handler);

            AssertNoSecret(await Assert.ThrowsAsync<HttpRequestException>(() => client.RevokeTokenAsync(Token, TokenKind.RefreshToken)));
            AssertNoSecret(await Assert.ThrowsAsync<HttpRequestException>(() => client.RevokeTokenAsync(Token, TokenKind.RefreshToken)));
        }

        [Fact]
        [DisplayName("A timeout and a cancellation by the caller throw OperationCanceledException")]
        public async Task RevokeTokenAsync_TimeoutOrCanceled_ThrowsOperationCanceledException()
        {
            var handler = new StubHttpMessageHandler().Hang().Hang();
            var http = handler.CreateClient();
            http.Timeout = TimeSpan.FromMilliseconds(100);
            using var cancellation = new CancellationTokenSource();

            AssertNoSecret(await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateClient(http).RevokeTokenAsync(Token, TokenKind.RefreshToken).WithTimeout()));

            Task revocation = CreateClient(handler).RevokeTokenAsync(Token, TokenKind.RefreshToken, cancellation.Token);
            cancellation.Cancel();
            AssertNoSecret(await Assert.ThrowsAnyAsync<OperationCanceledException>(() => revocation.WithTimeout()));
        }

        [Fact]
        [DisplayName("A missing token and an undefined kind are refused before a request")]
        public async Task RevokeTokenAsync_InvalidArguments_Throw()
        {
            var handler = new StubHttpMessageHandler();
            var client = CreateClient(handler);

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.RevokeTokenAsync(null!, TokenKind.RefreshToken));
            await Assert.ThrowsAsync<ArgumentException>(() => client.RevokeTokenAsync(string.Empty, TokenKind.RefreshToken));
            AssertNoSecret(await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.RevokeTokenAsync(Token, (TokenKind)2)));
            Assert.Empty(handler.Requests);
        }

        private static StubHttpMessageHandler Success()
        {
            return new StubHttpMessageHandler().Respond(HttpStatusCode.OK, string.Empty);
        }

        private static OAuth2Client CreateClient(StubHttpMessageHandler handler)
        {
            return CreateClient(handler.CreateClient());
        }

        private static OAuth2Client CreateClient(HttpClient httpClient)
        {
            return new OAuth2Client(TestOptions.Create("Google", RedirectUri, "client-secret-value"), httpClient);
        }

        // The text of an exception has its message, those of its inner exceptions and the stack trace.
        private static void AssertNoSecret(Exception exception)
        {
            Assert.DoesNotContain(Token, exception.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("client-secret-value", exception.ToString(), StringComparison.Ordinal);
        }
    }
}
