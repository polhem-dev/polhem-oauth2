using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web;
using Polhem.OAuth2.AspNet;

namespace Polhem.OAuth2.UnitTests
{
    // The System.Web manager keeps its clients in a static registry, so every test registers a client name of its own.
    // MachineKey.Protect reads the test keys from App.config.
    public class AspNetOAuth2ManagerTests
    {
        private const string RedirectUri = "https://app.example.com/auth/callback";

        [Fact]
        [DisplayName("RegisterClient rejects a second client under the same name")]
        public void RegisterClient_DuplicateName_ThrowsInvalidOperationException()
        {
            string clientName = RegisterClient(new StubHttpMessageHandler());

            Assert.Throws<InvalidOperationException>(() => OAuth2Manager.RegisterClient(clientName, CreateOptions()));
        }

        [Theory]
        [DisplayName("RegisterClient rejects an empty client name")]
        [InlineData("")]
        [InlineData("   ")]
        public void RegisterClient_EmptyName_ThrowsArgumentException(string clientName)
        {
            Assert.Throws<ArgumentException>(() => OAuth2Manager.RegisterClient(clientName, CreateOptions()));
        }

        [Fact]
        [DisplayName("RegisterClient rejects invalid options without taking the name")]
        public void RegisterClient_InvalidOptions_ThrowsArgumentExceptionAndLeavesNameFree()
        {
            string clientName = NewClientName();
            var options = CreateOptions();
            options.ClientId = string.Empty;

            Assert.Throws<ArgumentException>(() => OAuth2Manager.RegisterClient(clientName, options));
            OAuth2Manager.RegisterClient(clientName, CreateOptions());
            Assert.NotNull(OAuth2Manager.GetClient(clientName));
        }

        [Fact]
        [DisplayName("GetClient returns the client registered under a name, and null for an unknown name")]
        public void GetClient_RegisteredAndUnknownNames_ReturnsClientOrNull()
        {
            string clientName = RegisterClient(new StubHttpMessageHandler());

            Assert.Equal("Google", OAuth2Manager.GetClient(clientName)?.ProviderName);
            Assert.Null(OAuth2Manager.GetClient(NewClientName()));
        }

