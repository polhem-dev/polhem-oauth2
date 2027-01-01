using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Polhem.OAuth2.AspNetCore;

namespace Polhem.OAuth2.UnitTests
{
    public class AspNetCoreClientSourceTests
    {
        private const string ClientName = "sso";
        private const string Issuer = "https://idp.example.com";
        private const string RedirectUri = "https://app.example.com/auth/callback";
        private const string AppRedirectUri = "com.example.app:/signin";
        private const string UserJson = """{"sub":"user-1","name":"User"}""";

        [Fact]
        [DisplayName("A client that the source starts to supply after the service provider was built signs in")]
        public async Task SignIn_ClientAddedAtRunTime_Succeeds()
        {
            var handler = SuccessfulProvider();
            var (manager, source) = CreateManager(handler);
            Assert.Null(await manager.GetClientAsync(ClientName));

            source.Options[ClientName] = CreateOptions();
            var start = await StartAsync(manager);
            var result = await CompleteAsync(manager, start);

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("user-1", result.UserInfo.UserId);
            Assert.Equal(Issuer, result.UserInfo.Issuer);
            Assert.Equal("Keycloak", (await manager.GetClientAsync(ClientName))?.ProviderName);
        }

        [Fact]
        [DisplayName("A sign-in that starts after the source replaced a client uses the new options")]
        public async Task CreateAuthorizationUrlAsync_ClientReplaced_UsesNewOptions()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler());
            source.Options[ClientName] = CreateOptions();
            await StartAsync(manager);

            source.Options[ClientName] = CreateOptions(options => options.ClientId = "replaced");
            var context = AspNetCoreTestContext.Create();
            await manager.RedirectToAuthorizationAsync(context, ClientName);

