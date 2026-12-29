using System.ComponentModel;
using System.Net;
using System.Text.Json;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests when <see cref="TokenSession"/> refreshes, how callers share a refresh, and what each failure does (ADR-016).
    /// </summary>
    public class TokenSessionTests
    {
        private static readonly TimeSpan s_almostExpired = TimeSpan.FromMinutes(56);
        private static readonly TimeSpan s_expired = TimeSpan.FromMinutes(61);

        [Fact]
        [DisplayName("A token that is not about to expire is returned without a refresh")]
        public async Task GetAccessToken_FreshToken_ReturnsIt()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(TimeSpan.FromMinutes(54));

            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.Empty(test.Refresh.Sent);
            Assert.Equal(1, test.Changes);
        }

        [Fact]
        [DisplayName("A token is refreshed five minutes before it expires, and the next refresh uses the new refresh token")]
        public async Task GetAccessToken_AboutToExpire_RefreshesWithLatestToken()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2)).Answer(TokenSessionHarness.Token(3));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            test.Clock.Advance(TimeSpan.FromMinutes(55));
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            test.Clock.Advance(TimeSpan.FromMinutes(55));
            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());

            Assert.Equal(["refresh-1", "refresh-2"], test.Refresh.Sent);
            Assert.False(test.Refresh.WasCancelable);
            Assert.Equal(1, test.Changes);
        }

        [Fact]
        [DisplayName("The refresh token and the scope stay when the response has none")]
        public async Task GetAccessToken_ResponseWithoutRefreshToken_KeepsOldOne()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2, withRefreshToken: false)).Answer(TokenSessionHarness.Token(3));
            await test.Session.StartAsync(new TokenResponse("access-1", "Bearer", TimeSpan.FromHours(1), "refresh-1", scope: "drive"));

            test.Clock.Advance(s_almostExpired);
            await test.Session.GetAccessTokenAsync();
            Assert.Equal("drive", StoredToken.Deserialize(test.Store.Value, out _)!.Scope);
            test.Clock.Advance(s_almostExpired);
            await test.Session.GetAccessTokenAsync();

            Assert.Equal(["refresh-1", "refresh-1"], test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("A token with a short lifetime is not refreshed before half of it has passed")]
        public async Task GetAccessToken_ShortLifetime_IsNotRefreshedEachTime()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2, lifetimeSeconds: 300));
            await test.Session.StartAsync(TokenSessionHarness.Token(1, lifetimeSeconds: 300));

            test.Clock.Advance(TimeSpan.FromSeconds(149));
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            test.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("A provider that issues tokens without any lifetime does not make the session refresh in a loop")]
        public async Task GetAccessToken_ZeroLifetime_RefreshesOncePerCall()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2, lifetimeSeconds: 0)).Answer(TokenSessionHarness.Token(3, lifetimeSeconds: 0));
            await test.Session.StartAsync(TokenSessionHarness.Token(1, lifetimeSeconds: 0));

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync().WithTimeout());
            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync().WithTimeout());
        }

        [Fact]
        [DisplayName("A token without an expiration time is used until an API refuses it")]
        public async Task GetAccessToken_NoExpiration_RefreshesOnlyWhenRejected()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2, lifetimeSeconds: null));
            await test.Session.StartAsync(TokenSessionHarness.Token(1, lifetimeSeconds: null));
            test.Clock.Advance(TimeSpan.FromDays(400));

            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.Equal("access-2", await test.Session.ReplaceAccessTokenAsync("access-1"));
        }

        [Fact]
        [DisplayName("The margin before the expiration can be set")]
        public async Task GetAccessToken_CustomMargin_IsUsed()
        {
            var test = new TokenSessionHarness(configure: options => options.RefreshBeforeExpiration = TimeSpan.Zero);
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            test.Clock.Advance(TimeSpan.FromMinutes(59));
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            test.Clock.Advance(TimeSpan.FromMinutes(1));
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("A lifetime outside the range of dates means never, or long ago")]
        public async Task GetAccessToken_ExtremeLifetimes_AreHandled()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(new TokenResponse("access-1", expiresIn: TimeSpan.MaxValue));
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());

            await test.Session.StartAsync(new TokenResponse("access-1", expiresIn: TimeSpan.MinValue));
            Assert.False(await test.Session.IsSignedInAsync());
            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("A hundred callers at once share one refresh")]
        public async Task GetAccessToken_ManyCallers_RefreshOnce()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);

            var callers = Enumerable.Range(0, 100).Select(_ => Task.Run(() => test.Session.GetAccessTokenAsync())).ToArray();
            await test.Refresh.Started.WithTimeout();
            answer.SetResult(TokenSessionHarness.Token(2));

            Assert.All(await Task.WhenAll(callers).WithTimeout(), token => Assert.Equal("access-2", token));
            Assert.Single(test.Refresh.Sent);
            Assert.False(test.Store.Overlapped);
        }

        [Fact]
        [DisplayName("A hundred callers whose token was refused share one refresh, however late they ask")]
        public async Task ReplaceAccessToken_ManyCallers_RefreshOnce()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            var callers = Enumerable.Range(0, 100).Select(_ => Task.Run(() => test.Session.ReplaceAccessTokenAsync("access-1"))).ToArray();

            Assert.All(await Task.WhenAll(callers).WithTimeout(), token => Assert.Equal("access-2", token));
            Assert.Single(test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("A caller that cancels stops waiting, while the refresh goes on and its token is kept for the others")]
        public async Task GetAccessToken_FirstCallerCancels_RefreshCompletes()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            using var source = new CancellationTokenSource();

            var first = test.Session.GetAccessTokenAsync(source.Token);
            await test.Refresh.Started.WithTimeout();
            var second = test.Session.GetAccessTokenAsync();
            await source.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WithTimeout());
            Assert.False(second.IsCompleted);
            answer.SetResult(TokenSessionHarness.Token(2));

            Assert.Equal("access-2", await second.WithTimeout());
            Assert.Equal("refresh-2", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
        }

        [Fact]
        [DisplayName("The new token is kept when every caller has canceled")]
        public async Task GetAccessToken_OnlyCallerCancels_TokenIsKept()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            using var source = new CancellationTokenSource();

            var caller = test.Session.GetAccessTokenAsync(source.Token);
            await test.Refresh.Started.WithTimeout();
            await source.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => caller.WithTimeout());
            answer.SetResult(TokenSessionHarness.Token(2));

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync().WithTimeout());
            Assert.Single(test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("A token that was canceled before the call starts no refresh and changes nothing")]
        public async Task Methods_CanceledBefore_DoNothing()
        {
            var test = new TokenSessionHarness(configure: options => options.Revoke = (_, _, _) => Task.CompletedTask);
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_almostExpired);
            var canceled = new CancellationToken(canceled: true);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.Session.GetAccessTokenAsync(canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.Session.ReplaceAccessTokenAsync("access-1", canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.Session.IsSignedInAsync(canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.Session.StartAsync(TokenSessionHarness.Token(9), canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.Session.SignOutAsync(canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.Session.RevokeAndSignOutAsync(canceled));

            Assert.Empty(test.Refresh.Sent);
            Assert.True(await test.Session.IsSignedInAsync());
            Assert.Equal("access-1", StoredToken.Deserialize(test.Store.Value, out _)!.AccessToken);
        }

        [Fact]
        [DisplayName("Without a sign-in only a sign-in helps")]
        public async Task GetAccessToken_NotSignedIn_Throws()
        {
            var test = new TokenSessionHarness();

            Assert.False(await test.Session.IsSignedInAsync());
            var exception = await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Null(exception.Error);
            Assert.Equal(0, test.Changes);
        }

        [Fact]
        [DisplayName("An expired token without a refresh token ends the sign-in and is deleted")]
        public async Task GetAccessToken_ExpiredWithoutRefreshToken_EndsSignIn()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1, withRefreshToken: false));

            test.Clock.Advance(s_almostExpired);
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.True(await test.Session.IsSignedInAsync());
            test.Clock.Advance(TimeSpan.FromMinutes(5));
            Assert.False(await test.Session.IsSignedInAsync());
            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Null(test.Store.Value);
            Assert.Equal(2, test.Changes);
            Assert.Empty(test.Refresh.Sent);
        }

        [Theory]
        [DisplayName("An error that means that the refresh token is invalid ends the sign-in")]
        [InlineData("invalid_grant")]
        [InlineData("bad_refresh_token")]
        [InlineData("custom_code")]
        public async Task GetAccessToken_RefreshTokenRefused_EndsSignIn(string code)
        {
            var test = new TokenSessionHarness(configure: options => options.IsSignInRequired = ex => ex.Error == "custom_code");
            var refusal = new OAuth2Exception("Refused.", code, "Details.");
            test.Refresh.Fail(refusal);
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_almostExpired);

            var exception = await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Same(refusal, exception.InnerException);
            Assert.Equal(code, exception.Error);
            Assert.Equal("Details.", exception.ErrorDescription);
            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Null(test.Store.Value);
            Assert.Equal(2, test.Changes);
        }

        public static TheoryData<string> TemporaryFailures => ["http", "timeout", "json", "invalid_client", "web"];

        [Theory]
        [DisplayName("After a temporary failure the old token is used until it expires, with ten seconds between the attempts")]
        [MemberData(nameof(TemporaryFailures))]
        public async Task GetAccessToken_TemporaryFailure_UsesOldTokenAndPauses(string kind)
        {
            var test = new TokenSessionHarness();
            var failure = CreateFailure(kind);
            test.Refresh.Fail(failure).Fail(failure).Fail(failure).Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_almostExpired);

            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            test.Clock.Advance(TimeSpan.FromSeconds(9));
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.Single(test.Refresh.Sent);

            test.Clock.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.Equal(2, test.Refresh.Sent.Count);

            // Once the token has expired, the failure reaches the caller, and the next call tries again at once.
            test.Clock.Advance(TimeSpan.FromMinutes(5));
            Assert.Same(failure, await Assert.ThrowsAnyAsync<Exception>(() => test.Session.GetAccessTokenAsync()));
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Equal(1, test.Changes);
        }

        [Fact]
        [DisplayName("A clock that is set back does not prolong the pause")]
        public async Task GetAccessToken_ClockSetBack_EndsPause()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Fail(new HttpRequestException()).Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_almostExpired);
            await test.Session.GetAccessTokenAsync();

            test.Clock.Advance(TimeSpan.FromSeconds(-30));
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("An unexpected exception of the refresh function is not hidden behind the old token")]
        public async Task GetAccessToken_UnexpectedFailure_Propagates()
        {
            var test = new TokenSessionHarness();
            var failure = new NotSupportedException();
            test.Refresh.Fail(failure).Answer(null!).Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_almostExpired);

            Assert.Same(failure, await Assert.ThrowsAsync<NotSupportedException>(() => test.Session.GetAccessTokenAsync()));
            await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.GetAccessTokenAsync());
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("A refused token is not returned again after a failed refresh, while other callers still get it")]
        public async Task ReplaceAccessToken_TemporaryFailure_Throws()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_almostExpired);

            var rejected = test.Session.ReplaceAccessTokenAsync("access-1");
            await test.Refresh.Started.WithTimeout();
            var other = test.Session.GetAccessTokenAsync();
            answer.SetException(new HttpRequestException());

            await Assert.ThrowsAsync<HttpRequestException>(() => rejected.WithTimeout());
            Assert.Equal("access-1", await other.WithTimeout());
        }

        [Fact]
        [DisplayName("A refused token that is no longer the current one is replaced without a refresh")]
        public async Task ReplaceAccessToken_AlreadyRefreshed_ReturnsCurrent()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(2));

            Assert.Equal("access-2", await test.Session.ReplaceAccessTokenAsync("access-1"));
            Assert.Empty(test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("Without a refresh token a refused token cannot be replaced, but the user stays signed in")]
        public async Task ReplaceAccessToken_NoRefreshToken_KeepsToken()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1, withRefreshToken: false));

            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.ReplaceAccessTokenAsync("access-1"));

            Assert.True(await test.Session.IsSignedInAsync());
            Assert.NotNull(test.Store.Value);
            Assert.Equal(1, test.Changes);
        }

        [Fact]
        [DisplayName("A sign-in during a refresh wins: the callers get its token, and the old result is dropped")]
        public async Task StartAsync_DuringRefresh_DropsOldResult()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);

            var caller = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();
            await test.Session.StartAsync(TokenSessionHarness.Token(7));
            answer.SetResult(TokenSessionHarness.Token(2));

            Assert.Equal("access-7", await caller.WithTimeout());
            Assert.Equal("access-7", StoredToken.Deserialize(test.Store.Value, out _)!.AccessToken);
        }

        [Fact]
        [DisplayName("The end of a refresh from before a sign-in does not start a second refresh for the new one")]
        public async Task StartAsync_DuringRefresh_NewRefreshIsStillShared()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var old = test.Refresh.Hold();
            var next = test.Refresh.Hold();
            var first = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();
            await test.Session.StartAsync(TokenSessionHarness.Token(5));
            test.Clock.Advance(s_expired);
            var second = test.Session.GetAccessTokenAsync();
            while (test.Refresh.Sent.Count < 2)
                await Task.Delay(5);

            old.SetResult(TokenSessionHarness.Token(2));
            // The first caller asks again once the old refresh has ended, and joins the new one.
            await Task.Delay(50);
            next.SetResult(TokenSessionHarness.Token(6));

            Assert.Equal("access-6", await first.WithTimeout());
            Assert.Equal("access-6", await second.WithTimeout());
            Assert.Equal(["refresh-1", "refresh-5"], test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("A token counts from before the request, so a device that slept during it does not use the token too long")]
        public async Task GetAccessToken_ClockAdvancesDuringRefresh_TokenIsNotYounger()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Refresh
                .Answer(() => test.Clock.Advance(TimeSpan.FromMinutes(56)), TokenSessionHarness.Token(2))
                .Answer(TokenSessionHarness.Token(3));

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("A refused refresh token of an earlier sign-in does not end the new one")]
        public async Task StartAsync_DuringRefusedRefresh_KeepsNewSignIn()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);

            var caller = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();
            await test.Session.StartAsync(TokenSessionHarness.Token(7));
            answer.SetException(new OAuth2Exception("Refused.", "invalid_grant", null));

            Assert.Equal("access-7", await caller.WithTimeout());
            Assert.True(await test.Session.IsSignedInAsync());
            Assert.NotNull(test.Store.Value);
        }

        [Fact]
        [DisplayName("The arguments and the options are checked")]
        public async Task Arguments_Invalid_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new TokenSession(null!));
            Assert.Throws<ArgumentException>(() => new TokenSessionHarness(configure: options => options.RefreshBeforeExpiration = TimeSpan.FromSeconds(-1)));
            Assert.Throws<ArgumentException>(() => new TokenSessionHarness(configure: options => options.TimeProvider = null!));
            var session = new TokenSession((_, _) => throw new InvalidOperationException());
            await Assert.ThrowsAsync<ArgumentNullException>(() => session.StartAsync(null!));
            await Assert.ThrowsAsync<ArgumentNullException>(() => session.ReplaceAccessTokenAsync(null!));
            await Assert.ThrowsAsync<ArgumentException>(() => session.ReplaceAccessTokenAsync(string.Empty));
        }

        [Fact]
        [DisplayName("The exception for a new sign-in is an OAuth2Exception and copies the code of its cause")]
        public void SignInRequiredException_Constructors_SetProperties()
        {
            Assert.IsType<OAuth2Exception>(new SignInRequiredException(), exactMatch: false);
            Assert.Equal("Text.", new SignInRequiredException("Text.").Message);
            Assert.Null(new SignInRequiredException("Text.", new HttpRequestException()).Error);
            Assert.Equal("code", new SignInRequiredException("Text.", new OAuth2Exception("Inner.", "code", null)).Error);
        }

        private static Exception CreateFailure(string kind)
        {
            return kind switch
            {
                "http" => new HttpRequestException(),
                "timeout" => new TaskCanceledException(),
                "json" => new JsonException(),
                "web" => new WebException(),
                _ => new OAuth2Exception("Failed.", kind, null)
            };
        }
    }
}