        [Fact]
        [DisplayName("CreateAuthorizationUrl keeps the sign-in in a protected __Host- cookie that is Secure, HTTP-only, SameSite=Lax and names no domain, even when <httpCookies> sets one")]
        public void CreateAuthorizationUrl_RegisteredClient_SetsProtectedCookie()
        {
            string clientName = RegisterClient(new StubHttpMessageHandler());
            var context = new FakeHttpContext();
            // App.config sets a domain for every cookie, as a web.config can.
            Assert.Equal("app.example.com", new HttpCookie("probe", "value").Domain);

            string url = OAuth2Manager.CreateAuthorizationUrl(context, clientName);

            var cookie = Assert.Single(GetCookies(context.Response.Cookies));
            string state = LoopbackTestHttp.GetQueryValue(url, "state")!;
            Assert.Equal("__Host-oauth2." + state, cookie.Name);
            Assert.True(cookie.Secure);
            Assert.True(cookie.HttpOnly);
            Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
            Assert.Equal("/", cookie.Path);
            Assert.Null(cookie.Domain);
            Assert.InRange(cookie.Expires, DateTime.UtcNow.AddMinutes(9), DateTime.UtcNow.AddMinutes(11));
            Assert.DoesNotContain(state, cookie.Value, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("CreateAuthorizationUrl rejects a client name that is not registered")]
        public void CreateAuthorizationUrl_UnregisteredClient_ThrowsInvalidOperationException()
        {
            Assert.Throws<InvalidOperationException>(() => OAuth2Manager.CreateAuthorizationUrl(new FakeHttpContext(), NewClientName()));
        }

        [Fact]
        [DisplayName("RedirectToAuthorization redirects the response without ending the thread")]
        public void RedirectToAuthorization_RegisteredClient_RedirectsToAuthorizationUrl()
        {
            string clientName = RegisterClient(new StubHttpMessageHandler());
            var context = new FakeHttpContext();

            OAuth2Manager.RedirectToAuthorization(context, clientName);

            Assert.Equal(302, context.Response.StatusCode);
            Assert.StartsWith("https://accounts.google.com/", context.Response.RedirectLocation, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("Two sign-ins started in the same browser do not affect each other")]
        public async Task CompleteAuthorizationAsync_TwoPendingSignIns_CompletesTheOneThatReturns()
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access"}""")
                .Respond(HttpStatusCode.OK, """{"sub":"1"}""");
            var first = StartSignIn(RegisterClient(handler));
            var second = StartSignIn(RegisterClient(handler));

            var result = await OAuth2Manager.CompleteAuthorizationAsync(new FakeHttpContext($"code=abc&state={first.State}", first.Cookie, second.Cookie));

            Assert.NotEqual(first.Cookie.Name, second.Cookie.Name);
            Assert.True(result.IsSuccess);
            Assert.Equal("1", result.UserInfo.UserId);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync rejects the cookie of another sign-in placed under the name of this state")]
        public async Task CompleteAuthorizationAsync_CookieOfAnotherSignIn_ReturnsFailedResult()
        {
            var handler = new StubHttpMessageHandler();
            string clientName = RegisterClient(handler);
            var first = StartSignIn(clientName);
            var second = StartSignIn(clientName);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(
                new FakeHttpContext($"code=abc&state={first.State}", new HttpCookie(first.Cookie.Name, second.Cookie.Value)));

            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync removes the sign-in cookie before it sends the token request")]
        public async Task CompleteAuthorizationAsync_TokenRequest_IsSentAfterCookieRemoval()
        {
            FakeHttpContext? callback = null;
            var removedWhenRequested = new List<string>();
            var handler = new StubHttpMessageHandler()
                .Respond(
                    HttpStatusCode.OK,
                    """{"access_token":"access"}""",
                    () => removedWhenRequested.AddRange(GetCookies(callback!.Response.Cookies).Select(cookie => cookie.Name)))
                .Respond(HttpStatusCode.OK, """{"sub":"1","name":"Ada"}""");
            var signIn = StartSignIn(RegisterClient(handler));
            callback = new FakeHttpContext($"code=abc&state={signIn.State}", signIn.Cookie);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(callback);

            Assert.True(result.IsSuccess);
            Assert.Equal(signIn.Cookie.Name, Assert.Single(removedWhenRequested));
        }

        [Theory]
        [DisplayName("CompleteAuthorizationAsync removes the sign-in cookie when the sign-in fails, after an error redirect or an error from the token endpoint")]
        [InlineData("error=access_denied")]
        [InlineData("code=abc")]
        public async Task CompleteAuthorizationAsync_FailedSignIn_StillRemovesCookie(string parameters)
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");
            var signIn = StartSignIn(RegisterClient(handler));
            var callback = new FakeHttpContext($"{parameters}&state={signIn.State}", signIn.Cookie);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(callback);

            Assert.IsType<OAuth2Exception>(result.Exception);
            var removal = Assert.Single(GetCookies(callback.Response.Cookies));
            Assert.Equal(signIn.Cookie.Name, removal.Name);
            Assert.True(removal.Expires < DateTime.UtcNow);
            // A browser applies the removal of a __Host- cookie only with the attributes it was set with.
            Assert.True(removal.Secure);
            Assert.True(removal.HttpOnly);
            Assert.Equal("/", removal.Path);
            Assert.Null(removal.Domain);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync exchanges the code with the kept values and removes the sign-in cookie")]
        public async Task CompleteAuthorizationAsync_MatchingCookie_ReturnsSuccessAndRemovesCookie()
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access"}""")
                .Respond(HttpStatusCode.OK, """{"sub":"1","name":"Ada"}""");
            string clientName = RegisterClient(handler);
            var signIn = StartSignIn(clientName);
            var callback = new FakeHttpContext($"code=abc&state={signIn.State}", signIn.Cookie);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(callback);

            Assert.True(result.IsSuccess);
            Assert.Equal("1", result.UserInfo.UserId);
            var tokenRequest = handler.Requests[0];
            Assert.Equal(RedirectUri, tokenRequest.FormValue("redirect_uri"));
            Assert.Equal(Pkce.GenerateCodeChallenge(tokenRequest.FormValue("code_verifier")!), LoopbackTestHttp.GetQueryValue(signIn.Url, "code_challenge"));
            var removal = Assert.Single(GetCookies(callback.Response.Cookies));
            Assert.Equal(signIn.Cookie.Name, removal.Name);
            Assert.True(removal.Expires < DateTime.UtcNow);
            // A browser applies the removal of a __Host- cookie only with the attributes it was set with.
            Assert.True(removal.Secure);
            Assert.True(removal.HttpOnly);
            Assert.Equal("/", removal.Path);
            Assert.Null(removal.Domain);
        }

