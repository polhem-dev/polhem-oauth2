using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Polhem.OAuth2.UnitTests
{
    public class DeviceOAuth2ClientTests
    {
        private const string DeviceCode = "secret-device-code";
        private const string CodeResponse =
            """{"device_code":"secret-device-code","user_code":"WDJB-MJHT","verification_uri":"https://idp.example.com/device","verification_uri_complete":"https://idp.example.com/device?user_code=WDJB-MJHT","expires_in":900,"interval":5}""";
        private const string TokenJson = """{"access_token":"access","token_type":"Bearer","refresh_token":"refresh"}""";
        private const string UserJson = """{"sub":"user-1","name":"User","email":"user@example.com"}""";
        private const string Pending = """{"error":"authorization_pending"}""";

        [Fact]
        [DisplayName("SignInAsync shows the code, polls with the device code, and returns the tokens and the user")]
        public async Task SignInAsync_Approved_ReturnsUser()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.BadRequest, Pending).Poll(HttpStatusCode.OK, TokenJson).User();

            var result = await flow.CreateClient(CreateOptions("Auth0")).SignInAsync(flow.ShowAsync);

            Assert.True(result.IsSuccess);
            Assert.Equal("Auth0", result.ProviderName);
            Assert.Equal("user-1", result.UserInfo!.UserId);
            Assert.Equal("refresh", result.Token!.RefreshToken);
            Assert.Empty(result.CallbackParameters);
            Assert.Equal("WDJB-MJHT", flow.Shown!.UserCode);
            Assert.Equal("https://idp.example.com/device", flow.Shown.VerificationUri.AbsoluteUri);
            Assert.Equal("https://idp.example.com/device?user_code=WDJB-MJHT", flow.Shown.VerificationUriComplete!.AbsoluteUri);
            Assert.Equal(FakeDeviceClock.Start.AddSeconds(900), flow.Shown.ExpiresAt);

            var codeRequest = flow.Handler.Requests[0];
            Assert.Equal(HttpMethod.Post, codeRequest.Method);
            Assert.Equal("https://tenant.auth0.com/oauth/device/code", codeRequest.Uri.AbsoluteUri);
            Assert.Equal("client-id", codeRequest.FormValue("client_id"));
            Assert.Equal("openid profile email", codeRequest.FormValue("scope"));
            Assert.Equal("application/json", codeRequest.Header("Accept"));
            Assert.StartsWith("Polhem.OAuth2", codeRequest.Header("User-Agent"), StringComparison.Ordinal);
            var poll = flow.Handler.Requests[1];
            Assert.Equal("https://tenant.auth0.com/oauth/token", poll.Uri.AbsoluteUri);
            Assert.Equal("urn:ietf:params:oauth:grant-type:device_code", poll.FormValue("grant_type"));
            Assert.Equal(DeviceCode, poll.FormValue("device_code"));
            Assert.Equal("client-id", poll.FormValue("client_id"));
            Assert.Equal([5, 10], flow.PollTimes);
        }

        [Fact]
        [DisplayName("AuthorizeAsync returns the tokens without reading the user or the ID token")]
        public async Task AuthorizeAsync_Approved_ReturnsTokensOnly()
        {
            string token = $$"""{"access_token":"access","id_token":"{{TestIdToken.Create("""{"aud":"another-client"}""")}}"}""";
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, token);

            var result = await flow.CreateClient(CreateOptions("Google")).AuthorizeAsync(flow.ShowAsync);

            Assert.True(result.IsSuccess);
            Assert.Equal("Google", result.ProviderName);
            Assert.Equal("access", result.Token.AccessToken);
            Assert.Empty(result.CallbackParameters);
            Assert.Equal(2, flow.Handler.Requests.Count);
        }

        [Fact]
        [DisplayName("SignInAsync signs in with the options of any OAuth2 provider that has a device endpoint and maps its user")]
        public async Task SignInAsync_OAuth2Options_ReturnsMappedUser()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson).User("""{"account_id":"a-1","display_name":"Ada"}""");
            var options = TestOptions.CreateOAuth2(string.Empty, "secret");
            options.DeviceAuthorizationEndpoint = "https://oauth2.example.com/device?tenant=a";

            var result = await flow.CreateClient(options).SignInAsync(flow.ShowAsync);

            Assert.True(result.IsSuccess);
            Assert.Equal("Example", result.ProviderName);
            Assert.Equal("a-1", result.UserInfo!.UserId);
            Assert.Equal("https://oauth2.example.com/device?tenant=a", flow.Handler.Requests[0].Uri.AbsoluteUri);
            Assert.All(flow.Handler.Requests, request => Assert.Null(request.FormValue("client_secret")));
        }

        [Theory]
        [DisplayName("The constructor needs no redirect URI")]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("not a uri")]
        public void Constructor_NoRedirectUri_Succeeds(string? redirectUri)
        {
            var options = CreateOptions("GitHub");
            options.RedirectUri = redirectUri!;

            Assert.NotNull(new DeviceOAuth2Client(options));
        }

        [Theory]
        [DisplayName("The constructor refuses a provider without a device authorization endpoint and names the other clients")]
        [InlineData("Facebook")]
        [InlineData("LINE")]
        [InlineData("OpenID Connect")]
        public void Constructor_NoDeviceEndpoint_ThrowsArgumentException(string providerName)
        {
            var exception = Assert.Throws<ArgumentException>(() => new DeviceOAuth2Client(CreateOptions(providerName)));

            Assert.Contains(providerName, exception.Message, StringComparison.Ordinal);
            Assert.Contains(nameof(LoopbackOAuth2Client), exception.Message, StringComparison.Ordinal);
            Assert.Contains(nameof(OAuth2OptionsBase.DeviceAuthorizationEndpoint), exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        [DisplayName("The constructor refuses Sign in with Apple, even with a device authorization endpoint")]
        public void Constructor_Apple_ThrowsArgumentException()
        {
            var options = new AppleOAuth2Options
            {
                ClientId = "client-id",
                ClientSecret = "secret",
                DeviceAuthorizationEndpoint = "https://appleid.apple.com/device"
            };

            Assert.Throws<ArgumentException>(() => new DeviceOAuth2Client(options));
        }

        [Theory]
        [DisplayName("The constructor refuses a built-in provider with only one of its two endpoints moved to another host")]
        [InlineData("GitHub")]
        [InlineData("Google")]
        [InlineData("Azure")]
        [InlineData("Auth0")]
        [InlineData("Okta")]
        public void Constructor_EndpointsOnTwoHosts_ThrowsArgumentException(string providerName)
        {
            var options = CreateOptions(providerName);
            Assert.NotNull(new DeviceOAuth2Client(options));
            options.TokenEndpoint = "https://login.corp.example.com/token";

            var exception = Assert.Throws<ArgumentException>(() => new DeviceOAuth2Client(options));
            options.DeviceAuthorizationEndpoint = "https://LOGIN.corp.example.com/device";

            Assert.Contains(nameof(OAuth2OptionsBase.DeviceAuthorizationEndpoint), exception.Message, StringComparison.Ordinal);
            Assert.NotNull(new DeviceOAuth2Client(options));
        }

        [Fact]
        [DisplayName("An OAuth2 provider may have its two endpoints on different hosts")]
        public void Constructor_OAuth2OptionsOnTwoHosts_Succeeds()
        {
            var options = TestOptions.CreateOAuth2(string.Empty, string.Empty);
            options.DeviceAuthorizationEndpoint = "https://device.example.net/code";

            Assert.NotNull(new DeviceOAuth2Client(options));
        }

        [Fact]
        [DisplayName("The constructor refuses null options, an empty client ID and a parameter that the library sets")]
        public void Constructor_InvalidOptions_Throws()
        {
            var noClientId = CreateOptions("GitHub");
            noClientId.ClientId = " ";
            var reserved = CreateOptions("GitHub");
            reserved.AuthorizationParameters["Client_Id"] = "other";
            var scope = CreateOptions("GitHub");
            scope.AuthorizationParameters["scope"] = "repo";

            Assert.Throws<ArgumentNullException>(() => new DeviceOAuth2Client(null!));
            Assert.Throws<ArgumentException>(() => new DeviceOAuth2Client(noClientId));
            Assert.Throws<ArgumentException>(() => new DeviceOAuth2Client(reserved));
            Assert.Throws<ArgumentException>(() => new DeviceOAuth2Client(scope));
        }

        [Fact]
        [DisplayName("The options are copied when the client is created")]
        public async Task Constructor_OptionsChangedLater_HaveNoEffect()
        {
            var flow = new Flow().Code("""{"error":"invalid_client"}""");
            var options = CreateOptions("GitHub");
            var client = flow.CreateClient(options);
            options.DeviceAuthorizationEndpoint = "https://changed.example.com/device";

            await client.SignInAsync(flow.ShowAsync);

            Assert.Equal("https://github.com/login/device/code", Assert.Single(flow.Handler.Requests).Uri.AbsoluteUri);
        }

        [Theory]
        [DisplayName("A client secret that is set is sent only to a provider that requires one from a public client, in both requests")]
        [InlineData("Google", true)]
        [InlineData("Azure", false)]
        [InlineData("Auth0", false)]
        [InlineData("Okta", false)]
        public async Task SignInAsync_ClientSecretSet_FollowsProvider(string providerName, bool sent)
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson);

            await flow.CreateClient(CreateOptions(providerName, "secret")).AuthorizeAsync(flow.ShowAsync);

            Assert.All(flow.Handler.Requests, request => Assert.Equal(sent ? "secret" : null, request.FormValue("client_secret")));
        }

        [Fact]
        [DisplayName("A provider that requires the client secret in the Authorization header gets it there in both requests")]
        public async Task SignInAsync_ClientSecretBasic_SendsHeader()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson);
            var options = TestOptions.CreateOAuth2(string.Empty, "secret");
            options.DeviceAuthorizationEndpoint = "https://oauth2.example.com/device";
            options.RequiresClientSecret = true;
            options.ClientAuthentication = ClientAuthenticationMethod.ClientSecretBasic;

            await flow.CreateClient(options).AuthorizeAsync(flow.ShowAsync);

            string expected = Convert.ToBase64String(Encoding.UTF8.GetBytes("client-id:secret"));
            Assert.Equal(2, flow.Handler.Requests.Count);
            Assert.All(flow.Handler.Requests, request =>
            {
                Assert.Equal(expected, request.Authorization!.Parameter);
                Assert.Null(request.FormValue("client_secret"));
            });
        }

        [Fact]
        [DisplayName("GitHub signs in and refreshes without a client secret")]
        public async Task RefreshTokenAsync_GitHubWithoutSecret_SendsNone()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson).Poll(HttpStatusCode.OK, """{"access_token":"new","refresh_token":"new-refresh"}""");
            var client = flow.CreateClient(CreateOptions("GitHub"));

            var result = await client.AuthorizeAsync(flow.ShowAsync);
            var refreshed = await client.RefreshTokenAsync(result.Token!.RefreshToken!);

            Assert.Equal("new-refresh", refreshed.RefreshToken);
            Assert.Equal("refresh_token", flow.Handler.Requests[2].FormValue("grant_type"));
            Assert.Equal("refresh", flow.Handler.Requests[2].FormValue("refresh_token"));
            Assert.All(flow.Handler.Requests, request =>
            {
                Assert.Null(request.FormValue("client_secret"));
                Assert.Null(request.Authorization);
            });
        }

        [Fact]
        [DisplayName("The device request carries the authorization parameters, the polls do not, and an empty scope list sends no scope")]
        public async Task SignInAsync_AuthorizationParameters_GoToDeviceEndpointOnly()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson);
            var options = CreateOptions("Auth0");
            options.Scopes = [];
            options.AuthorizationParameters["audience"] = "https://api.example.com";

            await flow.CreateClient(options).AuthorizeAsync(flow.ShowAsync);

            Assert.Equal("https://api.example.com", flow.Handler.Requests[0].FormValue("audience"));
            Assert.Null(flow.Handler.Requests[0].FormValue("scope"));
            Assert.Null(flow.Handler.Requests[1].FormValue("audience"));
        }

        [Theory]
        [DisplayName("The interval of the response is used, and five seconds when it has none that can be used")]
        [InlineData("\"interval\":7", 7)]
        [InlineData("\"interval\":\"7\"", 7)]
        [InlineData("\"other\":1", 5)]
        [InlineData("\"interval\":0", 5)]
        [InlineData("\"interval\":-1", 5)]
        [InlineData("\"interval\":null", 5)]
        public async Task SignInAsync_Interval_IsWaitedBeforeEachPoll(string interval, double expected)
        {
            var flow = new Flow().Code(CodeResponse.Replace("\"interval\":5", interval))
                .Poll(HttpStatusCode.BadRequest, Pending)
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([expected, 2 * expected], flow.PollTimes);
        }

        [Theory]
        [DisplayName("slow_down adds five seconds, or takes the interval of the response when it is longer, for all later polls")]
        [InlineData("""{"error":"slow_down"}""", 10)]
        [InlineData("""{"error":"slow_down","interval":12}""", 12)]
        [InlineData("""{"error":"slow_down","interval":3}""", 10)]
        public async Task SignInAsync_SlowDown_LengthensInterval(string body, double interval)
        {
            var flow = new Flow().Code()
                .Poll((HttpStatusCode)429, body)
                .Poll(HttpStatusCode.OK, Pending)
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([5, 5 + interval, 5 + (2 * interval)], flow.PollTimes);
        }

        [Theory]
        [DisplayName("A pending sign-in is recognized by its error code with every status code that a provider uses")]
        [InlineData(200)]
        [InlineData(400)]
        [InlineData(403)]
        [InlineData(428)]
        [InlineData(429)]
        [InlineData(503)]
        public async Task SignInAsync_PendingWithAnyStatus_KeepsInterval(int statusCode)
        {
            var flow = new Flow().Code()
                .Poll((HttpStatusCode)statusCode, Pending)
                .Poll((HttpStatusCode)statusCode, Pending)
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("Google")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([5, 10, 15], flow.PollTimes);
        }

        [Fact]
        [DisplayName("While the provider cannot be reached each wait doubles up to a minute, and the next answer restores the interval")]
        public async Task SignInAsync_ProviderUnreachable_BacksOffAndRecovers()
        {
            var flow = new Flow().Code()
                .PollFails(new HttpRequestException("offline"))
                .PollFails(new WebException("connection reset"))
                .PollFails(new TaskCanceledException("timed out"))
                .Poll(HttpStatusCode.ServiceUnavailable, "<html>")
                .Poll(HttpStatusCode.InternalServerError, """{"error":"server_error"}""")
                .Poll(HttpStatusCode.OK, "<html>captive portal</html>")
                .Poll(HttpStatusCode.NotFound, "{}")
                .Poll(HttpStatusCode.BadRequest, Pending)
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([5, 15, 35, 75, 135, 195, 255, 315, 320], flow.PollTimes);
        }

        [Fact]
        [DisplayName("An interval longer than a minute is kept while the provider cannot be reached")]
        public async Task SignInAsync_LongInterval_IsNeverShortened()
        {
            var flow = new Flow().Code(CodeResponse.Replace("\"interval\":5", "\"interval\":100"))
                .PollFails(new HttpRequestException("offline"))
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([100, 200], flow.PollTimes);
        }

        [Fact]
        [DisplayName("The sign-in ends when the code expires, without waiting longer or polling again, and keeps the last failure")]
        public async Task SignInAsync_CodeExpires_ReturnsTimeoutException()
        {
            var failure = new HttpRequestException("offline");
            var flow = new Flow().Code(CodeResponse.Replace("900", "12")).PollFails(failure);

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);

            Assert.False(result.IsSuccess);
            Assert.Same(failure, Assert.IsType<TimeoutException>(result.Exception).InnerException);
            Assert.Equal(12, flow.Clock.Seconds);
            Assert.Equal([5], flow.PollTimes);
        }

        [Fact]
        [DisplayName("Less than a millisecond before the code expires, the client neither spins nor polls sooner than the interval")]
        public async Task SignInAsync_LessThanAMillisecondLeft_WaitsWithoutPolling()
        {
            var flow = new Flow { Clock = { WaitsWholeMilliseconds = true } }
                .Code(CodeResponse.Replace("900", "2").Replace("\"interval\":5", "\"interval\":1"));
            for (int i = 0; i < 20; i++)
                flow.Poll(HttpStatusCode.OK, Pending);
            // The first request takes a part of a millisecond, so the time that is left is not whole milliseconds.
            flow.Clock.OnDelay = _ =>
            {
                if (flow.Clock.Delays == 0)
                    flow.Clock.Advance(TimeSpan.FromMilliseconds(0.1));
            };

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);

            Assert.IsType<TimeoutException>(result.Exception);
            Assert.Single(flow.PollTimes);
            Assert.InRange(flow.Clock.Delays, 2, 4);
        }

        [Fact]
        [DisplayName("A device that was suspended past the lifetime of the code does not poll again")]
        public async Task SignInAsync_SuspendedPastExpiry_ReturnsTimeoutException()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, Pending);
            flow.Clock.OnDelay = seconds =>
            {
                if (seconds >= 5)
                    flow.Clock.Advance(TimeSpan.FromHours(1));
            };

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);

            Assert.IsType<TimeoutException>(result.Exception);
            Assert.Equal([5], flow.PollTimes);
        }

        [Fact]
        [DisplayName("A device that was suspended for less than the lifetime of the code polls when it resumes and signs in")]
        public async Task SignInAsync_SuspendedBeforeExpiry_SignsIn()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, Pending).Poll(HttpStatusCode.OK, TokenJson);
            flow.Clock.OnDelay = seconds =>
            {
                if (seconds >= 5)
                    flow.Clock.Advance(TimeSpan.FromMinutes(10));
            };

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([5, 610], flow.PollTimes);
        }

        [Fact]
        [DisplayName("A clock that is set back neither stops the polling nor polls faster")]
        public async Task SignInAsync_ClockSetBack_KeepsPolling()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, Pending).Poll(HttpStatusCode.OK, TokenJson);
            flow.Clock.OnDelay = seconds =>
            {
                if (seconds >= 5)
                    flow.Clock.Advance(TimeSpan.FromHours(-1));
            };

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal([5, 10 - 3600], flow.PollTimes);
        }

        [Theory]
        [DisplayName("When the user declines, the failed result keeps the error code of the provider")]
        [InlineData("access_denied", 400)]
        [InlineData("access_denied", 403)]
        [InlineData("access_denied", 200)]
        [InlineData("authorization_declined", 400)]
        public async Task SignInAsync_Declined_ReturnsProviderError(string code, int statusCode)
        {
            var flow = new Flow().Code().Poll((HttpStatusCode)statusCode, $$"""{"error":"{{code}}","error_description":"No."}""");

            var result = await flow.CreateClient(CreateOptions("Azure")).SignInAsync(flow.ShowAsync);

            var exception = Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Equal(code, exception.Error);
            Assert.Equal("No.", exception.ErrorDescription);
        }

        [Theory]
        [DisplayName("Any other error code, and a success without a usable token, ends the polling with a failed result")]
        [InlineData("""{"error":"invalid_client"}""", 401, "invalid_client")]
        [InlineData("""{"error":"invalid_grant"}""", 400, "invalid_grant")]
        [InlineData("""{"error":"incorrect_device_code"}""", 200, "incorrect_device_code")]
        [InlineData("""{"token_type":"Bearer"}""", 200, null)]
        [InlineData("""{"access_token":"access","token_type":"mac"}""", 200, null)]
        // No parameter is named `error`: its name and value in the test output read as an MSBuild error, which fails the device
        // test run on Windows although each test passes.
        public async Task SignInAsync_OtherError_StopsPolling(string body, int statusCode, string? code)
        {
            var flow = new Flow().Code().Poll((HttpStatusCode)statusCode, body);

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);

            Assert.Equal(code, Assert.IsType<OAuth2Exception>(result.Exception).Error);
            Assert.Equal([5], flow.PollTimes);
        }

        [Fact]
        [DisplayName("expired_token of the provider becomes a TimeoutException")]
        public async Task SignInAsync_ProviderReportsExpiry_ReturnsTimeoutException()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.BadRequest, """{"error":"expired_token"}""");

            var result = await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync);

            var exception = Assert.IsType<TimeoutException>(result.Exception);
            Assert.Equal("expired_token", Assert.IsType<OAuth2Exception>(exception.InnerException).Error);
        }

        [Theory]
        [DisplayName("An error of the device endpoint is a failed result, with status 200 as well, and nothing is shown")]
        [InlineData(200)]
        [InlineData(400)]
        [InlineData(500)]
        public async Task SignInAsync_DeviceEndpointError_ReturnsOAuth2Exception(int statusCode)
        {
            var flow = new Flow().Code("""{"error":"device_flow_disabled"}""", (HttpStatusCode)statusCode);

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);

            Assert.Equal("device_flow_disabled", Assert.IsType<OAuth2Exception>(result.Exception).Error);
            Assert.Null(flow.Shown);
        }

        [Fact]
        [DisplayName("Failing to request the code is a failed result and is not tried again")]
        public async Task SignInAsync_CodeRequestFails_ReturnsFailedResult()
        {
            var offline = new Flow();
            offline.Handler.Fail(new HttpRequestException("offline"));
            var reset = new Flow();
            reset.Handler.Fail(new WebException("connection reset"));
            var timeout = new Flow();
            timeout.Handler.Fail(new TaskCanceledException("timed out"));

            Assert.IsType<HttpRequestException>((await offline.CreateClient(CreateOptions("GitHub")).SignInAsync(offline.ShowAsync)).Exception);
            Assert.IsType<HttpRequestException>((await reset.CreateClient(CreateOptions("GitHub")).SignInAsync(reset.ShowAsync)).Exception);
            Assert.IsType<TaskCanceledException>((await timeout.CreateClient(CreateOptions("GitHub")).SignInAsync(timeout.ShowAsync)).Exception);
            Assert.IsType<HttpRequestException>((await SignInWithCodeAsync("<html>", HttpStatusCode.BadGateway)).Exception);
            Assert.IsType<JsonException>((await SignInWithCodeAsync("[]")).Exception);
            Assert.Single(offline.Handler.Requests);
        }

        [Fact]
        [DisplayName("The verification_url of Google is read when there is no verification_uri")]
        public async Task SignInAsync_VerificationUrl_IsRead()
        {
            var flow = new Flow().Code("""{"device_code":"d","user_code":"U","verification_url":"https://www.google.com/device","expires_in":1800,"interval":5}""")
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("Google")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Equal("https://www.google.com/device", flow.Shown!.VerificationUri.AbsoluteUri);
            Assert.Null(flow.Shown.VerificationUriComplete);
        }

        [Theory]
        [DisplayName("A verification address that is not an absolute https URI fails before the code is shown")]
        [InlineData("http://idp.example.com/device")]
        [InlineData("javascript:alert(1)")]
        [InlineData("file:///etc/passwd")]
        [InlineData("/device")]
        [InlineData("idp.example.com/device")]
        public async Task SignInAsync_VerificationUriNotHttps_ReturnsFailedResult(string address)
        {
            var result = await SignInWithCodeAsync(CodeResponse.Replace("\"https://idp.example.com/device\"", $"\"{address}\""));

            Assert.Null(Assert.IsType<OAuth2Exception>(result.Exception).Error);
        }

        [Fact]
        [DisplayName("A complete verification address that is not https is left out")]
        public async Task SignInAsync_CompleteUriNotHttps_IsLeftOut()
        {
            var flow = new Flow().Code(CodeResponse.Replace("https://idp.example.com/device?user", "http://idp.example.com/device?user"))
                .Poll(HttpStatusCode.OK, TokenJson);

            Assert.True((await flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(flow.ShowAsync)).IsSuccess);

            Assert.Null(flow.Shown!.VerificationUriComplete);
        }

        [Theory]
        [DisplayName("A device response without a required value fails and names the value, not the device code")]
        [InlineData("device_code")]
        [InlineData("user_code")]
        [InlineData("verification_uri")]
        [InlineData("expires_in")]
        public async Task SignInAsync_MissingField_ReturnsFailedResult(string field)
        {
            var result = await SignInWithCodeAsync(CodeResponse.Replace($"\"{field}\"", "\"x\""));

            var exception = Assert.IsType<OAuth2Exception>(result.Exception);
            Assert.Contains($"'{field}'", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(DeviceCode, exception.ToString(), StringComparison.Ordinal);
        }

        [Theory]
        [DisplayName("A user code with a control character, which could change what a terminal shows, is not shown")]
        [InlineData("\\u001b[2J")]
        [InlineData("\\r\\n")]
        [InlineData("\\u009b")]
        public async Task SignInAsync_ControlCharacterInUserCode_ReturnsFailedResult(string characters)
        {
            var result = await SignInWithCodeAsync(CodeResponse.Replace("\"WDJB-MJHT\"", $"\"WDJB{characters}\""));

            Assert.IsType<OAuth2Exception>(result.Exception);
        }

        [Fact]
        [DisplayName("The device code reaches neither the code that is shown nor the exceptions of the polling")]
        public async Task SignInAsync_Failure_DoesNotExposeDeviceCode()
        {
            string echo = $$"""{"error":"invalid_grant","error_description":"The code is not valid."}""";
            var flow = new Flow().Code().Poll(HttpStatusCode.BadRequest, echo);

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);

            Assert.DoesNotContain(DeviceCode, result.Exception!.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(DeviceCode, flow.Shown!.ToString()!, StringComparison.Ordinal);
            Assert.All(
                typeof(DeviceCodeInfo).GetProperties(),
                property => Assert.NotEqual(DeviceCode, Convert.ToString(property.GetValue(flow.Shown), CultureInfo.InvariantCulture)));
        }

        [Theory]
        [DisplayName("An ID token for another client, from another issuer, or with another subject than the user fails the sign-in")]
        [InlineData("""{"aud":"another-client","iss":"https://accounts.google.com","sub":"user-1"}""", false)]
        [InlineData("""{"aud":"client-id","iss":"https://evil.example.com","sub":"user-1"}""", false)]
        [InlineData("""{"aud":["client-id","other"],"azp":"other","iss":"https://accounts.google.com","sub":"user-1"}""", false)]
        [InlineData("""{"aud":"client-id","iss":"https://accounts.google.com","sub":"user-2"}""", false)]
        [InlineData("""{"aud":"client-id","iss":"https://accounts.google.com","sub":"user-1"}""", true)]
        public async Task SignInAsync_IdToken_IsChecked(string claims, bool accepted)
        {
            var flow = new Flow().Code()
                .Poll(HttpStatusCode.OK, $$"""{"access_token":"access","id_token":"{{TestIdToken.Create(claims)}}"}""")
                .User();

            var result = await flow.CreateClient(CreateOptions("Google")).SignInAsync(flow.ShowAsync);

            Assert.Equal(accepted, result.IsSuccess);
            if (!accepted)
                Assert.IsType<OAuth2Exception>(result.Exception);
        }

        [Fact]
        [DisplayName("An OpenID Connect provider without a user information endpoint needs an ID token here as well")]
        public async Task SignInAsync_OidcWithoutIdToken_ReturnsFailedResult()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson);
            var options = CreateOptions("OpenID Connect");
            options.UserInfoEndpoint = string.Empty;
            options.DeviceAuthorizationEndpoint = "https://idp.example.com/device";

            var result = await flow.CreateClient(options).SignInAsync(flow.ShowAsync);

            Assert.IsType<OAuth2Exception>(result.Exception);
        }

        [Fact]
        [DisplayName("A failure to read the user after the approval is a failed result")]
        public async Task SignInAsync_UserInfoFails_ReturnsFailedResult()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson);
            flow.Handler.Respond(HttpStatusCode.InternalServerError, string.Empty);

            var result = await flow.CreateClient(CreateOptions("Auth0")).SignInAsync(flow.ShowAsync);

            Assert.IsType<HttpRequestException>(result.Exception);
        }

        [Fact]
        [DisplayName("The polling starts only after the function that shows the code has completed")]
        public async Task SignInAsync_ShowCodePending_DoesNotPoll()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson);
            var shown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var showing = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var signIn = flow.CreateClient(CreateOptions("GitHub")).AuthorizeAsync(_ =>
            {
                showing.SetResult(true);
                return shown.Task;
            });
            await showing.Task.WithTimeout();

            Assert.Single(flow.Handler.Requests);
            Assert.False(signIn.IsCompleted);
            shown.SetResult(true);
            Assert.True((await signIn.WithTimeout()).IsSuccess);
        }

        [Fact]
        [DisplayName("An exception of the function that shows the code propagates, except a cancellation, which is a failed result")]
        public async Task SignInAsync_ShowCodeThrows_PropagatesOrCancels()
        {
            var client = new Flow().Code().Code().Code().Code().CreateClient(CreateOptions("GitHub"));

            await Assert.ThrowsAsync<HttpRequestException>(() => client.SignInAsync(_ => throw new HttpRequestException("from the application")));
            await Assert.ThrowsAsync<TimeoutException>(() => client.SignInAsync(_ => Task.FromException(new TimeoutException())));
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.SignInAsync(_ => null!));
            Assert.IsType<OperationCanceledException>((await client.SignInAsync(_ => throw new OperationCanceledException())).Exception);
        }

        [Fact]
        [DisplayName("SignInAsync and AuthorizeAsync refuse a null function")]
        public async Task SignInAsync_NullFunction_ThrowsArgumentNullException()
        {
            var client = new DeviceOAuth2Client(CreateOptions("GitHub"));

            await Assert.ThrowsAsync<ArgumentNullException>(() => client.SignInAsync(null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => client.AuthorizeAsync(null!));
        }

        [Fact]
        [DisplayName("A canceled token starts nothing and becomes a failed result")]
        public async Task SignInAsync_CanceledBefore_SendsNothing()
        {
            var flow = new Flow();

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync, new CancellationToken(canceled: true));

            Assert.IsType<OperationCanceledException>(result.Exception);
            Assert.Empty(flow.Handler.Requests);
        }

        [Fact]
        [DisplayName("Canceling while the client waits ends the polling with a failed result")]
        public async Task SignInAsync_CanceledWhileWaiting_ReturnsFailedResult()
        {
            using var cancellation = new CancellationTokenSource();
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, Pending);
            flow.Clock.OnDelay = seconds =>
            {
                if (seconds >= 5)
                    cancellation.Cancel();
            };

            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync, cancellation.Token);

            Assert.IsType<OperationCanceledException>(result.Exception, exactMatch: false);
            Assert.Equal([5], flow.PollTimes);
        }

        [Theory]
        [DisplayName("Canceling during any request ends the sign-in with a failed result")]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public async Task SignInAsync_CanceledDuringRequest_ReturnsFailedResult(int request)
        {
            using var cancellation = new CancellationTokenSource();
            var flow = new Flow();
            if (request > 0)
                flow.Code();
            if (request > 1)
                flow.Poll(HttpStatusCode.OK, TokenJson);
            flow.Handler.Hang();

            var signIn = flow.CreateClient(CreateOptions("Auth0")).SignInAsync(flow.ShowAsync, cancellation.Token);
            await flow.Handler.Hanging.WithTimeout();
            cancellation.Cancel();
            var result = await signIn.WithTimeout();

            Assert.False(result.IsSuccess);
            Assert.IsType<OperationCanceledException>(result.Exception, exactMatch: false);
        }

        [Fact]
        [DisplayName("A second sign-in on the same client is refused while the first is in progress, and accepted afterwards")]
        public async Task SignInAsync_AlreadyInProgress_ThrowsInvalidOperationException()
        {
            var flow = new Flow().Code().Poll(HttpStatusCode.OK, TokenJson).Code().Poll(HttpStatusCode.OK, TokenJson);
            var client = flow.CreateClient(CreateOptions("GitHub"));

            var first = await client.AuthorizeAsync(async _ =>
                await Assert.ThrowsAsync<InvalidOperationException>(() => client.SignInAsync(flow.ShowAsync)));

            Assert.True(first.IsSuccess);
            Assert.True((await client.AuthorizeAsync(flow.ShowAsync)).IsSuccess);
        }

        [Fact]
        [DisplayName("The clock of the system waits for the time span and stops when canceled")]
        public async Task SystemClock_Delay_WaitsAndCancels()
        {
            var clock = DeviceClock.System;
            var start = clock.UtcNow;

            await clock.DelayAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None).WithTimeout();

            Assert.True(clock.UtcNow - start >= TimeSpan.FromMilliseconds(30));
            Assert.Equal(TimeSpan.Zero, start.Offset);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => clock.DelayAsync(TimeSpan.FromMinutes(5), new CancellationToken(canceled: true)).WithTimeout());
        }

        private static async Task<AuthorizationResult> SignInWithCodeAsync(string body, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            var flow = new Flow().Code(body, statusCode);
            var result = await flow.CreateClient(CreateOptions("GitHub")).SignInAsync(flow.ShowAsync);
            Assert.False(result.IsSuccess);
            Assert.Null(flow.Shown);
            Assert.Single(flow.Handler.Requests);
            return result;
        }

        private static OAuth2OptionsBase CreateOptions(string providerName, string clientSecret = "")
        {
            return TestOptions.Create(providerName, string.Empty, clientSecret);
        }

        // The responses of one sign-in in order, and the time of each poll.
        private sealed class Flow
        {
            public StubHttpMessageHandler Handler { get; } = new();

            public FakeDeviceClock Clock { get; } = new();

            public List<double> PollTimes { get; } = [];

            public DeviceCodeInfo? Shown { get; private set; }

            public Flow Code(string body = CodeResponse, HttpStatusCode statusCode = HttpStatusCode.OK)
            {
                Handler.Respond(statusCode, body);
                return this;
            }

            public Flow Poll(HttpStatusCode statusCode, string body)
            {
                Handler.Respond(statusCode, body, () => PollTimes.Add(Clock.Seconds));
                return this;
            }

            public Flow PollFails(Exception exception)
            {
                Handler.Respond(HttpStatusCode.OK, string.Empty, () =>
                {
                    PollTimes.Add(Clock.Seconds);
                    throw exception;
                });
                return this;
            }

            public Flow User(string body = UserJson)
            {
                Handler.Respond(HttpStatusCode.OK, body);
                return this;
            }

            public DeviceOAuth2Client CreateClient(OAuth2OptionsBase options)
            {
                return new DeviceOAuth2Client(options, Handler.CreateClient(), Clock);
            }

            public Task ShowAsync(DeviceCodeInfo code)
            {
                Shown = code;
                return Task.CompletedTask;
            }
        }
    }
}
