using System.ComponentModel;
using System.Net;
using Polhem.OAuth2.Wasm;

namespace Polhem.OAuth2.UnitTests
{
    public class PopupSignInTests
    {
        private static readonly Uri s_authorization = new("https://provider.example.com/authorize?state=abc");
        private static readonly Uri s_redirect = new("https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html");

        [Fact]
        [DisplayName("The popup opens before the first await, while the browser still counts the user's click")]
        public void AuthenticateAsync_Always_OpensPopupSynchronously()
        {
            var window = new FakePopupWindow();

            _ = PopupSignIn.AuthenticateAsync(() => window, s_authorization, s_redirect, CancellationToken.None);

            Assert.Equal(s_authorization, window.NavigatedTo);
            Assert.Equal(s_redirect, window.RedirectUri);
        }

        [Fact]
        [DisplayName("A blocked popup throws PopupBlockedException, which AppOAuth2Client returns as a failed result")]
        public async Task AuthenticateAsync_BlockedPopup_ThrowsPopupBlockedException()
        {
            var exception = await Assert.ThrowsAsync<PopupBlockedException>(
                () => PopupSignIn.AuthenticateAsync(() => null, s_authorization, s_redirect, CancellationToken.None));

            Assert.IsType<OperationCanceledException>(exception, exactMatch: false);
        }

        [Fact]
        [DisplayName("The URL that the callback page received is returned, and the popup is closed and released")]
        public async Task AuthenticateAsync_Callback_ReturnsUrlAndClosesPopup()
        {
            var window = new FakePopupWindow();

            var task = PopupSignIn.AuthenticateAsync(() => window, s_authorization, s_redirect, CancellationToken.None);
            window.Complete(s_redirect + "?code=xyz&state=abc");

            Assert.Equal(new Uri(s_redirect + "?code=xyz&state=abc"), await task);
            Assert.True(window.Closed);
            Assert.True(window.Disposed);
        }

        [Fact]
        [DisplayName("Closing the popup before the callback throws OperationCanceledException")]
        public async Task AuthenticateAsync_PopupClosed_ThrowsOperationCanceled()
        {
            var window = new FakePopupWindow();

            var task = PopupSignIn.AuthenticateAsync(() => window, s_authorization, s_redirect, CancellationToken.None);
            window.Complete(null);

            await Assert.ThrowsAsync<OperationCanceledException>(() => task);
            Assert.True(window.Disposed);
        }

        [Fact]
        [DisplayName("Canceling the token closes the popup and throws OperationCanceledException with that token")]
        public async Task AuthenticateAsync_Canceled_ClosesPopup()
        {
            var window = new FakePopupWindow();
            using var cancellation = new CancellationTokenSource();

            var task = PopupSignIn.AuthenticateAsync(() => window, s_authorization, s_redirect, cancellation.Token);
            await cancellation.CancelAsync();

            var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
            Assert.Equal(cancellation.Token, exception.CancellationToken);
            Assert.True(window.Closed);
        }

        [Fact]
        [DisplayName("A token canceled before the sign-in opens no popup")]
        public async Task AuthenticateAsync_AlreadyCanceled_OpensNoPopup()
        {
            bool opened = false;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PopupSignIn.AuthenticateAsync(
                () => { opened = true; return new FakePopupWindow(); }, s_authorization, s_redirect, new CancellationToken(true)));

            Assert.False(opened);
        }

        [Fact]
        [DisplayName("A null authorization or redirect URI is refused before a popup opens")]
        public void AuthenticateAsync_NullUri_Throws()
        {
            Assert.Throws<ArgumentNullException>(
                () => { _ = PopupSignIn.AuthenticateAsync(() => new FakePopupWindow(), null!, s_redirect, CancellationToken.None); });
            Assert.Throws<ArgumentNullException>(
                () => { _ = PopupSignIn.AuthenticateAsync(() => new FakePopupWindow(), s_authorization, null!, CancellationToken.None); });
        }

        [Fact]
        [DisplayName("A blocked popup through AppOAuth2Client becomes a failed result that carries the exception")]
        public async Task SignInAsync_PopupBlocked_ReturnsFailedResult()
        {
            var options = new Auth0OAuth2Options
            {
                Domain = "popup-test.auth0.com",
                ClientId = "client-id",
                RedirectUri = s_redirect.AbsoluteUri,
            };
            var client = new AppOAuth2Client(
                options, (authorization, redirect, token) => PopupSignIn.AuthenticateAsync(() => null, authorization, redirect, token));

            var result = await client.SignInAsync();

            Assert.False(result.IsSuccess);
            Assert.IsType<PopupBlockedException>(result.Exception);
        }

        [Fact]
        [DisplayName("The options of any OAuth2 provider sign in through the popup")]
        public async Task SignInAsync_OAuth2Options_ReturnsMappedUser()
        {
            var handler = new StubHttpMessageHandler()
                .Respond(HttpStatusCode.OK, """{"access_token":"access"}""")
                .Respond(HttpStatusCode.OK, """{"account_id":"a-1","display_name":"Ada"}""");
            var window = new FakePopupWindow();
            var client = new AppOAuth2Client(
                TestOptions.CreateOAuth2(s_redirect.AbsoluteUri),
                (authorization, redirect, token) => PopupSignIn.AuthenticateAsync(() => window, authorization, redirect, token),
                handler.CreateClient());

            var signIn = client.SignInAsync();
            string state = LoopbackTestHttp.GetQueryValue(window.NavigatedTo!.AbsoluteUri, "state")!;
            window.Complete($"{s_redirect}?code=xyz&state={state}");
            var result = await signIn;

            Assert.True(result.IsSuccess, result.Exception?.ToString());
            Assert.Equal("a-1", result.UserInfo.UserId);
        }

        [Fact]
        [DisplayName("PopupBlockedException keeps the message and inner exception it is given")]
        public void PopupBlockedException_Constructors_KeepArguments()
        {
            var inner = new InvalidOperationException();

            Assert.False(string.IsNullOrEmpty(new PopupBlockedException().Message));
            Assert.Equal("blocked", new PopupBlockedException("blocked").Message);
            Assert.Same(inner, new PopupBlockedException("blocked", inner).InnerException);
        }

        private sealed class FakePopupWindow : IPopupWindow
        {
            private readonly TaskCompletionSource<string?> _callback = new(TaskCreationOptions.RunContinuationsAsynchronously);

            public Uri? NavigatedTo { get; private set; }

            public Uri? RedirectUri { get; private set; }

            public bool Closed { get; private set; }

            public bool Disposed { get; private set; }

            public Task<string?> NavigateAsync(Uri authorizationUri, Uri redirectUri)
            {
                NavigatedTo = authorizationUri;
                RedirectUri = redirectUri;
                return _callback.Task;
            }

            public void Complete(string? url) => _callback.TrySetResult(url);

            public void Close()
            {
                Closed = true;
                _callback.TrySetResult(null);
            }

            public void Dispose() => Disposed = true;
        }
    }
}