        [Theory]
        [DisplayName("CompleteAuthorizationAsync turns a missing, blank, repeated or malformed state into a failed result")]
        [InlineData("code=abc")]
        [InlineData("code=abc&state=")]
        [InlineData("code=abc&state=%20")]
        [InlineData("code=abc&state=a&state=b")]
        [InlineData("code=abc&state=a%3Bb")]
        public async Task CompleteAuthorizationAsync_InvalidState_ReturnsFailedResult(string queryString)
        {
            var result = await OAuth2Manager.CompleteAuthorizationAsync(new FakeHttpContext(queryString));

            Assert.IsType<OAuth2Exception>(result.Exception);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync turns a state without a sign-in cookie into a failed result")]
        public async Task CompleteAuthorizationAsync_NoCookie_ReturnsFailedResult()
        {
            var handler = new StubHttpMessageHandler();
            var signIn = StartSignIn(RegisterClient(handler));

            var result = await OAuth2Manager.CompleteAuthorizationAsync(new FakeHttpContext($"code=abc&state={signIn.State}"));

            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Empty(handler.Requests);
        }

        [Theory]
        [DisplayName("CompleteAuthorizationAsync turns a cookie that cannot be decrypted into a failed result")]
        [InlineData("tampered")]
        [InlineData("AAAAAAAAAAAA0")]
        public async Task CompleteAuthorizationAsync_UndecryptableCookie_ReturnsFailedResultWithCryptographicException(string value)
        {
            var handler = new StubHttpMessageHandler();
            var signIn = StartSignIn(RegisterClient(handler));

            var result = await OAuth2Manager.CompleteAuthorizationAsync(
                new FakeHttpContext($"code=abc&state={signIn.State}", new HttpCookie(signIn.Cookie.Name, value)));

            Assert.IsType<CryptographicException>(result.Exception, exactMatch: false);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync turns an error redirect into a failed result with the error code")]
        public async Task CompleteAuthorizationAsync_ErrorRedirect_ReturnsFailedResultWithErrorCode()
        {
            var handler = new StubHttpMessageHandler();
            var signIn = StartSignIn(RegisterClient(handler));

            var result = await OAuth2Manager.CompleteAuthorizationAsync(
                new FakeHttpContext($"error=access_denied&error_description=Denied&state={signIn.State}", signIn.Cookie));

            Assert.Equal("access_denied", Assert.IsType<OAuth2Exception>(result.Exception).Error);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync refuses a sign-in relayed to an application, which System.Web does not support")]
        public async Task CompleteAuthorizationAsync_RelayedSignIn_ReturnsFailedResult()
        {
            var handler = new StubHttpMessageHandler();
            string clientName = RegisterClient(handler);
            // Written as the relay of Polhem.OAuth2.AspNetCore writes it, which this package does not compile.
            string json = "{\"client\":\"" + clientName + "\",\"state\":\"relayed-state\",\"verifier\":\"verifier\",\"redirectUri\":\"" + RedirectUri
                + "\",\"issuedAt\":" + DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)
                + ",\"appRedirectUri\":\"com.example.app:/signin\",\"appChallenge\":\"E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM\"}";
            byte[] payload = Encoding.UTF8.GetBytes(json);
            string value = HttpServerUtility.UrlTokenEncode(System.Web.Security.MachineKey.Protect(payload, PendingAuthorizationCookie.ProtectionPurpose));

            var result = await OAuth2Manager.CompleteAuthorizationAsync(
                new FakeHttpContext("code=abc&state=relayed-state", new HttpCookie(PendingAuthorizationCookie.NamePrefix + "relayed-state", value)));

            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("The overloads without an HTTP context throw when there is no current request")]
        public async Task CurrentContextOverloads_NoCurrentRequest_ThrowInvalidOperationException()
        {
            string clientName = RegisterClient(new StubHttpMessageHandler());

            Assert.Throws<InvalidOperationException>(() => OAuth2Manager.CreateAuthorizationUrl(clientName));
            await Assert.ThrowsAsync<InvalidOperationException>(() => OAuth2Manager.CompleteAuthorizationAsync());
        }

        [Fact]
        [DisplayName("The manager rejects a null HTTP context")]
        public async Task Methods_NullContext_ThrowArgumentNullException()
        {
            string clientName = RegisterClient(new StubHttpMessageHandler());

            Assert.Throws<ArgumentNullException>(() => OAuth2Manager.CreateAuthorizationUrl(null!, clientName));
            await Assert.ThrowsAsync<ArgumentNullException>(() => OAuth2Manager.CompleteAuthorizationAsync(null!));
        }

        [Fact]
        [DisplayName("A client whose provider returns with a form POST keeps its sign-in in a SameSite=None cookie")]
        public void CreateAuthorizationUrl_FormPostClient_SetsSameSiteNoneCookie()
        {
            string clientName = RegisterAppleClient(new StubHttpMessageHandler());
            var context = new FakeHttpContext();

            OAuth2Manager.CreateAuthorizationUrl(context, clientName);

            var cookie = Assert.Single(GetCookies(context.Response.Cookies));
            Assert.Equal(SameSiteMode.None, cookie.SameSite);
            Assert.True(cookie.Secure);
            Assert.True(cookie.HttpOnly);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync reads a POST callback from its form without request validation, with the user parameter, and removes the SameSite=None cookie")]
        public async Task CompleteAuthorizationAsync_FormPost_ReadsFormAndRemovesCookie()
        {
            string idToken = TestIdToken.Create("""{"iss":"https://appleid.apple.com","aud":"client-id","sub":"u1"}""");
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, $$"""{"access_token":"access","id_token":"{{idToken}}"}""");
            string clientName = RegisterAppleClient(handler);
            var signIn = StartSignIn(clientName);
            // A name with markup would make validated form access throw HttpRequestValidationException.
            string user = HttpUtility.UrlEncode("""{"name":{"firstName":"<Ada>","lastName":"Lovelace"}}""");
            var callback = FakeHttpContext.Post($"state={signIn.State}&code=abc&user={user}", cookies: signIn.Cookie);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(callback);

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("u1", result.UserInfo.UserId);
            Assert.Equal("<Ada> Lovelace", result.UserInfo.UserName);
            var removal = Assert.Single(GetCookies(callback.Response.Cookies));
            Assert.Equal(signIn.Cookie.Name, removal.Name);
            Assert.Equal(SameSiteMode.None, removal.SameSite);
        }

        [Fact]
        [DisplayName("CompleteAuthorizationAsync reads a POST callback only from its form, so parameters in the query fail")]
        public async Task CompleteAuthorizationAsync_FormPostWithQueryOnly_ReturnsFailedResult()
        {
            var handler = new StubHttpMessageHandler();
            string clientName = RegisterAppleClient(handler);
            var signIn = StartSignIn(clientName);
            var callback = FakeHttpContext.Post(string.Empty, $"state={signIn.State}&code=abc", signIn.Cookie);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(callback);

            Assert.False(result.IsSuccess);
            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Empty(handler.Requests);
        }

        private static string NewClientName()
        {
            return "Test-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        }

        [Fact]
        [DisplayName("RegisterClient refuses an OpenID Connect client with the provider name of another one but another issuer")]
        public void RegisterClient_OidcNameOfAnotherIssuer_ThrowsInvalidOperationException()
        {
            // The registry is static, so the provider name is unique to this test.
            string providerName = "Keycloak " + NewClientName();
            string first = NewClientName();
            OAuth2Manager.RegisterClient(first, CreateOidcOptions(providerName, "https://idp.example.com"));
            OAuth2Manager.RegisterClient(NewClientName(), CreateOidcOptions(providerName, "https://idp.example.com"));

            string second = NewClientName();
            var exception = Assert.Throws<InvalidOperationException>(
                () => OAuth2Manager.RegisterClient(second, CreateOidcOptions(providerName, "https://other.example.com")));

            Assert.Contains(first, exception.Message, StringComparison.Ordinal);
            Assert.Null(OAuth2Manager.GetClient(second));
        }

        [Fact]
        [DisplayName("RegisterClient rejects OAuth2 options that share a provider name with another token endpoint or with OpenID Connect options")]
        public void RegisterClient_OAuth2NameOfAnotherProvider_ThrowsInvalidOperationException()
        {
            // The registry is static, so the provider names are unique to this test.
            string providerName = "Example " + NewClientName();
            string first = NewClientName();
            OAuth2Manager.RegisterClient(first, CreateOAuth2Options(providerName));
            OAuth2Manager.RegisterClient(NewClientName(), CreateOAuth2Options(providerName));

            string second = NewClientName();
            var otherEndpoint = CreateOAuth2Options(providerName + " ");
            otherEndpoint.TokenEndpoint = "https://other.example.com/token";
            var exception = Assert.Throws<InvalidOperationException>(() => OAuth2Manager.RegisterClient(second, otherEndpoint));
            Assert.Contains(first, exception.Message, StringComparison.Ordinal);
            Assert.Null(OAuth2Manager.GetClient(second));

            // Another kind of options conflicts even for the same token endpoint.
            var oidc = CreateOidcOptions(providerName, "https://oauth2.example.com");
            oidc.Issuer = string.Empty;
            Assert.Throws<InvalidOperationException>(() => OAuth2Manager.RegisterClient(second, oidc));
        }

        [Fact]
        [DisplayName("A web sign-in with the options of any OAuth2 provider returns the mapped user and sends the client secret")]
        public async Task CompleteAuthorizationAsync_OAuth2Options_ReturnsMappedUser()
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access"}""")
                .Respond(HttpStatusCode.OK, """{"account_id":"a-1","display_name":"Ada"}""");
            string clientName = NewClientName();
            OAuth2Manager.RegisterClient(clientName, CreateOAuth2Options("Example " + clientName), handler.CreateClient());
            var signIn = StartSignIn(clientName);

            var result = await OAuth2Manager.CompleteAuthorizationAsync(new FakeHttpContext($"code=abc&state={signIn.State}", signIn.Cookie));

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("a-1", result.UserInfo.UserId);
            Assert.Equal("secret", handler.Requests[0].FormValue("client_secret"));
        }

        [Theory]
        [DisplayName("CompleteAuthorizationAsync checks the issuer of a GET and of a POST callback, and a repeated one fails")]
        [InlineData("iss=https%3A%2F%2Foauth2.example.com", false, true)]
        [InlineData("iss=https%3A%2F%2Foauth2.example.com", true, true)]
        [InlineData("iss=https%3A%2F%2Fhonest.example.com", false, false)]
        [InlineData("iss=https%3A%2F%2Fhonest.example.com", true, false)]
        [InlineData("iss=https%3A%2F%2Foauth2.example.com&iss=https%3A%2F%2Fhonest.example.com", false, false)]
        [InlineData("iss=https%3A%2F%2Foauth2.example.com&iss=https%3A%2F%2Fhonest.example.com", true, false)]
        [InlineData("iss=https%3A%2F%2Foauth2.example.com&ISS=https%3A%2F%2Fhonest.example.com", false, false)]
        [InlineData("iss=", false, false)]
        [InlineData("iss", false, false)]
        [InlineData("iss", true, false)]
        [InlineData("", false, true)]
        public async Task CompleteAuthorizationAsync_CallbackIssuer_IsChecked(string issuer, bool post, bool succeeds)
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access"}""")
                .Respond(HttpStatusCode.OK, """{"account_id":"a-1"}""");
            string clientName = NewClientName();
            var options = CreateOAuth2Options("Example " + clientName);
            options.Issuer = "https://oauth2.example.com";
            OAuth2Manager.RegisterClient(clientName, options, handler.CreateClient());
            var signIn = StartSignIn(clientName);
            string parameters = $"code=abc&state={signIn.State}&{issuer}";