            Assert.Equal("replaced", LoopbackTestHttp.GetQueryValue(context.Response.Headers.Location.ToString(), "client_id"));
        }

        [Theory]
        [DisplayName("A sign-in fails before any request when the client ID, an endpoint, the issuer or the type of its client changed after it started")]
        [InlineData(nameof(OidcOAuth2Options.ClientId))]
        [InlineData(nameof(OidcOAuth2Options.AuthorizationEndpoint))]
        [InlineData(nameof(OidcOAuth2Options.TokenEndpoint))]
        [InlineData(nameof(OidcOAuth2Options.UserInfoEndpoint))]
        [InlineData(nameof(OidcOAuth2Options.Issuer))]
        [InlineData("Type")]
        public async Task CompleteAuthorizationAsync_SettingsChanged_FailsWithoutRequest(string changed)
        {
            var handler = new StubHttpMessageHandler();
            var (manager, source) = CreateManager(handler);
            source.Options[ClientName] = CreateOptions();
            var start = await StartAsync(manager);

            source.Options[ClientName] = changed switch
            {
                nameof(OidcOAuth2Options.ClientId) => CreateOptions(options => options.ClientId = "other"),
                nameof(OidcOAuth2Options.AuthorizationEndpoint) => CreateOptions(options => options.AuthorizationEndpoint = "https://other.example.com/authorize"),
                nameof(OidcOAuth2Options.TokenEndpoint) => CreateOptions(options => options.TokenEndpoint = "https://other.example.com/token"),
                nameof(OidcOAuth2Options.UserInfoEndpoint) => CreateOptions(options => options.UserInfoEndpoint = "https://other.example.com/userinfo"),
                nameof(OidcOAuth2Options.Issuer) => CreateOptions(options => options.Issuer = "https://other.example.com"),
                _ => TestOptionsOfGoogle()
            };
            var result = await CompleteAsync(manager, start);

            Assert.False(result.IsSuccess);
            Assert.Contains("changed after the sign-in started", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("A sign-in completes with the new client secret when only the secret changed after it started")]
        public async Task CompleteAuthorizationAsync_SecretReplaced_Succeeds()
        {
            var handler = SuccessfulProvider();
            var (manager, source) = CreateManager(handler);
            source.Options[ClientName] = CreateOptions();
            var start = await StartAsync(manager);

            source.Options[ClientName] = CreateOptions(options => options.ClientSecret = "new-secret");
            var result = await CompleteAsync(manager, start);

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("new-secret", handler.Requests[0].FormValue("client_secret"));
        }

        [Fact]
        [DisplayName("A sign-in whose client the source removed fails without a request, and cannot start again")]
        public async Task CompleteAuthorizationAsync_ClientRemoved_FailsWithoutRequest()
        {
            var handler = new StubHttpMessageHandler();
            var (manager, source) = CreateManager(handler);
            source.Options[ClientName] = CreateOptions();
            var start = await StartAsync(manager);

            source.Options.Clear();
            var result = await CompleteAsync(manager, start);

            Assert.Contains("was removed", Assert.IsType<OAuth2Exception>(result.Exception).Message, StringComparison.Ordinal);
            Assert.Empty(handler.Requests);
            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.CreateAuthorizationUrlAsync(AspNetCoreTestContext.Create(), ClientName));
        }

        [Fact]
        [DisplayName("A sign-in of a registered client fails when its settings changed, as in a deployment, and completes with a cookie of an earlier version")]
        public async Task CompleteAuthorizationAsync_RegisteredClient_ChecksSettingsOnlyWhenKnown()
        {
            var dataProtection = new EphemeralDataProtectionProvider();
            var before = CreateRegisteredManager(CreateOptions(), new StubHttpMessageHandler(), dataProtection);
            var handler = SuccessfulProvider();
            var after = CreateRegisteredManager(CreateOptions(options => options.ClientId = "client-id-2"), handler, dataProtection);
            var start = await StartAsync(before);

            Assert.IsType<OAuth2Exception>((await CompleteAsync(after, start)).Exception);
            Assert.Empty(handler.Requests);

            var pending = new PendingAuthorization("state", Pkce.GenerateCodeVerifier(), RedirectUri);
            string cookie = ProtectCookie(dataProtection, PendingAuthorizationCookie.Serialize(ClientName, pending, DateTimeOffset.UtcNow));
            var same = CreateRegisteredManager(CreateOptions(), SuccessfulProvider(), dataProtection);
            var result = await CompleteAsync(same, ("state", cookie));
            Assert.True(result.IsSuccess, result.Exception?.ToString());
        }

        [Fact]
        [DisplayName("A cookie without settings does not complete a sign-in with a client of the source")]
        public async Task CompleteAuthorizationAsync_SourceClientWithOldCookie_Fails()
        {
            var dataProtection = new EphemeralDataProtectionProvider();
            var handler = new StubHttpMessageHandler();
            var (manager, source) = CreateManager(handler, dataProtection: dataProtection);
            source.Options[ClientName] = CreateOptions();
            var pending = new PendingAuthorization("state", Pkce.GenerateCodeVerifier(), RedirectUri);
            string cookie = ProtectCookie(dataProtection, PendingAuthorizationCookie.Serialize(ClientName, pending, DateTimeOffset.UtcNow));

            var result = await CompleteAsync(manager, ("state", cookie));

            Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("A registered client takes precedence over the source, which is not asked for it")]
        public async Task GetClientAsync_RegisteredName_DoesNotAskSource()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler(), services =>
                services.AddOAuth2Client(ClientName, TestOptionsOfGoogle()));
            source.Options[ClientName] = CreateOptions();

            Assert.Same(manager.GetClient(ClientName), await manager.GetClientAsync(ClientName));
            Assert.Equal("Google", (await manager.GetClientAsync(ClientName))?.ProviderName);
            Assert.Empty(source.Asked);
        }

        [Fact]
        [DisplayName("The members that do not end in Async know the registered clients only, and say so")]
        public void SynchronousMembers_SourceClient_AreNotSupported()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler());
            source.Options[ClientName] = CreateOptions();

            Assert.Null(manager.GetClient(ClientName));
            var exception = Assert.Throws<InvalidOperationException>(() => manager.CreateAuthorizationUrl(AspNetCoreTestContext.Create(), ClientName));
            Assert.Contains("Async", exception.Message, StringComparison.Ordinal);
            Assert.False(manager.TryRedirectToAppAuthorization(AspNetCoreTestContext.Create(), ClientName, AppRedirectUri, NewChallenge().Challenge));
        }

        [Fact]
        [DisplayName("Options of the source that are not valid, or use the provider name of a registered client of another provider, throw InvalidOperationException")]
        public async Task GetClientAsync_UnusableOptions_ThrowsInvalidOperationException()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler(), services =>
                services.AddOAuth2Client("other", CreateOptions(options => options.Issuer = "https://other.example.com")));
            source.Options["invalid"] = CreateOptions(options => options.ClientId = string.Empty);
            source.Options["conflict"] = CreateOptions();

            var invalid = await Assert.ThrowsAsync<InvalidOperationException>(() => manager.GetClientAsync("invalid"));
            Assert.IsType<ArgumentException>(invalid.InnerException);
            var conflict = await Assert.ThrowsAsync<InvalidOperationException>(() => manager.GetClientAsync("conflict"));
            Assert.Contains("same provider name", conflict.Message, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("The lookup of the source is canceled when the request is aborted")]
        public async Task CreateAuthorizationUrlAsync_RequestAborted_CancelsLookup()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler());
            source.Options[ClientName] = CreateOptions();
            var context = AspNetCoreTestContext.Create();
            context.RequestAborted = new CancellationToken(canceled: true);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.CreateAuthorizationUrlAsync(context, ClientName));
            Assert.Empty(context.Response.Headers.SetCookie.ToString());
        }

        [Fact]
        [DisplayName("AddOAuth2ClientSource rejects null services and a second source, and takes the HTTP client of each request from the service provider")]
        public async Task AddOAuth2ClientSource_Registration_ValidatesAndUsesFactory()
        {
            Assert.Throws<ArgumentNullException>(() => OAuth2ServiceCollectionExtensions.AddOAuth2ClientSource<TestSource>(null!));
            var services = new ServiceCollection().AddOAuth2ClientSource<TestSource>();
            Assert.Throws<InvalidOperationException>(() => services.AddOAuth2ClientSource<TestSource>());

            var handler = SuccessfulProvider();
            var (manager, source) = CreateManager(handler);
            source.Options[ClientName] = CreateOptions();
            await CompleteAsync(manager, await StartAsync(manager));
            Assert.Equal(2, handler.Requests.Count);
        }

        [Fact]
        [DisplayName("A relayed sign-in with a client of the source returns the issuer and the claims of the ID token when the code is redeemed")]
        public async Task RelayedSignIn_SourceClient_RedeemsIssuerAndClaims()
        {
            var (manager, source) = CreateManager(SuccessfulProvider());
            source.Options[ClientName] = CreateOptions();
            var (verifier, challenge) = NewChallenge();
            var startContext = AspNetCoreTestContext.Create();
            Assert.True(await manager.TryRedirectToAppAuthorizationAsync(startContext, ClientName, AppRedirectUri, challenge));

            var context = CallbackContext(ReadStart(startContext, startContext.Response.Headers.Location.ToString()));
            var result = await manager.CompleteAuthorizationAsync(context);
            string location = (await manager.CreateAppRedirectUrlAsync(context, result))!;
            var user = await manager.RedeemAppCodeAsync(ClientName, LoopbackTestHttp.GetQueryValue(location, "code")!, verifier);

            Assert.NotNull(user);
            Assert.Equal("user-1", user.UserId);
            Assert.Equal(Issuer, user.Issuer);
            using var claims = JsonDocument.Parse(user.IdTokenClaimsJson!);
            Assert.Equal("tenant-1", claims.RootElement.GetProperty("tid").GetString());
            Assert.Equal(UserJson, user.RawJson);
        }

        [Fact]
        [DisplayName("A relayed sign-in without an ID token is redeemed without an issuer, and fails when the options require the ID token")]
        public async Task RelayedSignIn_NoIdToken_HasNoIssuerOrFails()
        {
            const string tokenJson = """{"access_token":"access"}""";
            var (optional, optionalSource) = CreateManager(new StubHttpMessageHandler().Respond(HttpStatusCode.OK, tokenJson).Respond(HttpStatusCode.OK, UserJson));
            optionalSource.Options[ClientName] = CreateOptions(options => options.RequireIdToken = false);
            var requiredHandler = new StubHttpMessageHandler().Respond(HttpStatusCode.OK, tokenJson);
            var (required, requiredSource) = CreateManager(requiredHandler);
            requiredSource.Options[ClientName] = CreateOptions();

            var (user, _) = await RelayAsync(optional);
            var (refused, location) = await RelayAsync(required);

            Assert.Equal("user-1", user?.UserId);
            Assert.Null(user?.Issuer);
            Assert.Null(user?.IdTokenClaimsJson);
            Assert.Null(refused);
            Assert.Equal(AppRedirectUri + "?error=sign_in_failed", location);
            Assert.Single(requiredHandler.Requests);
        }

        [Fact]
        [DisplayName("A relayed sign-in whose client changed or was removed returns an error to the application")]
        public async Task RelayedSignIn_ClientChangedOrRemoved_ReturnsError()
        {
            foreach (bool remove in new[] { true, false })
            {
                var (manager, source) = CreateManager(new StubHttpMessageHandler());
                source.Options[ClientName] = CreateOptions();

                var (_, location) = await RelayAsync(manager, () =>
                {
                    source.Options.Clear();
                    if (!remove)
                        source.Options[ClientName] = CreateOptions(options => options.ClientId = "other");
                });

                Assert.Equal(AppRedirectUri + "?error=sign_in_failed", location);
            }
        }

        [Fact]
        [DisplayName("A relayed sign-in whose options became unusable returns an error to the application")]
        public async Task RelayedSignIn_OptionsNotValid_ReturnsError()
        {
            var handler = new StubHttpMessageHandler();
            var (manager, source) = CreateManager(handler);
            source.Options[ClientName] = CreateOptions();

            var (_, location) = await RelayAsync(manager, () => source.Options[ClientName] = CreateOptions(options => options.ClientId = string.Empty));

            Assert.Equal(AppRedirectUri + "?error=sign_in_failed", location);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        [DisplayName("An exception of the source propagates from the callback, and the application can still be told that the sign-in failed")]
        public async Task RelayedSignIn_SourceThrows_CanStillReturnToApp()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler());
            source.Options[ClientName] = CreateOptions();
            var startContext = AspNetCoreTestContext.Create();
            string url = await manager.CreateAppAuthorizationUrlAsync(startContext, ClientName, AppRedirectUri, NewChallenge().Challenge);
            var context = CallbackContext(ReadStart(startContext, url));
            source.Error = new TimeoutException("The database did not answer.");

            var exception = await Assert.ThrowsAsync<TimeoutException>(() => manager.CompleteAuthorizationAsync(context));

            Assert.True(await manager.RedirectToAppAsync(context, AuthorizationResult.Failure(exception)));
            Assert.Equal(AppRedirectUri + "?error=sign_in_failed", context.Response.Headers.Location.ToString());
        }

        [Fact]
        [DisplayName("TryCreateAppAuthorizationUrlAsync returns null for a value that is not valid, and asks the source only when the other values are valid")]
        public async Task TryCreateAppAuthorizationUrlAsync_InvalidValues_ReturnsNull()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler());
            source.Options[ClientName] = CreateOptions();
            string challenge = NewChallenge().Challenge;
            var context = AspNetCoreTestContext.Create();

            Assert.Null(await manager.TryCreateAppAuthorizationUrlAsync(context, null, AppRedirectUri, challenge));
            Assert.Null(await manager.TryCreateAppAuthorizationUrlAsync(context, " ", AppRedirectUri, challenge));
            Assert.Null(await manager.TryCreateAppAuthorizationUrlAsync(context, ClientName, "com.example.other:/signin", challenge));
            Assert.Null(await manager.TryCreateAppAuthorizationUrlAsync(context, ClientName, AppRedirectUri, "short"));
            Assert.Empty(source.Asked);
            Assert.False(await manager.TryRedirectToAppAuthorizationAsync(context, "unknown", AppRedirectUri, challenge));
            Assert.Equal(["unknown"], source.Asked);
            Assert.Empty(context.Response.Headers.SetCookie.ToString());
            Assert.Empty(context.Response.Headers.Location.ToString());
        }

        [Fact]
        [DisplayName("RedirectToAppAuthorizationAsync redirects a valid request, and throws for an unknown client or an invalid value")]
        public async Task RedirectToAppAuthorizationAsync_Values_RedirectsOrThrows()
        {
            var (manager, source) = CreateManager(new StubHttpMessageHandler());
            source.Options[ClientName] = CreateOptions();
            string challenge = NewChallenge().Challenge;
            var context = AspNetCoreTestContext.Create();

            await manager.RedirectToAppAuthorizationAsync(context, ClientName, AppRedirectUri, challenge);

            Assert.StartsWith(Issuer + "/authorize?", context.Response.Headers.Location.ToString(), StringComparison.Ordinal);
            await Assert.ThrowsAsync<InvalidOperationException>(() => manager.CreateAppAuthorizationUrlAsync(context, "unknown", AppRedirectUri, challenge));
            await Assert.ThrowsAsync<ArgumentException>(() => manager.CreateAppAuthorizationUrlAsync(context, ClientName, "com.example.other:/signin", challenge));
            await Assert.ThrowsAsync<ArgumentException>(() => manager.CreateAppAuthorizationUrlAsync(context, ClientName, AppRedirectUri, "short"));
        }

        private static async Task<(UserInfo? User, string Location)> RelayAsync(OAuth2Manager manager, Action? beforeCallback = null)
        {
            var (verifier, challenge) = NewChallenge();
            var startContext = AspNetCoreTestContext.Create();
            string url = await manager.CreateAppAuthorizationUrlAsync(startContext, ClientName, AppRedirectUri, challenge);
            beforeCallback?.Invoke();
            var context = CallbackContext(ReadStart(startContext, url));
            var result = await manager.CompleteAuthorizationAsync(context);
            string location = (await manager.CreateAppRedirectUrlAsync(context, result))!;
            string? code = LoopbackTestHttp.GetQueryValue(location, "code");
            return (code is null ? null : await manager.RedeemAppCodeAsync(ClientName, code, verifier), location);
        }

        private static async Task<(string State, string Cookie)> StartAsync(OAuth2Manager manager)
        {
            var context = AspNetCoreTestContext.Create();
            string url = await manager.CreateAuthorizationUrlAsync(context, ClientName);
            return ReadStart(context, url);
        }

        private static (string State, string Cookie) ReadStart(DefaultHttpContext context, string url)
        {
            string cookie = context.Response.Headers.SetCookie.ToString().Split(';')[0];
            return (LoopbackTestHttp.GetQueryValue(url, "state")!, cookie);
        }

        private static DefaultHttpContext CallbackContext((string State, string Cookie) start)
        {
            return AspNetCoreTestContext.Create("?code=abc&state=" + start.State, start.Cookie);
        }

        private static Task<AuthorizationResult> CompleteAsync(OAuth2Manager manager, (string State, string Cookie) start)
        {
            return manager.CompleteAuthorizationAsync(CallbackContext(start));
        }

        private static string ProtectCookie(EphemeralDataProtectionProvider dataProtection, byte[] payload)
        {
            return PendingAuthorizationCookie.NamePrefix + "state="
                + Base64Url.Encode(dataProtection.CreateProtector(PendingAuthorizationCookie.ProtectionPurpose).Protect(payload));
        }

        private static (string Verifier, string Challenge) NewChallenge()
        {
            string verifier = Pkce.GenerateCodeVerifier();
            return (verifier, Pkce.GenerateCodeChallenge(verifier));
        }

        private static StubHttpMessageHandler SuccessfulProvider()
        {
            string idToken = TestIdToken.Create($$"""{"iss":"{{Issuer}}","aud":"client-id","sub":"user-1","tid":"tenant-1"}""");
            return new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, $$"""{"access_token":"access","id_token":"{{idToken}}"}""")
                .Respond(HttpStatusCode.OK, UserJson);
        }

        private static OidcOAuth2Options CreateOptions(Action<OidcOAuth2Options>? configure = null)
        {
            var options = new OidcOAuth2Options
            {
                ProviderName = "Keycloak",
                Issuer = Issuer,
                AuthorizationEndpoint = Issuer + "/authorize",
                TokenEndpoint = Issuer + "/token",
                UserInfoEndpoint = Issuer + "/userinfo",
                ClientId = "client-id",
                ClientSecret = "secret",
                RedirectUri = RedirectUri,
                RequireIdToken = true
            };
            configure?.Invoke(options);
            return options;
        }

        private static GoogleOAuth2Options TestOptionsOfGoogle()
        {
            return new GoogleOAuth2Options { ClientId = "client-id", ClientSecret = "secret", RedirectUri = RedirectUri };
        }

        private static OAuth2Manager CreateRegisteredManager(OAuth2OptionsBase options, StubHttpMessageHandler handler, IDataProtectionProvider dataProtection)
        {
            var services = new ServiceCollection();
            services.AddOAuth2Client(ClientName, options, handler.CreateClient());
            services.AddSingleton(dataProtection);
            return services.BuildServiceProvider().GetRequiredService<OAuth2Manager>();
        }

        private static (OAuth2Manager Manager, TestSource Source) CreateManager(
            StubHttpMessageHandler handler, Action<IServiceCollection>? configure = null, IDataProtectionProvider? dataProtection = null)
        {
            var services = new ServiceCollection();
            services.AddOAuth2ClientSource<TestSource>(_ => handler.CreateClient());
            services.AddOAuth2AppRelay(options => options.AppRedirectUris.Add(AppRedirectUri));
            configure?.Invoke(services);
            services.AddSingleton(dataProtection ?? new EphemeralDataProtectionProvider());
            var provider = services.BuildServiceProvider();
            return (provider.GetRequiredService<OAuth2Manager>(), (TestSource)provider.GetRequiredService<IOAuth2ClientSource>());
        }

        private sealed class TestSource : IOAuth2ClientSource
        {
            public ConcurrentDictionary<string, OAuth2OptionsBase> Options { get; } = new(StringComparer.Ordinal);

            public ConcurrentQueue<string> Asked { get; } = new();

            public Exception? Error { get; set; }

            public async Task<OAuth2OptionsBase?> GetOptionsAsync(string clientName, CancellationToken cancellationToken)
            {
                await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                Asked.Enqueue(clientName);
                if (Error is not null)
                    throw Error;
                return Options.TryGetValue(clientName, out var options) ? options : null;
            }
        }
    }
}
