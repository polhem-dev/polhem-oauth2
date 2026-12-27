using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Polhem.OAuth2.UnitTests
{
    public class OAuth2OptionsTests
    {
        private const string RedirectUri = "https://app.example.com/auth/callback";
        private const string TokenJson = """{"access_token":"access","token_type":"bearer"}""";
        private const string UserJson = """{"account_id":"a-1","display_name":"Ada"}""";

        [Fact]
        [DisplayName("The options request no scope, use PKCE and require no client secret by default")]
        public void Options_Defaults_RequestNoScope()
        {
            var options = new OAuth2Options();

            Assert.Empty(options.Scopes);
            Assert.Empty(options.ProviderName);
            Assert.Null(options.MapUser);
            Assert.Null(options.PrepareUserInfoRequest);
            Assert.False(options.RequiresClientSecret);
            Assert.True(options.UsePkce);
        }

        [Theory]
        [DisplayName("The provider name is required and cannot be the name of a dedicated provider in any case")]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData(null)]
        [InlineData("Google")]
        [InlineData("github")]
        [InlineData("line")]
        [InlineData(" Google ")]
        public void Constructor_InvalidProviderName_ThrowsArgumentException(string? providerName)
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.ProviderName = providerName!;

            var exception = Assert.Throws<ArgumentException>(() => new OAuth2Client(options));

            Assert.StartsWith(nameof(OAuth2Options.ProviderName), exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("The user mapping is required")]
        public void Constructor_NoMapUser_ThrowsArgumentException()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.MapUser = null;

            var exception = Assert.Throws<ArgumentException>(() => new OAuth2Client(options));

            Assert.StartsWith(nameof(OAuth2Options.MapUser), exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [DisplayName("Every endpoint is required and must be an absolute https URI without a fragment")]
        [InlineData("")]
        [InlineData("http://oauth2.example.com/path")]
        [InlineData("https://oauth2.example.com/path#fragment")]
        public void Constructor_InvalidEndpoint_ThrowsArgumentException(string endpoint)
        {
            var setters = new Dictionary<string, Action<OAuth2Options>>
            {
                [nameof(OAuth2OptionsBase.AuthorizationEndpoint)] = options => options.AuthorizationEndpoint = endpoint,
                [nameof(OAuth2OptionsBase.TokenEndpoint)] = options => options.TokenEndpoint = endpoint,
                [nameof(OAuth2OptionsBase.UserInfoEndpoint)] = options => options.UserInfoEndpoint = endpoint
            };
            foreach (var setter in setters)
            {
                var options = TestOptions.CreateOAuth2(RedirectUri);
                setter.Value(options);

                var exception = Assert.Throws<ArgumentException>(() => new OAuth2Client(options));

                Assert.StartsWith(setter.Key, exception.Message, StringComparison.Ordinal);
            }
        }

        [Fact]
        [DisplayName("Without scopes the authorization request has no scope parameter, and AuthorizationParameters still cannot set one")]
        public void CreateAuthorizationRequest_NoScopes_LeavesScopeOut()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.Scopes = [];

            string url = new OAuth2Client(options).CreateAuthorizationRequest().Url;

            Assert.DoesNotContain("scope", url, StringComparison.Ordinal);
            options.AuthorizationParameters["Scope"] = "admin";
            Assert.Throws<ArgumentException>(() => new OAuth2Client(options));
        }

        [Fact]
        [DisplayName("A scope list with another separator is sent as it is written in one element")]
        public void CreateAuthorizationRequest_CommaSeparatedScopes_SendsElementUnchanged()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.Scopes = ["read,profile"];

            string url = new OAuth2Client(options).CreateAuthorizationRequest().Url;

            Assert.Equal("read,profile", LoopbackTestHttp.GetQueryValue(url, "scope"));
        }

        [Fact]
        [DisplayName("The authorization request carries the state and the PKCE challenge")]
        public void CreateAuthorizationRequest_Defaults_SendsStateAndChallenge()
        {
            var request = new OAuth2Client(TestOptions.CreateOAuth2(RedirectUri)).CreateAuthorizationRequest();

            Assert.Equal(request.Pending.State, LoopbackTestHttp.GetQueryValue(request.Url, "state"));
            Assert.Equal(Pkce.GenerateCodeChallenge(request.Pending.CodeVerifier!), LoopbackTestHttp.GetQueryValue(request.Url, "code_challenge"));
        }

        [Fact]
        [DisplayName("A sign-in returns the mapped user under the provider name of the options, copied when the client is created")]
        public async Task CompleteAuthorizationAsync_Success_ReturnsMappedUser()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri, "secret");
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, UserJson);
            var client = new OAuth2Client(options, handler.CreateClient());
            options.ProviderName = "Changed";
            options.MapUser = _ => throw new InvalidOperationException("The copied mapping is used.");

            var result = await CompleteAsync(client);

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("Example", result.ProviderName);
            Assert.Equal("a-1", result.UserInfo.UserId);
            Assert.Equal("Ada", result.UserInfo.UserName);
            Assert.Equal(UserJson, result.UserInfo.RawJson);
            Assert.Equal("secret", handler.Requests[0].FormValue("client_secret"));
            Assert.Equal(HttpMethod.Get, handler.Requests[1].Method);
            Assert.Equal("https://api.example.com/account", handler.Requests[1].Uri.AbsoluteUri);
            Assert.Equal("Bearer access", handler.Requests[1].Authorization?.ToString());
        }

        [Fact]
        [DisplayName("The client secret is sent in the Basic header when the options ask for it")]
        public async Task CompleteAuthorizationAsync_ClientSecretBasic_SendsHeader()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri, "secret");
            options.ClientAuthentication = ClientAuthenticationMethod.ClientSecretBasic;
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, UserJson);

            await CompleteAsync(new OAuth2Client(options, handler.CreateClient()));

            string credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes("client-id:secret"));
            Assert.Equal("Basic " + credentials, handler.Requests[0].Authorization?.ToString());
            Assert.Null(handler.Requests[0].FormValue("client_secret"));
        }

        [Fact]
        [DisplayName("A callback with another state fails before any request is sent")]
        public async Task CompleteAuthorizationAsync_OtherState_FailsWithoutRequest()
        {
            var handler = new StubHttpMessageHandler();
            var client = new OAuth2Client(TestOptions.CreateOAuth2(RedirectUri), handler.CreateClient());

            var result = await client.CompleteAuthorizationAsync(
                new AuthorizationCallback("code", "forged", null, null), client.CreateAuthorizationRequest().Pending);

            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("A token type other than Bearer fails before the user information is requested")]
        public async Task CompleteAuthorizationAsync_OtherTokenType_Fails()
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, """{"access_token":"access","token_type":"mac"}""");

            var result = await CompleteAsync(new OAuth2Client(TestOptions.CreateOAuth2(RedirectUri), handler.CreateClient()));

            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Single(handler.Requests);
        }

        [Theory]
        [DisplayName("A mapping that returns no user, or a user whose ID is null, empty or white space, fails the sign-in with OAuth2Exception")]
        [InlineData(false, null)]
        [InlineData(true, null)]
        [InlineData(true, "")]
        [InlineData(true, "  ")]
        public async Task CompleteAuthorizationAsync_NoUserId_FailsWithOAuth2Exception(bool returnsUser, string? userId)
        {
            var result = await SignInWithMappingAsync(user => returnsUser ? new UserInfo(userId, "Ada", null, user.GetRawText()) : null!);

            Assert.False(result.IsSuccess);
            Assert.IsType<OAuth2Exception>(result.Exception);
        }

        [Theory]
        [DisplayName("An OAuth2Exception or a JsonException that the mapping throws becomes a failed result")]
        [InlineData(true)]
        [InlineData(false)]
        public async Task CompleteAuthorizationAsync_MappingThrowsExpectedException_ReturnsFailedResult(bool json)
        {
            Exception thrown = json ? new JsonException("Unexpected user.") : new OAuth2Exception("The account is suspended.");

            var result = await SignInWithMappingAsync(_ => throw thrown);

            Assert.Same(thrown, result.Exception);
        }

        [Fact]
        [DisplayName("Any other exception of the mapping, such as that of a missing field, propagates")]
        public async Task CompleteAuthorizationAsync_MappingReadsMissingField_Throws()
        {
            await Assert.ThrowsAsync<KeyNotFoundException>(
                () => SignInWithMappingAsync(user => new UserInfo(user.GetProperty("missing").GetString(), null, null, user.GetRawText())));
        }

        [Fact]
        [DisplayName("User information that is not a JSON object fails with JsonException without calling the mapping")]
        public async Task CompleteAuthorizationAsync_UserIsNotAnObject_FailsWithJsonException()
        {
            bool called = false;

            var result = await SignInWithMappingAsync(_ => { called = true; return new UserInfo("1", null, null, "{}"); }, "[]");

            Assert.IsType<JsonException>(result.Exception, exactMatch: false);
            Assert.False(called);
        }

        [Fact]
        [DisplayName("PrepareUserInfoRequest can add headers and send a POST request with a body")]
        public async Task PrepareUserInfoRequest_HeadersAndPost_AreSent()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.PrepareUserInfoRequest = request =>
            {
                request.Method = HttpMethod.Post;
                request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                request.Headers.Add("X-Api-Version", "2");
            };
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, UserJson);

            var result = await CompleteAsync(new OAuth2Client(options, handler.CreateClient()));

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            var request = handler.Requests[1];
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("{}", request.Body);
            Assert.Equal("2", request.Header("X-Api-Version"));
            Assert.Equal("Bearer access", request.Authorization?.ToString());
        }

        [Theory]
        [DisplayName("PrepareUserInfoRequest cannot change the request URI, so the access token is not sent to another address")]
        [InlineData("http://api.example.com/account")]
        [InlineData("https://attacker.example.com/account")]
        [InlineData("https://user@api.example.com/account")]
        [InlineData("https://api.example.com/account?fields=id")]
        [InlineData(null)]
        public async Task PrepareUserInfoRequest_ChangesUri_ThrowsWithoutSending(string? uri)
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.PrepareUserInfoRequest = request => request.RequestUri = uri is null ? null : new Uri(uri);
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson);
            var client = new OAuth2Client(options, handler.CreateClient());

            await Assert.ThrowsAsync<InvalidOperationException>(() => CompleteAsync(client));

            Assert.Single(handler.Requests);
        }

        [Fact]
        [DisplayName("PrepareUserInfoRequest cannot set the Host header, which decides whose certificate is accepted")]
        public async Task PrepareUserInfoRequest_SetsHost_ThrowsWithoutSending()
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.PrepareUserInfoRequest = request => request.Headers.Host = "attacker.example.com";
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson);

            await Assert.ThrowsAsync<InvalidOperationException>(() => CompleteAsync(new OAuth2Client(options, handler.CreateClient())));

            Assert.Single(handler.Requests);
        }

        [Fact]
        [DisplayName("An ID token in the response is returned without being read, whatever it holds")]
        public async Task CompleteAuthorizationAsync_IdToken_IsPassedOnUnchecked()
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access","id_token":"not a token"}""")
                .Respond(HttpStatusCode.OK, UserJson);

            var result = await CompleteAsync(new OAuth2Client(TestOptions.CreateOAuth2(RedirectUri), handler.CreateClient()));

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("not a token", result.Token.IdToken);
            Assert.Equal("a-1", result.UserInfo.UserId);
        }

        [Fact]
        [DisplayName("Tokens are refreshed at the token endpoint of the options")]
        public async Task RefreshTokenAsync_OAuth2Options_ReturnsNewTokens()
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, """{"access_token":"new"}""");
            var client = new OAuth2Client(TestOptions.CreateOAuth2(RedirectUri, "secret"), handler.CreateClient());

            var token = await client.RefreshTokenAsync("refresh");

            Assert.Equal("new", token.AccessToken);
            Assert.Equal("https://oauth2.example.com/token", Assert.Single(handler.Requests).Uri.AbsoluteUri);
        }

        [Fact]
        [DisplayName("GitHub can be described with the options: the requests and the user equal those of the built-in provider, except for the second request for the email address")]
        public async Task OAuth2Options_DescribeGitHub_MatchBuiltInProvider()
        {
            var builtIn = TestOptions.Create("GitHub", RedirectUri, "secret");
            var options = Describe(builtIn, "GitHub App");
            options.RequiresClientSecret = true;
            options.PrepareUserInfoRequest = request =>
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
                request.Headers.Add("X-GitHub-Api-Version", GitHubOAuth2Provider.ApiVersion);
            };
            options.MapUser = user => new UserInfo(
                user.GetProperty("id").GetInt64().ToString(CultureInfo.InvariantCulture),
                ReadOptional(user, "name") ?? ReadOptional(user, "login"),
                ReadOptional(user, "email"),
                user.GetRawText());

            await AssertSameSignInAsync(
                builtIn, options, """{"id":583231,"login":"octocat","name":null,"email":"octocat@github.com"}""", "Accept", "X-GitHub-Api-Version");
        }

        [Fact]
        [DisplayName("LINE can be described with the options: the requests and the user equal those of the built-in provider, except for the email address of the ID token")]
        public async Task OAuth2Options_DescribeLine_MatchBuiltInProvider()
        {
            var builtIn = TestOptions.Create("LINE", RedirectUri, "secret");
            var options = Describe(builtIn, "LINE Login");
            options.RequiresClientSecret = true;
            options.MapUser = user => new UserInfo(
                user.GetProperty("userId").GetString(), ReadOptional(user, "displayName"), email: null, user.GetRawText());

            await AssertSameSignInAsync(builtIn, options, """{"userId":"U1","displayName":"Ada","pictureUrl":"https://example.com/p"}""");
        }

        private static OAuth2Options Describe(OAuth2OptionsBase builtIn, string providerName)
        {
            return new OAuth2Options
            {
                ProviderName = providerName,
                ClientId = builtIn.ClientId,
                ClientSecret = builtIn.ClientSecret,
                RedirectUri = builtIn.RedirectUri,
                Scopes = builtIn.Scopes,
                AuthorizationEndpoint = builtIn.AuthorizationEndpoint,
                TokenEndpoint = builtIn.TokenEndpoint,
                UserInfoEndpoint = builtIn.UserInfoEndpoint
            };
        }

        private static string? ReadOptional(JsonElement user, string name)
        {
            return user.TryGetProperty(name, out var value) ? value.GetString() : null;
        }

        private static async Task AssertSameSignInAsync(OAuth2OptionsBase expected, OAuth2Options actual, string userJson, params string[] headers)
        {
            foreach (bool publicClient in new[] { false, true })
            {
                var (expectedUrl, expectedRequests, expectedUser) = await RecordAsync(expected, userJson, publicClient);
                var (actualUrl, actualRequests, actualUser) = await RecordAsync(actual, userJson, publicClient);

                Assert.Equal(expectedUrl, actualUrl);
                Assert.Equal(2, expectedRequests.Count);
                Assert.Equal(expectedRequests.Count, actualRequests.Count);
                Assert.Equal(expectedRequests[0].Body, actualRequests[0].Body);
                for (int i = 0; i < expectedRequests.Count; i++)
                {
                    Assert.Equal(expectedRequests[i].Method, actualRequests[i].Method);
                    Assert.Equal(expectedRequests[i].Uri, actualRequests[i].Uri);
                    Assert.Equal(expectedRequests[i].Authorization, actualRequests[i].Authorization);
                }
                foreach (string header in headers)
                {
                    Assert.NotNull(expectedRequests[1].Header(header));
                    Assert.Equal(expectedRequests[1].Header(header), actualRequests[1].Header(header));
                }
                Assert.Equal(expectedUser.UserId, actualUser.UserId);
                Assert.Equal(expectedUser.UserName, actualUser.UserName);
                Assert.Equal(expectedUser.Email, actualUser.Email);
                Assert.Equal(expectedUser.RawJson, actualUser.RawJson);
            }
        }

        // Runs the steps of a sign-in on the provider with fixed random values, so that two sign-ins can be compared whole.
        private static async Task<(string Url, List<StubHttpMessageHandler.RecordedRequest> Requests, UserInfo User)> RecordAsync(
            OAuth2OptionsBase options, string userJson, bool publicClient)
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, userJson);
            var provider = OAuth2Provider.Create(options, handler.CreateClient());

            string url = provider.GetAuthorizationUrl("state", RedirectUri, "challenge");
            var token = await provider.ExchangeCodeAsync("code", RedirectUri, "verifier", publicClient, CancellationToken.None);
            var user = await provider.GetUserInfoAsync(token, CancellationToken.None);
            return (url, handler.Requests, user);
        }

        private static Task<AuthorizationResult> SignInWithMappingAsync(Func<JsonElement, UserInfo> mapUser, string userJson = UserJson)
        {
            var options = TestOptions.CreateOAuth2(RedirectUri);
            options.MapUser = mapUser;
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, userJson);
            return CompleteAsync(new OAuth2Client(options, handler.CreateClient()));
        }

        private static Task<AuthorizationResult> CompleteAsync(OAuth2Client client)
        {
            var pending = client.CreateAuthorizationRequest().Pending;
            return client.CompleteAuthorizationAsync(new AuthorizationCallback("code", pending.State, null, null), pending);
        }
    }
}