            var result = await OAuth2Manager.CompleteAuthorizationAsync(post
                ? FakeHttpContext.Post(parameters, cookies: signIn.Cookie)
                : new FakeHttpContext(parameters, signIn.Cookie));

            Assert.Equal(succeeds, result.IsSuccess);
            if (!succeeds)
            {
                Assert.Contains("issuer", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
                Assert.Empty(handler.Requests);
            }
        }

        private static OAuth2Options CreateOAuth2Options(string providerName)
        {
            var options = TestOptions.CreateOAuth2(RedirectUri, "secret");
            options.ProviderName = providerName;
            return options;
        }

        private static OidcOAuth2Options CreateOidcOptions(string providerName, string issuer)
        {
            return new OidcOAuth2Options
            {
                ProviderName = providerName,
                Issuer = issuer,
                ClientId = "client-id",
                RedirectUri = RedirectUri,
                AuthorizationEndpoint = issuer + "/authorize",
                TokenEndpoint = issuer + "/token",
                UserInfoEndpoint = issuer + "/userinfo"
            };
        }

        private static string RegisterClient(StubHttpMessageHandler handler)
        {
            string clientName = NewClientName();
            OAuth2Manager.RegisterClient(clientName, CreateOptions(), handler.CreateClient());
            return clientName;
        }

