using System.ComponentModel;

namespace Polhem.OAuth2.UnitTests
{
    /// <summary>
    /// Tests signing out of a <see cref="TokenSession"/>, with and without revoking the tokens (ADR-016).
    /// </summary>
    public class TokenSessionSignOutTests
    {
        private static readonly TimeSpan s_expired = TimeSpan.FromMinutes(61);

        private readonly List<string> _revoked = [];

        [Fact]
        [DisplayName("Signing out forgets the tokens and deletes them from the store")]
        public async Task SignOut_DeletesTokens()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            await test.Session.SignOutAsync();

            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Null(test.Store.Value);
            Assert.Equal(2, test.Changes);
            await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("Signing out before the first use deletes what an earlier run kept, without reading it")]
        public async Task SignOut_BeforeFirstUse_DeletesStore()
        {
            var test = new TokenSessionHarness();
            test.Store.Value = """{"version":2}""";

            await test.Session.SignOutAsync();

            Assert.Null(test.Store.Value);
            Assert.Equal(0, test.Store.Reads);
        }

        [Fact]
        [DisplayName("When the store cannot delete the tokens, its exception propagates and the session is signed out")]
        public async Task SignOut_DeleteFails_PropagatesAndSignsOut()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var failure = new InvalidOperationException();
            test.Store.DeleteFailure = failure;

            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.SignOutAsync()));

            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Equal(2, test.Changes);
        }

        [Fact]
        [DisplayName("A refresh that ends after the sign-out does not bring the tokens back")]
        public async Task SignOut_DuringRefresh_TokensStayGone()
        {
            var test = new TokenSessionHarness();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var caller = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();

            await test.Session.SignOutAsync().WithTimeout();
            answer.SetResult(TokenSessionHarness.Token(2));

            await Assert.ThrowsAsync<SignInRequiredException>(() => caller.WithTimeout());
            Assert.Null(test.Store.Value);
            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Equal(1, test.Store.Writes);
        }

        [Fact]
        [DisplayName("A sign-out while the refreshed tokens are written deletes them afterwards")]
        public async Task SignOut_DuringWriteOfRefresh_TokensStayGone()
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

            var signOut = test.Session.SignOutAsync();
            Assert.False(await test.Session.IsSignedInAsync());
            gate.SetResult(true);
            await signOut.WithTimeout();

            await Assert.ThrowsAsync<SignInRequiredException>(() => caller.WithTimeout());
            Assert.Null(test.Store.Value);
            Assert.False(test.Store.Overlapped);
        }

        [Fact]
        [DisplayName("A sign-out while the store is read for the first time is not undone by the read")]
        public async Task SignOut_DuringFirstRead_TokensStayGone()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var next = test.Another();
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.ReadGate = gate.Task;

            var caller = next.Session.GetAccessTokenAsync();
            var signOut = next.Session.SignOutAsync();
            gate.SetResult(true);
            await signOut.WithTimeout();

            await Assert.ThrowsAsync<SignInRequiredException>(() => caller.WithTimeout());
            Assert.Null(test.Store.Value);
        }

        [Theory]
        [DisplayName("Revoking signs out first and revokes the refresh token, or the access token without one")]
        [InlineData(true, "RefreshToken refresh-1")]
        [InlineData(false, "AccessToken access-1")]
        public async Task Revoke_SignsOutThenRevokes(bool withRefreshToken, string expected)
        {
            TokenSessionHarness test = null!;
            bool wasSignedOut = false;
            test = Create(() => wasSignedOut = test.Store.Value is null && test.Changes == 2);
            await test.Session.StartAsync(TokenSessionHarness.Token(1, withRefreshToken: withRefreshToken));

            await test.Session.RevokeAndSignOutAsync();

            Assert.Equal([expected], _revoked);
            Assert.True(wasSignedOut);
        }

        [Fact]
        [DisplayName("Revoking uses the tokens that an earlier run kept")]
        public async Task Revoke_BeforeFirstUse_ReadsStore()
        {
            var test = Create();
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(1));

            await test.Session.RevokeAndSignOutAsync();

            Assert.Equal(["RefreshToken refresh-1"], _revoked);
            Assert.Null(test.Store.Value);
        }

        [Fact]
        [DisplayName("Revoking without a sign-in sends nothing")]
        public async Task Revoke_NotSignedIn_SendsNothing()
        {
            var test = Create();

            await test.Session.RevokeAndSignOutAsync();

            Assert.Empty(_revoked);
        }

        [Fact]
        [DisplayName("Without a revoke function the method throws and changes nothing")]
        public async Task Revoke_NotConfigured_ThrowsAndKeepsSignIn()
        {
            var test = new TokenSessionHarness();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.RevokeAndSignOutAsync());

            Assert.True(await test.Session.IsSignedInAsync());
            Assert.NotNull(test.Store.Value);
        }

        [Fact]
        [DisplayName("A failed revocation propagates, and the user is signed out")]
        public async Task Revoke_Fails_IsSignedOut()
        {
            var failure = new HttpRequestException();
            var test = Create(() => throw failure);
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            Assert.Same(failure, await Assert.ThrowsAsync<HttpRequestException>(() => test.Session.RevokeAndSignOutAsync()));

            Assert.False(await test.Session.IsSignedInAsync());
            Assert.Null(test.Store.Value);
        }

        [Fact]
        [DisplayName("When the store fails too, the token is still revoked, and both exceptions are thrown together")]
        public async Task Revoke_StoreFailsToo_ThrowsBoth()
        {
            var revokeFailure = new HttpRequestException();
            var deleteFailure = new InvalidOperationException();
            bool fail = false;
            var test = Create(() =>
            {
                if (fail)
                    throw revokeFailure;
            });
            test.Store.DeleteFailure = deleteFailure;
            await test.Session.StartAsync(TokenSessionHarness.Token(1));

            Assert.Same(deleteFailure, await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.RevokeAndSignOutAsync()));
            Assert.Equal(["RefreshToken refresh-1"], _revoked);

            fail = true;
            await test.Session.StartAsync(TokenSessionHarness.Token(2));
            var both = await Assert.ThrowsAsync<AggregateException>(() => test.Session.RevokeAndSignOutAsync());
            Assert.Equal([deleteFailure, revokeFailure], both.InnerExceptions);
            Assert.False(await test.Session.IsSignedInAsync());
        }

        [Fact]
        [DisplayName("During a refresh, the token that the refresh brings is revoked, and it is not kept")]
        public async Task Revoke_DuringRefresh_RevokesNewToken()
        {
            var test = Create();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var caller = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();

            var revoke = test.Session.RevokeAndSignOutAsync();
            while (test.Store.Deletes == 0)
                await Task.Delay(5);
            Assert.Empty(_revoked);
            answer.SetResult(TokenSessionHarness.Token(2));
            await revoke.WithTimeout();

            Assert.Equal(["RefreshToken refresh-2"], _revoked);
            Assert.Null(test.Store.Value);
            await Assert.ThrowsAsync<SignInRequiredException>(() => caller.WithTimeout());
        }

        [Fact]
        [DisplayName("When the refresh fails, the old token is revoked")]
        public async Task Revoke_DuringRefreshThatFails_RevokesOldToken()
        {
            var test = Create();
            var answer = test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            var caller = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();

            var revoke = test.Session.RevokeAndSignOutAsync();
            while (test.Store.Deletes == 0)
                await Task.Delay(5);
            answer.SetException(new HttpRequestException());
            await revoke.WithTimeout();

            Assert.Equal(["RefreshToken refresh-1"], _revoked);
            await Assert.ThrowsAsync<SignInRequiredException>(() => caller.WithTimeout());
        }

        [Fact]
        [DisplayName("A cancellation ends the wait for the refresh and the revocation, but not the sign-out")]
        public async Task Revoke_CanceledDuringRefresh_IsSignedOut()
        {
            var test = Create();
            test.Refresh.Hold();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Clock.Advance(s_expired);
            _ = test.Session.GetAccessTokenAsync();
            await test.Refresh.Started.WithTimeout();
            using var source = new CancellationTokenSource();

            var revoke = test.Session.RevokeAndSignOutAsync(source.Token);
            await source.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => revoke.WithTimeout());

            Assert.False(await test.Session.IsSignedInAsync());
            // The cancellation can end the wait for the store as well, which is still cleared.
            await test.Store.Deleted.Task.WithTimeout();
            Assert.Null(test.Store.Value);
            Assert.Empty(_revoked);
        }

        [Fact]
        [DisplayName("A refresh token that another process replaced is revoked in its latest form")]
        public async Task Revoke_OtherProcessRefreshed_RevokesItsToken()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            await test.RefreshElsewhereAsync(2);

            await test.Session.RevokeAndSignOutAsync();

            Assert.Equal(["RefreshToken refresh-2"], _revoked);
        }

        [Fact]
        [DisplayName("When another process has signed out, the tokens that this one still holds are revoked")]
        public async Task Revoke_OtherProcessSignedOut_RevokesOwnToken()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            await test.Another().Session.SignOutAsync();

            await test.Session.RevokeAndSignOutAsync();

            Assert.Equal(["RefreshToken refresh-1"], _revoked);
        }

        [Fact]
        [DisplayName("When the store cannot be read, there is nothing to revoke: the exception propagates and the store is cleared")]
        public async Task Revoke_FirstReadFails_ClearsStoreAndPropagates()
        {
            var test = Create();
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(1));
            var failure = new InvalidOperationException();
            test.Store.ReadFailure = failure;

            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => test.Session.RevokeAndSignOutAsync()));

            Assert.Empty(_revoked);
            Assert.Null(test.Store.Value);
            Assert.False(await test.Session.IsSignedInAsync());
        }

        [Fact]
        [DisplayName("When the store cannot be read but the session has the tokens, they are revoked and the exception is reported")]
        public async Task Revoke_LaterReadFails_RevokesAndReports()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var failure = new InvalidOperationException();
            test.Store.ReadFailure = failure;

            await test.Session.RevokeAndSignOutAsync();

            Assert.Equal(["RefreshToken refresh-1"], _revoked);
            Assert.Same(failure, Assert.Single(test.StoreErrors));
        }

        [Fact]
        [DisplayName("Somebody who signs in while the earlier user is revoked stays signed in, and only the earlier token is revoked")]
        public async Task Revoke_OtherUserSignsInMeanwhile_KeepsNewSignIn()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.ReadGate = gate.Task;

            var revocation = test.Session.RevokeAndSignOutAsync();
            var signIn = test.Session.StartAsync(TokenSessionHarness.Token(2));
            gate.SetResult(true);
            await signIn.WithTimeout();
            await revocation.WithTimeout();

            Assert.Equal(["RefreshToken refresh-1"], _revoked);
            Assert.Equal("access-2", await test.Session.GetAccessTokenAsync());
            Assert.Equal("access-2", await test.Another().Session.GetAccessTokenAsync());
        }

        [Fact]
        [DisplayName("The tokens of a user who signed in in another process are not revoked")]
        public async Task Revoke_OtherProcessSignedInAgain_RevokesOwnToken()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            await test.Another().Session.StartAsync(TokenSessionHarness.Token(2));

            await test.Session.RevokeAndSignOutAsync();

            Assert.Equal(["RefreshToken refresh-1"], _revoked);
            Assert.Null(test.Store.Value);
        }

        [Fact]
        [DisplayName("Revoking while a refresh reads the store finds the token that another process obtained")]
        public async Task Revoke_WhileRefreshReadsStore_RevokesLatestToken()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            await test.RefreshElsewhereAsync(2);
            test.Clock.Advance(s_expired);
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.ReadGate = gate.Task;
            int reads = test.Store.Reads;
            var call = test.Session.GetAccessTokenAsync();
            while (test.Store.Reads == reads)
                await Task.Delay(5);

            var revocation = test.Session.RevokeAndSignOutAsync();
            gate.SetResult(true);
            await revocation.WithTimeout();

            await Assert.ThrowsAsync<SignInRequiredException>(() => call.WithTimeout());
            Assert.Equal(["RefreshToken refresh-2"], _revoked);
            Assert.Null(test.Store.Value);
        }

        [Fact]
        [DisplayName("A store that hangs does not keep the user signed in, and the caller can stop waiting")]
        public async Task Revoke_StoreHangs_IsSignedOutAndCancelable()
        {
            var test = Create();
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            test.Store.ReadGate = gate.Task;
            test.Store.DeleteFailure = new InvalidOperationException();
            using var cancellation = new CancellationTokenSource();

            var revocation = test.Session.RevokeAndSignOutAsync(cancellation.Token);
            Assert.False(await test.Session.IsSignedInAsync().WithTimeout());
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => revocation.WithTimeout());

            Assert.Empty(_revoked);
            Assert.Equal(2, test.Changes);
            gate.SetResult(true);
            for (int i = 0; i < 200 && test.StoreErrors.Count == 0; i++)
                await Task.Delay(10);
            Assert.Same(test.Store.DeleteFailure, Assert.Single(test.StoreErrors));
        }

        [Fact]
        [DisplayName("Callbacks that throw do not keep the tokens from being deleted and revoked")]
        public async Task Revoke_CallbacksThrow_DeletesAndRevokes()
        {
            var callback = new InvalidOperationException("callback");
            var handler = new InvalidOperationException("handler");
            var test = new TokenSessionHarness(configure: options =>
            {
                options.Revoke = (token, _, _) =>
                {
                    _revoked.Add(token);
                    return Task.CompletedTask;
                };
                options.OnStoreError = _ => throw callback;
            });
            await test.Session.StartAsync(TokenSessionHarness.Token(1));
            test.Store.ReadFailure = new InvalidOperationException("read");
            test.Session.Changed += (_, _) => throw handler;

            var exception = await Assert.ThrowsAsync<AggregateException>(() => test.Session.RevokeAndSignOutAsync());

            Assert.Equal([callback, handler], exception.InnerExceptions);
            Assert.Equal(["refresh-1"], _revoked);
            Assert.Null(test.Store.Value);
        }

        [Fact]
        [DisplayName("A store that fails at the moment of the cancellation is still reported")]
        public async Task SignOut_FailureRacesWithCancellation_IsNeverLost()
        {
            for (int i = 0; i < 200; i++)
            {
                var gate = new TaskCompletionSource<bool>();
                var reported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
                var session = new TokenSession(
                    (_, _) => throw new InvalidOperationException(), new DeletingStore(gate.Task), new TokenSessionOptions { OnStoreError = ex => reported.TrySetResult(ex) });
                using var cancellation = new CancellationTokenSource();
                var signOut = session.SignOutAsync(cancellation.Token);

                await Task.WhenAll(Task.Run(cancellation.Cancel), Task.Run(() => gate.SetException(new InvalidOperationException())));

                if (await Record.ExceptionAsync(() => signOut) is OperationCanceledException)
                    Assert.IsType<InvalidOperationException>(await reported.Task.WithTimeout());
            }
        }

        private TokenSessionHarness Create(Action? onRevoke = null)
        {
            return new TokenSessionHarness(configure: options => options.Revoke = (token, kind, _) =>
            {
                onRevoke?.Invoke();
                _revoked.Add($"{kind} {token}");
                return Task.CompletedTask;
            });
        }

        private sealed class DeletingStore(Task deletion) : ITokenStore
        {
            public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

            public Task WriteAsync(string value, CancellationToken cancellationToken) => Task.CompletedTask;

            public Task DeleteAsync(CancellationToken cancellationToken) => deletion;
        }
    }
}
