using System.ComponentModel;
using System.Net;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// The check of the <c>iss</c> parameter of the redirect (RFC 9207), which stops a mix-up attack (RFC 9700, section 4.4).
    /// </summary>
    public class CallbackIssuerTests
    {
        private const string RedirectUri = "https://app.example.com/auth/callback";
        private const string Issuer = "https://idp.example.com";
        private const string TokenJson = """{"access_token":"access","token_type":"Bearer"}""";

        // Each value of `kind` is an options type that checks the issuer.
        private const string Oidc = "OpenID Connect";
        private const string OAuth2 = "OAuth2";

        [Theory]
        [DisplayName("A redirect that names the expected issuer, or none while none is required, completes the sign-in and the token-only flow")]
        [InlineData(Oidc, Issuer, false)]
        [InlineData(Oidc, Issuer, true)]
        [InlineData(Oidc, null, false)]
        [InlineData(OAuth2, Issuer, false)]
        [InlineData(OAuth2, Issuer, true)]
        [InlineData(OAuth2, null, false)]
        public async Task Complete_ExpectedIssuer_Succeeds(string kind, string? issuer, bool required)
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, TokenJson)
                .Respond(HttpStatusCode.OK, """{"sub":"1","account_id":"1"}""")
                .Respond(HttpStatusCode.OK, TokenJson);
            var client = new OAuth2Client(CreateOptions(kind, Issuer, required), handler.CreateClient());

            var signIn = await SignInAsync(client, issuer);
            var tokenOnly = await AuthorizeAsync(client, issuer);

            Assert.True(signIn.IsSuccess, signIn.Exception?.ToString());
            Assert.True(tokenOnly.IsSuccess, tokenOnly.Exception?.ToString());
        }

        [Theory]
        [DisplayName("A redirect that names another issuer fails before the code reaches the token endpoint, and the message leaves the value out")]
        [InlineData(Oidc, "https://honest.example.com")]
        [InlineData(Oidc, "https://idp.example.com/")]
        [InlineData(Oidc, "https://IDP.example.com")]
        [InlineData(Oidc, "")]
        [InlineData(OAuth2, "https://honest.example.com")]
        [InlineData(OAuth2, "https://idp.example.com/")]
        [InlineData(OAuth2, "https://IDP.example.com")]
        [InlineData(OAuth2, "")]
        public async Task Complete_AnotherIssuer_FailsWithoutRequest(string kind, string issuer)
        {
            var handler = new StubHttpMessageHandler();
            var client = new OAuth2Client(CreateOptions(kind, Issuer, required: false), handler.CreateClient());

            var signIn = await SignInAsync(client, issuer);
            var tokenOnly = await AuthorizeAsync(client, issuer);

            string expected = $"The issuer of the redirect is not '{Issuer}'.";
            Assert.Equal(expected, Assert.IsType<OAuth2Exception>(signIn.Exception).Message);
            Assert.Equal(expected, Assert.IsType<OAuth2Exception>(tokenOnly.Exception).Message);
            Assert.Empty(handler.Requests);
        }

        [Theory]
        [DisplayName("A redirect without an issuer fails before the code reaches the token endpoint when the options require one")]
        [InlineData(Oidc)]
        [InlineData(OAuth2)]
        public async Task Complete_MissingRequiredIssuer_FailsWithoutRequest(string kind)
        {
            var handler = new StubHttpMessageHandler();
            var client = new OAuth2Client(CreateOptions(kind, Issuer, required: true), handler.CreateClient());

            var signIn = await SignInAsync(client, issuer: null);
            var tokenOnly = await AuthorizeAsync(client, issuer: null);

            Assert.Contains("does not name its issuer", Assert.IsType<OAuth2Exception>(signIn.Exception).Message, StringComparison.Ordinal);
            Assert.Contains("does not name its issuer", Assert.IsType<OAuth2Exception>(tokenOnly.Exception).Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }

        [Theory]
        [DisplayName("An error of the provider is reported without an issuer even when one is required, and with the expected one, but not with another one")]
        [InlineData(null, "access_denied")]
        [InlineData(Issuer, "access_denied")]
        [InlineData("https://honest.example.com", null)]
        [InlineData("", null)]
        public async Task Complete_ProviderError_IsReportedUnlessIssuerDiffers(string? issuer, string? expectedError)
        {
            var handler = new StubHttpMessageHandler();
            var client = new OAuth2Client(CreateOptions(Oidc, Issuer, required: true), handler.CreateClient());
            var pending = client.CreateAuthorizationRequest().Pending;

            var result = await client.CompleteAuthorizationAsync(
                new AuthorizationCallback(null, pending.State, "access_denied", "Denied", null, issuer), pending);

            Assert.Equal(expectedError, Assert.IsType<OAuth2Exception>(result.Exception).Error);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("A redirect with both a code and an error reports the error, and does not send the code, when the required issuer is missing")]
        public async Task Complete_CodeAndErrorWithoutIssuer_SendsNothing()
        {
            var handler = new StubHttpMessageHandler();
            var client = new OAuth2Client(CreateOptions(Oidc, Issuer, required: true), handler.CreateClient());
            var pending = client.CreateAuthorizationRequest().Pending;

            var result = await client.CompleteAuthorizationAsync(new AuthorizationCallback("abc", pending.State, "server_error", null), pending);

            Assert.Equal("server_error", Assert.IsType<OAuth2Exception>(result.Exception).Error);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("The state is checked before the issuer")]
        public async Task Complete_ForgedStateAndIssuer_ReportsState()
        {
            var client = new OAuth2Client(CreateOptions(Oidc, Issuer, required: true), new StubHttpMessageHandler().CreateClient());
            var pending = client.CreateAuthorizationRequest().Pending;

            var result = await client.CompleteAuthorizationAsync(
                new AuthorizationCallback("abc", "forged", null, null, null, "https://honest.example.com"), pending);

            Assert.Contains("state", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
        }

        [Theory]
        [DisplayName("Options without an issuer accept a redirect that names any, so a provider that starts to send it does not break the sign-in")]
        [InlineData(Oidc, "")]
        [InlineData(Oidc, null)]
        [InlineData(OAuth2, "")]
        [InlineData(OAuth2, null)]
        public async Task Complete_NoIssuerConfigured_IgnoresIssuer(string kind, string? configured)
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, """{"sub":"1","account_id":"1"}""");
            var client = new OAuth2Client(CreateOptions(kind, configured!, required: false), handler.CreateClient());

            var result = await SignInAsync(client, "https://any.example.com");

            Assert.True(result.IsSuccess, result.Exception?.ToString());
        }

        [Theory]
        [DisplayName("A provider with options of its own does not check the issuer")]
        [InlineData("Google")]
        [InlineData("Facebook")]
        [InlineData("LINE")]
        [InlineData("Azure")]
        [InlineData("Auth0")]
        [InlineData("Okta")]
        [InlineData("GitHub")]
        public async Task Complete_DedicatedProvider_IgnoresIssuer(string providerName)
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson);
            var client = new OAuth2Client(TestOptions.Create(providerName, RedirectUri, "secret"), handler.CreateClient());

            var result = await AuthorizeAsync(client, "https://any.example.com");

            Assert.True(result.IsSuccess, result.Exception?.ToString());
        }

        [Fact]
        [DisplayName("Mix-up attack: a sign-in with a malicious provider that sends the user on to an honest one does not give it the code")]
        public async Task SignIn_MixUpAttack_DoesNotSendCodeToAttacker()
        {
            var attackerServer = new StubHttpMessageHandler();
            var options = CreateOptions(Oidc, "https://attacker.example.com", required: false);
            options.TokenEndpoint = "https://attacker.example.com/token";
            // The attacker passes the state and the PKCE challenge on, so the honest provider returns a redirect that only its
            // issuer tells apart.
            var client = new AppOAuth2Client(
                WithAppRedirect(options), Redirect("?code=honest-code&state={state}&iss=https%3A%2F%2Fhonest.example.com"), attackerServer.CreateClient());

            var result = await client.SignInAsync();

            Assert.Contains("issuer", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
            Assert.Empty(attackerServer.Requests);
        }

        [Theory]
        [DisplayName("A repeated issuer fails, so a query added to the redirect URI cannot stand in for the issuer that the provider appends")]
        [InlineData("?iss=https%3A%2F%2Fidp.example.com&code=abc&state={state}&iss=https%3A%2F%2Fhonest.example.com")]
        [InlineData("?iss=https%3A%2F%2Fidp.example.com&code=abc&state={state}&iss=https%3A%2F%2Fidp.example.com")]
        [InlineData("?iss=https%3A%2F%2Fidp.example.com#code=abc&state={state}&iss=https%3A%2F%2Fhonest.example.com")]
        [InlineData("?iss=https%3A%2F%2Fidp.example.com&code=abc&state={state}&%69ss=https%3A%2F%2Fhonest.example.com")]
        [InlineData("?iss&code=abc&state={state}")]
        public async Task SignIn_RepeatedOrEmptyIssuer_FailsWithoutRequest(string callback)
        {
            var handler = new StubHttpMessageHandler();
            var client = new AppOAuth2Client(WithAppRedirect(CreateOptions(Oidc, Issuer, required: false)), Redirect(callback), handler.CreateClient());

            var result = await client.SignInAsync();

            Assert.Contains("issuer", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("An application client reads the issuer from the redirect and still returns it among the callback parameters")]
        public async Task SignIn_ExpectedIssuer_SucceedsAndKeepsParameter()
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, TokenJson).Respond(HttpStatusCode.OK, """{"sub":"1"}""");
            var client = new AppOAuth2Client(
                WithAppRedirect(CreateOptions(Oidc, Issuer, required: true)), Redirect("?code=abc&state={state}&iss=https%3A%2F%2Fidp.example.com"), handler.CreateClient());

            var result = await client.SignInAsync();

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal(Issuer, result.CallbackParameters["iss"]);
        }

        [Theory]
        [DisplayName("The implicit grant checks the issuer in the fragment as well")]
        [InlineData("#access_token=at&state={state}&iss=https%3A%2F%2Fidp.example.com", true)]
        [InlineData("#access_token=at&state={state}&iss=https%3A%2F%2Fhonest.example.com", false)]
        [InlineData("#access_token=at&state={state}", false)]
        public async Task AuthorizeImplicit_ChecksIssuer(string callback, bool succeeds)
        {
            var client = new AppOAuth2Client(WithAppRedirect(CreateOptions(OAuth2, Issuer, required: true)), Redirect(callback));

            var result = await client.AuthorizeImplicitAsync();

            Assert.Equal(succeeds, result.IsSuccess);
            if (!succeeds)
                Assert.Contains("issuer", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
        }

        [Theory]
        [DisplayName("The client refuses an issuer that is not valid, and a required issuer that is not set")]
        [InlineData(Oidc, "http://idp.example.com", false)]
        [InlineData(Oidc, "", true)]
        [InlineData(Oidc, null, true)]
        [InlineData(OAuth2, "http://idp.example.com", false)]
        [InlineData(OAuth2, "https://idp.example.com?tenant=1", false)]
        [InlineData(OAuth2, "https://user:secret@idp.example.com", false)]
        [InlineData(OAuth2, "", true)]
        [InlineData(OAuth2, null, true)]
        public void Constructor_InvalidIssuerSettings_ThrowsArgumentException(string kind, string? issuer, bool required)
        {
            var exception = Assert.Throws<ArgumentException>(() => new OAuth2Client(CreateOptions(kind, issuer!, required)));

            Assert.Contains("Issuer", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("The issuer settings are copied when the client is created")]
        public async Task Options_ChangedAfterCreation_HaveNoEffect()
        {
            var handler = new StubHttpMessageHandler();
            var options = (OidcOAuth2Options)CreateOptions(Oidc, Issuer, required: true);
            var client = new OAuth2Client(options, handler.CreateClient());
            options.RequireCallbackIssuer = false;
            options.Issuer = string.Empty;

            Assert.False((await SignInAsync(client, issuer: null)).IsSuccess);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("The older constructors of the callback leave the issuer null")]
        public void Constructor_WithoutIssuer_LeavesItNull()
        {
            Assert.Null(new AuthorizationCallback("c", "s", null, null).Issuer);
            Assert.Null(new AuthorizationCallback("c", "s", null, null, "{}").Issuer);
            Assert.Equal(Issuer, new AuthorizationCallback("c", "s", null, null, null, Issuer).Issuer);
        }

        private static OAuth2OptionsBase CreateOptions(string kind, string issuer, bool required)
        {
            if (kind == OAuth2)
            {
                var oauth2 = TestOptions.CreateOAuth2(RedirectUri);
                oauth2.Issuer = issuer;
                oauth2.RequireCallbackIssuer = required;
                return oauth2;
            }

            var oidc = (OidcOAuth2Options)TestOptions.Create(Oidc, RedirectUri);
            oidc.Issuer = issuer;
            oidc.RequireCallbackIssuer = required;
            return oidc;
        }

        private static OAuth2OptionsBase WithAppRedirect(OAuth2OptionsBase options)
        {
            options.RedirectUri = "com.example.app:/signin";
            return options;
        }

        private static Func<Uri, Uri, CancellationToken, Task<Uri>> Redirect(string callback)
        {
            return (authorizationUrl, redirectUri, _) => Task.FromResult(new Uri(
                redirectUri.OriginalString + callback.Replace("{state}", LoopbackTestHttp.GetQueryValue(authorizationUrl.OriginalString, "state"))));
        }

        private static Task<AuthorizationResult> SignInAsync(OAuth2Client client, string? issuer)
        {
            var pending = client.CreateAuthorizationRequest().Pending;
            return client.CompleteAuthorizationAsync(new AuthorizationCallback("abc", pending.State, null, null, null, issuer), pending);
        }

        private static Task<TokenAuthorizationResult> AuthorizeAsync(OAuth2Client client, string? issuer)
        {
            var pending = client.CreateAuthorizationRequest().Pending;
            return client.CompleteTokenAuthorizationAsync(new AuthorizationCallback("abc", pending.State, null, null, null, issuer), pending, CancellationToken.None);
        }
    }
}