        private static string RegisterAppleClient(StubHttpMessageHandler handler)
        {
            string clientName = NewClientName();
            var options = new AppleOAuth2Options { ClientId = "client-id", RedirectUri = RedirectUri, ClientSecret = "signed" };
            OAuth2Manager.RegisterClient(clientName, options, handler.CreateClient());
            return clientName;
        }

        private static GoogleOAuth2Options CreateOptions()
        {
            return new GoogleOAuth2Options { ClientId = "client-id", RedirectUri = RedirectUri };
        }

        private static SignIn StartSignIn(string clientName)
        {
            var context = new FakeHttpContext();
            string url = OAuth2Manager.CreateAuthorizationUrl(context, clientName);
            var cookie = Assert.Single(GetCookies(context.Response.Cookies));
            return new SignIn(url, LoopbackTestHttp.GetQueryValue(url, "state")!, new HttpCookie(cookie.Name, cookie.Value));
        }

        private static List<HttpCookie> GetCookies(HttpCookieCollection cookies)
        {
            var list = new List<HttpCookie>();
            for (int i = 0; i < cookies.Count; i++)
                list.Add(cookies[i]);
            return list;
        }

        private sealed class SignIn
        {
            public SignIn(string url, string state, HttpCookie cookie)
            {
                Url = url;
                State = state;
                Cookie = cookie;
            }

            public string Url { get; }

            public string State { get; }

            public HttpCookie Cookie { get; }
        }
    }
}
