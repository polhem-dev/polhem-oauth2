using System.ComponentModel;
using System.Net;
using System.Text.Json;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests <see cref="UserInfo.Issuer"/>, <see cref="UserInfo.IdTokenClaimsJson"/> and <see cref="OidcOAuth2Options.RequireIdToken"/>.
    /// </summary>
    public class IdTokenIdentityTests
    {
        private const string TenantId = "11111111-2222-3333-4444-555555555555";
        private const string EntraAuthority = "https://login.microsoftonline.com/" + TenantId + "/v2.0";

        [Fact]
        [DisplayName("The constructor with an issuer keeps it and the claims, and the other constructor leaves them null")]
        public void Constructor_IssuerAndClaims_KeepsValues()
        {
            var user = new UserInfo("1", null, null, "{}", "https://idp.example.com", """{"sub":"1"}""");

            Assert.Equal("https://idp.example.com", user.Issuer);
            Assert.Equal("""{"sub":"1"}""", user.IdTokenClaimsJson);
            Assert.Null(new UserInfo("1", null, null, "{}").Issuer);
            Assert.Null(new UserInfo("1", null, null, "{}").IdTokenClaimsJson);
        }

        [Fact]
        [DisplayName("A user that an application keeps as JSON can be read back, also when an earlier version wrote it")]
        public void Json_RoundTripAndEarlierVersion_ReadsUser()
        {
            var user = new UserInfo("1", "Ada", "ada@example.com", "{}", "https://idp.example.com", """{"sub":"1"}""");

            var read = JsonSerializer.Deserialize<UserInfo>(JsonSerializer.Serialize(user));
            var earlier = JsonSerializer.Deserialize<UserInfo>("""{"UserId":"1","UserName":"Ada","Email":null,"RawJson":"{}"}""");

            Assert.Equal("Ada", read?.UserName);
            Assert.Equal("https://idp.example.com", read?.Issuer);
            Assert.Equal("""{"sub":"1"}""", read?.IdTokenClaimsJson);
            Assert.Equal("1", earlier?.UserId);
            Assert.Null(earlier?.Issuer);
        }

        [Theory]
        [DisplayName("Google returns one issuer for the two forms in which it writes it")]
        [InlineData("https://accounts.google.com")]
        [InlineData("accounts.google.com")]
        public async Task GetUserInfoAsync_Google_ReturnsCanonicalIssuer(string issuer)
        {
            var user = await GetUserAsync(new GoogleOAuth2Options { ClientId = "client-id", RedirectUri = "https://app.example.com/callback" }, issuer);

            Assert.Equal("https://accounts.google.com", user.Issuer);
            Assert.Contains($"\"{issuer}\"", user.IdTokenClaimsJson, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("An ID token whose issuer the options do not fix returns its claims without an issuer")]
        public async Task GetUserInfoAsync_IssuerNotChecked_ReturnsNoIssuer()
        {
            var azure = await GetUserAsync(new AzureOAuth2Options { ClientId = "client-id", RedirectUri = "https://app.example.com/callback" }, EntraAuthority);
            var options = CreateOidcOptions();
            options.Issuer = string.Empty;
            options.RequireIdToken = false;
            var oidc = await GetUserAsync(options, EntraAuthority);

            Assert.Null(azure.Issuer);
            Assert.NotNull(azure.IdTokenClaimsJson);
            Assert.Null(oidc.Issuer);
            Assert.NotNull(oidc.IdTokenClaimsJson);
        }

        [Fact]
        [DisplayName("Sign in with Apple keeps the issuer when the name comes from the callback")]
        public async Task CompleteAuthorizationAsync_AppleNameFromCallback_KeepsIssuer()
        {
            string idToken = TestIdToken.Create("""{"iss":"https://appleid.apple.com","aud":"client-id","sub":"u1"}""");
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, $$"""{"access_token":"access","id_token":"{{idToken}}"}""");
            var options = new AppleOAuth2Options { ClientId = "client-id", ClientSecret = "secret", RedirectUri = "https://app.example.com/callback" };
            var client = new OAuth2Client(options, handler.CreateClient());
            var pending = client.CreateAuthorizationRequest().Pending;

            var result = await client.CompleteAuthorizationAsync(
                new AuthorizationCallback("code", pending.State, null, null, """{"name":{"firstName":"Ada","lastName":"Lovelace"}}"""), pending);

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("Ada Lovelace", result.UserInfo.UserName);
            Assert.Equal("https://appleid.apple.com", result.UserInfo.Issuer);
            Assert.NotNull(result.UserInfo.IdTokenClaimsJson);
        }

        [Fact]
        [DisplayName("With RequireIdToken, a token response without an ID token fails before the user information is requested")]
        public async Task GetUserInfoAsync_RequiredIdTokenMissing_ThrowsWithoutRequest()
        {
            var handler = new StubHttpMessageHandler();
            var provider = OAuth2Provider.Create(CreateOidcOptions(), handler.CreateClient());

            var exception = await Assert.ThrowsAsync<OAuth2Exception>(() => provider.GetUserInfoAsync(new TokenResponse("access"), CancellationToken.None));

            Assert.Contains(nameof(OidcOAuth2Options.RequireIdToken), exception.Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }

        [Theory]
        [DisplayName("RequireIdToken needs the issuer and the openid scope")]
        [InlineData("", "openid", nameof(OidcOAuth2Options.Issuer))]
        [InlineData("https://idp.example.com", "profile", nameof(OidcOAuth2Options.Scopes))]
        public void Client_RequireIdTokenWithoutItsSettings_ThrowsArgumentException(string issuer, string scope, string property)
        {
            var options = CreateOidcOptions();
            options.Issuer = issuer;
            options.Scopes = [scope];

            var exception = Assert.Throws<ArgumentException>(() => new OAuth2Client(options));

            Assert.StartsWith(property, exception.Message, StringComparison.Ordinal);
            Assert.Contains(nameof(OidcOAuth2Options.RequireIdToken), exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [DisplayName("The discovery document of a Microsoft Entra ID tenant signs in the users of that tenant, and refuses those of another")]
        [InlineData(EntraAuthority, true)]
        [InlineData("https://login.microsoftonline.com/99999999-2222-3333-4444-555555555555/v2.0", false)]
        public async Task SignIn_EntraTenantFromDiscovery_ChecksTenant(string tokenIssuer, bool accepted)
        {
            // The fields of a document fetched on 2027-01-01, with another tenant ID.
            const string tenantUrl = "https://login.microsoftonline.com/" + TenantId;
            string document = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["token_endpoint"] = tenantUrl + "/oauth2/v2.0/token",
                ["token_endpoint_auth_methods_supported"] = new[] { "client_secret_post", "private_key_jwt", "client_secret_basic", "self_signed_tls_client_auth" },
                ["response_types_supported"] = new[] { "code", "id_token", "code id_token", "id_token token" },
                ["issuer"] = EntraAuthority,
                ["userinfo_endpoint"] = "https://graph.microsoft.com/oidc/userinfo",
                ["authorization_endpoint"] = tenantUrl + "/oauth2/v2.0/authorize",
                ["device_authorization_endpoint"] = tenantUrl + "/oauth2/v2.0/devicecode"
            });
            var discovery = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, document);
            var options = await OidcOAuth2Options.FromDiscoveryAsync(EntraAuthority, discovery.CreateClient());
            options.ProviderName = "Contoso";
            options.ClientId = "client-id";
            options.ClientSecret = "secret";
            options.RedirectUri = "https://app.example.com/callback";
            options.RequireIdToken = true;
            string idToken = TestIdToken.Create($$"""{"iss":"{{tokenIssuer}}","aud":"client-id","sub":"u1"}""");
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, $$"""{"access_token":"access","id_token":"{{idToken}}"}""")
                .Respond(HttpStatusCode.OK, """{"sub":"u1","name":"Ada"}""");
            var client = new OAuth2Client(options, handler.CreateClient());
            var pending = client.CreateAuthorizationRequest().Pending;

            var result = await client.CompleteAuthorizationAsync(new AuthorizationCallback("code", pending.State, null, null), pending);

            Assert.Equal(accepted, result.IsSuccess);
            if (accepted)
                Assert.Equal(EntraAuthority, result.UserInfo?.Issuer);
            else
                Assert.IsType<OAuth2Exception>(result.Exception);
        }

        private static OidcOAuth2Options CreateOidcOptions()
        {
            return new OidcOAuth2Options
            {
                ProviderName = "Keycloak",
                Issuer = "https://idp.example.com",
                AuthorizationEndpoint = "https://idp.example.com/authorize",
                TokenEndpoint = "https://idp.example.com/token",
                UserInfoEndpoint = "https://idp.example.com/userinfo",
                ClientId = "client-id",
                RedirectUri = "https://app.example.com/callback",
                RequireIdToken = true
            };
        }

        private static async Task<UserInfo> GetUserAsync(OAuth2OptionsBase options, string issuer)
        {
            var handler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, """{"sub":"u1"}""");
            var token = new TokenResponse("access", idToken: TestIdToken.Create($$"""{"iss":"{{issuer}}","aud":"client-id","sub":"u1"}"""));
            return await OAuth2Provider.Create(options, handler.CreateClient()).GetUserInfoAsync(token, CancellationToken.None);
        }
    }
}
