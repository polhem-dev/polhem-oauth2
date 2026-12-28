using System.ComponentModel;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests what <see cref="TokenSession"/> keeps in its <see cref="ITokenStore"/>, and how sessions that share one get along (ADR-016).
    /// </summary>
    public class TokenSessionStoreTests
    {
        private static readonly TimeSpan s_almostExpired = TimeSpan.FromMinutes(56);
        private static readonly TimeSpan s_expired = TimeSpan.FromMinutes(61);
        private static readonly OAuth2Exception s_refusal = new("Refused.", "invalid_grant", null);

        [Fact]
        [DisplayName("The next run of the application continues with the kept tokens, and reads the store once")]
        public async Task NewSession_StoreWithTokens_Continues()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var next = test.Another();

            Assert.True(await next.Session.IsSignedInAsync());
            Assert.Equal("access-1", await next.Session.GetAccessTokenAsync());
            Assert.Equal(1, test.Store.Reads);
            Assert.Equal(0, next.Changes);
        }

        [Fact]
        [DisplayName("Callers that begin at the same time read the store once")]
        public async Task NewSession_ManyCallers_ReadOnce()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var next = test.Another();

            await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => next.Session.GetAccessTokenAsync()))).WithTimeout();

            Assert.Equal(1, test.Store.Reads);
            Assert.False(test.Store.Overlapped);
        }

        [Fact]
        [DisplayName("Without a store the session keeps the tokens in memory")]
        public async Task NoStore_WorksInMemory()
        {
            var test = new TokenSessionHarness(withStore: false);
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            await test.Session.SignOutAsync();
            Assert.False(await test.Session.IsSignedInAsync());
        }

        [Fact]
        [DisplayName("A refreshed token is in the store before a caller gets it")]
        public async Task GetAccessToken_AfterRefresh_WritesBeforeReturning()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.WriteGate = gate.Task;

            var caller = test.Session.GetAccessTokenAsync();
            while (test.Store.Writes < 2)
                await Task.Delay(5);
            Assert.False(caller.IsCompleted);
            gate.SetResult(true);

            Assert.Equal("access-2", await caller.WithTimeout());
            Assert.Equal("access-2", StoredToken.Deserialize(test.Store.Value, out _)!.AccessToken);
        }

        [Fact]
        [DisplayName("When refreshed tokens cannot be kept, the caller gets the new token, the application is told once, and the old tokens are not read again")]
        public async Task GetAccessToken_WriteFails_ReturnsNewTokenAndReports()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2)).Answer(TokenSessionHarness.Token(3));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var failure = new InvalidOperationException("The store is locked.");
            test.Store.WriteFailure = failure;

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Same(failure, Assert.Single(test.StoreErrors));
            Assert.Equal("access-1", StoredToken.Deserialize(test.Store.Value, out _)!.AccessToken);

            test.Store.WriteFailure = null;
            test.Clock.Advance(s_expired);
            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());
            Assert.Equal(["refresh-1", "refresh-2"], test.Refresh.Sent);
            Assert.Equal("access-3", StoredToken.Deserialize(test.Store.Value, out _)!.AccessToken);
        }

        [Fact]
        [DisplayName("After a failed write, a refused refresh token does not bring back the older one from the store")]
        public async Task GetAccessToken_RefusedAfterFailedWrite_EndsSignIn()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2)).Fail(s_refusal);
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Store.WriteFailure = new InvalidOperationException();
            await test.Session.GetAccessTokenAsync();
            test.Clock.Advance(s_expired);

            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Equal(["refresh-1", "refresh-2"], test.Refresh.Sent);
            Assert.Null(test.Store.Value);
        }

        [Fact]
        [DisplayName("A failure of the first read reaches the caller, and the next call reads again")]
        public async Task GetAccessToken_FirstReadFails_PropagatesAndRetries()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var next = test.Another();
            var failure = new InvalidOperationException("The store is locked.");
            test.Store.ReadFailure = failure;

            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => next.Session.GetAccessTokenAsync()));
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => next.Session.IsSignedInAsync()));
            Assert.Empty(next.StoreErrors);

            test.Store.ReadFailure = null;
            Assert.Equal("access-1", await next.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("When the store cannot be read before a refresh, no refresh token is sent, and the old token is used until it expires")]
        public async Task GetAccessToken_ReadBeforeRefreshFails_DoesNotRefresh()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var failure = new InvalidOperationException("The store is locked.");
            test.Store.ReadFailure = failure;

            test.Clock.Advance(s_almostExpired);
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.Same(failure, Assert.Single(test.StoreErrors));

            test.Clock.Advance(s_expired);
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.GetAccessTokenAsync()));
            Assert.Single(test.StoreErrors);
            Assert.Empty(test.Refresh.Sent);

            test.Store.ReadFailure = null;
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("When the store fails to keep a sign-in, its exception propagates and the session works")]
        public async Task StartAsync_WriteFails_PropagatesAndWorks()
        {
            var test = new TokenSessionHarness();
            var failure = new InvalidOperationException();
            test.Store.WriteFailure = failure;

            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.StartAsync(TokenSessionHarness.Token(1))));

            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            Assert.Empty(test.StoreErrors);
            Assert.Equal(1, test.Changes);
        }

        [Fact]
        [DisplayName("Canceling a sign-in that waits for the store ends the wait, and a later failure of the store is reported")]
        public async Task StartAsync_CanceledDuringWrite_StillWrites()
        {
            var test = new TokenSessionHarness();
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.WriteGate = gate.Task;
            using var source = new CancellationTokenSource();

            var start = test.Session.StartAsync(TokenSessionHarness.Token(1), source.Token);
            await test.Store.WriteStarted.Task.WithTimeout();
            await source.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start.WithTimeout());

            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync());
            var failure = new InvalidOperationException();
            test.Store.WriteFailure = failure;
            gate.SetResult(true);
            for (int i = 0; i < 400 && test.StoreErrors.Count == 0; i++)
                await Task.Delay(5);
            Assert.Same(failure, Assert.Single(test.StoreErrors));
        }

        [Fact]
        [DisplayName("Tokens that another process refreshed are taken over without a refresh")]
        public async Task GetAccessToken_OtherProcessRefreshed_AdoptsTokens()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var other = test.Another();
            other.Refresh.Answer(TokenSessionHarness.Token(2));
            test.Clock.Advance(s_expired);
            await other.Session.GetAccessTokenAsync();

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Empty(test.Refresh.Sent);
            Assert.Equal(1, test.Changes);
        }

        [Fact]
        [DisplayName("Tokens of another process that have expired too are refreshed with its refresh token")]
        public async Task GetAccessToken_OtherProcessRefreshedLongAgo_UsesItsRefreshToken()
        {
            var test = new TokenSessionHarness();
            test.Refresh.Answer(TokenSessionHarness.Token(3));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var other = test.Another();
            other.Refresh.Answer(TokenSessionHarness.Token(2));
            test.Clock.Advance(s_expired);
            await other.Session.GetAccessTokenAsync();
            test.Clock.Advance(s_expired);

            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());
            Assert.Equal(["refresh-2"], test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("A refresh token that another process used during the refresh does not end the sign-in")]
        public async Task GetAccessToken_RefusedBecauseOtherProcessWasFirst_AdoptsTokens()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            string kept = StoredToken.FromResponse(TokenSessionHarness.Token(2), test.Clock.GetUtcNow(), StoredToken.Deserialize(test.Store.Value, out _)).Serialize();
            test.Refresh.Fail(() => test.Store.Value = kept, s_refusal);

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Equal(1, test.Changes);
            Assert.Equal(0, test.Store.Deletes);
        }

        [Fact]
        [DisplayName("When the store keeps changing and the provider keeps refusing, the session stops after two refreshes and keeps the tokens")]
        public async Task GetAccessToken_RefusedTwiceWhileStoreChanges_Stops()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var old = test.Clock.GetUtcNow() - s_expired;
            var first = StoredToken.Deserialize(test.Store.Value, out _);
            test.Refresh
                .Fail(() => test.Store.Value = StoredToken.FromResponse(TokenSessionHarness.Token(2), old, first).Serialize(), s_refusal)
                .Fail(() => test.Store.Value = StoredToken.FromResponse(TokenSessionHarness.Token(3), old, first).Serialize(), s_refusal)
                .Answer(TokenSessionHarness.Token(4));

            Assert.Same(s_refusal, await Assert.ThrowsAsync<OAuth2Exception>(() => test.Session.GetAccessTokenAsync()));
            Assert.Equal("access-4", await test.Session.GetAccessTokenAsync());
            Assert.Equal(["refresh-1", "refresh-2", "refresh-3"], test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("A store that another process emptied means that it signed out")]
        public async Task GetAccessToken_OtherProcessSignedOut_EndsSignIn()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            await test.Another().Session.SignOutAsync();
            test.Clock.Advance(s_expired);

            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Empty(test.Refresh.Sent);
            Assert.Equal(2, test.Changes);
        }

        [Fact]
        [DisplayName("When another process signs out during a refresh, the new tokens do not bring the sign-in back")]
        public async Task GetAccessToken_OtherProcessSignsOutDuringRefresh_StaysSignedOut()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var answer = test.Refresh.Hold();
            var call = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();

            await test.Another().Session.SignOutAsync();
            answer.SetResult(TokenSessionHarness.Token(2));

            await Assert.ThrowsAsync<SignInRequiredException>(() => call.WithTimeout());
            Assert.Null(test.Store.Value);
            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Equal(2, test.Changes);
        }

        [Fact]
        [DisplayName("When another process signs in again during a refresh, its tokens are kept and taken over")]
        public async Task GetAccessToken_OtherProcessSignsInDuringRefresh_TakesItOver()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var answer = test.Refresh.Hold();
            var call = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();

            await test.Another().Session.StartAsync(TokenSessionHarness.Token(7));
            answer.SetResult(TokenSessionHarness.Token(2));

            Assert.Equal("access-7", await call.WithTimeout());
            Assert.Equal("refresh-7", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
            Assert.Equal(2, test.Changes);
        }

        [Fact]
        [DisplayName("A sign-in in another process is noticed before the next refresh, and Changed occurs")]
        public async Task GetAccessToken_OtherProcessSignedInAgain_RaisesChanged()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(7));

            Assert.Equal("access-7", await test.Session.GetAccessTokenAsync());

            Assert.Empty(test.Refresh.Sent);
            Assert.Equal(2, test.Changes);
        }

        [Fact]
        [DisplayName("A sign-out while the store is read before a refresh is not undone by what was read")]
        public async Task SignOut_DuringReadBeforeRefresh_StaysSignedOut()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            await test.RefreshElsewhereAsync(2);
            test.Clock.Advance(s_expired);
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.ReadGate = gate.Task;
            int reads = test.Store.Reads;
            var call = test.Session.GetAccessTokenAsync();
            while (test.Store.Reads == reads)
                await Task.Delay(5);

            var signOut = test.Session.SignOutAsync();
            gate.SetResult(true);
            await signOut.WithTimeout();

            await Assert.ThrowsAsync<SignInRequiredException>(() => call.WithTimeout());
            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Null(test.Store.Value);
            Assert.Empty(test.Refresh.Sent);
        }

        [Theory]
        [DisplayName("A text that is damaged or from a later version counts as signed out, and stays until the next sign-in")]
        [InlineData("not JSON")]
        [InlineData("[]")]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("""{"version":1}""")]
        [InlineData("""{"version":1,"access_token":"a"}""")]
        [InlineData("""{"version":1,"sign_in_id":"i","access_token":""}""")]
        [InlineData("""{"version":1,"sign_in_id":"i","access_token":"a","expires_at":"soon"}""")]
        [InlineData("""{"version":2,"sign_in_id":"i","access_token":"a","something":{"new":true}}""")]
        public async Task GetAccessToken_UnreadableText_IsLeftAlone(string text)
        {
            var test = new TokenSessionHarness();
            test.Store.Value = text;

            Assert.False(await test.Session.IsSignedInAsync());
            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());
            Assert.Equal(text, test.Store.Value);

            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            Assert.Equal("access-1", StoredToken.Deserialize(test.Store.Value, out _)!.AccessToken);
        }

        [Fact]
        [DisplayName("A later version that replaced the text during the session is not overwritten")]
        public async Task GetAccessToken_LaterVersionWroteStore_DoesNotOverwrite()
        {
            const string Later = """{"version":2,"access_token":"a"}""";
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Store.Value = Later;
            test.Clock.Advance(s_expired);

            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Equal(Later, test.Store.Value);
            Assert.Empty(test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("The text has the documented fields, and unknown ones are ignored")]
        public void StoredToken_Serialize_RoundTrips()
        {
            var time = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
            var token = StoredToken.FromResponse(
                new TokenResponse("a", "Bearer", TimeSpan.FromHours(1), "r", "id-token", "scope", """{"raw":true}"""), time, previous: null);

            string text = token.Serialize();

            Assert.Equal(
                $$$"""{"version":1,"sign_in_id":"{{{token.SignInId}}}","access_token":"a","token_type":"Bearer","obtained_at":"2026-01-02T03:04:05+00:00","expires_at":"2026-01-02T04:04:05+00:00","refresh_token":"r","scope":"scope"}""",
                text);
            var read = StoredToken.Deserialize(text.Replace("{\"version\"", "{\"unknown\":[1],\"version\""), out _)!;
            Assert.Equal(text, read.Serialize());
            var smallest = StoredToken.FromResponse(new TokenResponse("a"), time, previous: null);
            Assert.Equal(
                $$$"""{"version":1,"sign_in_id":"{{{smallest.SignInId}}}","access_token":"a","obtained_at":"2026-01-02T03:04:05+00:00"}""", smallest.Serialize());
            Assert.NotEqual(token.SignInId, smallest.SignInId);
        }

        [Fact]
        [DisplayName("A text that is not valid UTF-16 counts as signed out instead of throwing")]
        public void StoredToken_InvalidUtf16_IsNull()
        {
            Assert.Null(StoredToken.Deserialize("""{"version":1,"sign_in_id":"i","access_token":"a?"}""".Replace('?', '\ud800'), out _));
        }

        [Fact]
        [DisplayName("Canceling the first read ends the wait even when the store ignores the cancellation")]
        public async Task GetAccessToken_CanceledDuringHungRead_EndsWait()
        {
            var test = new TokenSessionHarness();
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(1));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.ReadGate = gate.Task;
            using var cancellation = new CancellationTokenSource();
            var call = test.Session.GetAccessTokenAsync(cancellation.Token);

            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WithTimeout());

            gate.SetResult(true);
            Assert.Equal("access-1", await test.Session.GetAccessTokenAsync().WithTimeout());
            Assert.Empty(test.StoreErrors);
            Assert.False(test.Store.Overlapped);
        }

        [Fact]
        [DisplayName("When the store cannot be read before refreshed tokens are written, they are written all the same")]
        public async Task GetAccessToken_ReadBeforeWriteFails_Writes()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var failure = new InvalidOperationException();
            test.Refresh.Answer(() => test.Store.ReadFailure = failure, TokenSessionHarness.Token(2));

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());

            Assert.Same(failure, Assert.Single(test.StoreErrors));
            Assert.Equal("refresh-2", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
        }

        [Theory]
        [DisplayName("A damaged text before the write does not cost the new refresh token")]
        [InlineData("""{"version":1,"acc""")]
        [InlineData("{}")]
        [InlineData("""{"version":1,"expires_at":5}""")]
        public async Task GetAccessToken_DamagedBeforeWrite_Writes(string text)
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Refresh.Answer(() => test.Store.Value = text, TokenSessionHarness.Token(2));

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());

            Assert.Equal("refresh-2", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
        }

        [Fact]
        [DisplayName("A callback that throws does not keep the new tokens from being written")]
        public async Task GetAccessToken_OnStoreErrorThrows_WritesFirst()
        {
            var test = new TokenSessionHarness(configure: options => options.OnStoreError = _ => throw new InvalidOperationException("callback"));
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Refresh.Answer(() => test.Store.ReadFailure = new InvalidOperationException("read"), TokenSessionHarness.Token(2));

            await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.GetAccessTokenAsync());

            Assert.Equal("refresh-2", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("After a failed write the session still follows another process that signed in again")]
        public async Task GetAccessToken_FailedWriteThenOtherSignIn_TakesItOver()
        {
            var test = await RefreshWithFailedWriteAsync();
            test.Clock.Advance(s_expired);
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(7));

            Assert.Equal("access-7", await test.Session.GetAccessTokenAsync());

            Assert.Equal("refresh-7", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
            Assert.Equal(["refresh-1"], test.Refresh.Sent);
            Assert.Equal(2, test.Changes);
        }

        [Theory]
        [DisplayName("A failed write that left the store empty or damaged does not end the sign-in")]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("""{"version":1,"acc""")]
        public async Task GetAccessToken_FailedWriteLeavesNoTokens_Continues(string? text)
        {
            var test = await RefreshWithFailedWriteAsync();
            test.Store.Value = text;
            test.Clock.Advance(s_expired);
            test.Refresh.Answer(TokenSessionHarness.Token(3));

            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());

            Assert.Equal(["refresh-1", "refresh-2"], test.Refresh.Sent);
            Assert.Equal("refresh-3", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
        }

        [Fact]
        [DisplayName("After a failed write a store that cannot be read does not stop the next refresh")]
        public async Task GetAccessToken_FailedWriteThenReadFails_Continues()
        {
            var test = await RefreshWithFailedWriteAsync();
            test.StoreErrors.Clear();
            var failure = new InvalidOperationException();
            test.Store.ReadFailure = failure;
            test.Clock.Advance(s_expired);
            test.Refresh.Answer(TokenSessionHarness.Token(3));

            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());

            Assert.All(test.StoreErrors, error => Assert.Same(failure, error));
            Assert.NotEmpty(test.StoreErrors);
        }

        [Fact]
        [DisplayName("After a failed write newer tokens of the same sign-in are still taken over")]
        public async Task GetAccessToken_FailedWriteThenOtherRefresh_TakesItOver()
        {
            var test = await RefreshWithFailedWriteAsync();
            test.Clock.Advance(s_expired);
            await test.RefreshElsewhereAsync(9);

            Assert.Equal("access-9", await test.Session.GetAccessTokenAsync());

            Assert.Equal(["refresh-1"], test.Refresh.Sent);
        }

        [Fact]
        [DisplayName("After a failed write the old tokens in the store are not taken for newer ones when the clock was set back")]
        public async Task GetAccessToken_FailedWriteClockSetBack_KeepsNewToken()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(TimeSpan.FromHours(-2));
            test.Store.WriteFailure = new InvalidOperationException();
            test.Refresh.Answer(TokenSessionHarness.Token(2)).Answer(TokenSessionHarness.Token(3));
            Assert.Equal("access-2", await test.Session.ReplaceAccessTokenAsync("access-1"));
            test.Store.WriteFailure = null;
            test.Clock.Advance(s_expired);

            Assert.Equal("access-3", await test.Session.GetAccessTokenAsync());

            Assert.Equal(["refresh-1", "refresh-2"], test.Refresh.Sent);
        }

        [Theory]
        [DisplayName("The text of a later version is never overwritten by a refresh, also when it changes the type of a field")]
        [InlineData("""{"version":2,"access_token":"a"}""", false)]
        [InlineData("""{"version":2,"expires_at":5}""", false)]
        [InlineData("""{"version":2,"expires_at":5}""", true)]
        public async Task GetAccessToken_LaterVersionBeforeWrite_IsLeftAlone(string later, bool afterFailedWrite)
        {
            var test = new TokenSessionHarness();
            if (afterFailedWrite)
                test = await RefreshWithFailedWriteAsync();
            else
                await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Refresh.Answer(() => test.Store.Value = later, TokenSessionHarness.Token(3));

            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Equal(later, test.Store.Value);
        }

        [Fact]
        [DisplayName("When the sign-in itself could not be written, what the store held before is not taken over")]
        public async Task GetAccessToken_SignInNotWritten_ReplacesEarlierTokens()
        {
            var test = new TokenSessionHarness();
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(7));
            test.Store.WriteFailure = new InvalidOperationException();
            await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.StartAsync(TokenSessionHarness.Token(1)));
            test.Store.WriteFailure = null;
            test.Clock.Advance(s_expired);
            test.Refresh.Answer(TokenSessionHarness.Token(2));

            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());

            Assert.Equal("refresh-2", StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken);
        }

        private static async Task<TokenSessionHarness> RefreshWithFailedWriteAsync()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Store.WriteFailure = new InvalidOperationException();
            test.Refresh.Answer(TokenSessionHarness.Token(2));
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            test.Store.WriteFailure = null;
            return test;
        }

        [Fact]
        [DisplayName("A store that fails to delete an ended sign-in is reported")]
        public async Task GetAccessToken_DeleteAfterRefusalFails_Reports()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Store.DeleteFailure = new InvalidOperationException();
            test.Refresh.Fail(s_refusal);

            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            Assert.Same(test.Store.DeleteFailure, Assert.Single(test.StoreErrors));
        }

        [Fact]
        [DisplayName("No exception and no ToString contains a token")]
        public async Task Secrets_AreNotInMessages()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            test.Refresh.Fail(s_refusal);

            var exception = await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());

            var stored = StoredToken.FromResponse(TokenSessionHarness.Token(1), test.Clock.GetUtcNow(), previous: null);
            foreach (string text in new[] { exception.ToString(), test.Session.ToString()!, stored.ToString()!, TokenRenewal.Succeeded(stored).ToString()! })
            {
                Assert.DoesNotContain("access-1", text);
                Assert.DoesNotContain("refresh-1", text);
            }
        }
    }
}
