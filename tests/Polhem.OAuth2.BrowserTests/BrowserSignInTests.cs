using System.Diagnostics;
using Microsoft.Playwright;
using Polhem.OAuth2.FakeProvider;

namespace Polhem.OAuth2.BrowserTests;

/// <summary>
/// The steps of the manual check in <c>maintainers/browser-sign-in-check.md</c>, in Chromium, Firefox and WebKit. The test
/// application signs in to the fake provider through the popup of Polhem.OAuth2.Wasm, from another origin, so the token and
/// user information requests are cross-origin as they are to a real provider.
/// </summary>
public sealed class BrowserSignInTests : IClassFixture<BrowserFixture>
{
    private static readonly string s_signedIn = $"signed in {FakeProviderValues.UserId}|{FakeProviderValues.UserName}|{FakeProviderValues.Email}";

    private readonly BrowserFixture _fixture;

    public BrowserSignInTests(BrowserFixture fixture)
    {
        _fixture = fixture;
    }

    public static TheoryData<string> Engines => ["chromium", "firefox", "webkit"];

    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task SignIn_ClosesPopupAndShowsUser_ThenRefreshes(string engine)
    {
        await using var session = await OpenAsync(engine);

        var popup = await session.Page.RunAndWaitForPopupAsync(() => session.Page.ClickAsync("#sign-in"));
        await ExpectResultAsync(session.Page, s_signedIn);
        Assert.True(await WaitUntilClosedAsync(popup), "The popup is still open.");

        await session.Page.ClickAsync("#refresh");
        await ExpectResultAsync(session.Page, "refreshed True");
        session.AssertNoErrors();
    }

    // The request to the revocation endpoint is cross-origin, as the token request is. The refresh that shows the effect gets
    // status 400, so the browser reports an error here.
    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task RevokeToken_AfterSignIn_EndsRefresh(string engine)
    {
        await using var session = await OpenAsync(engine);
        await session.Page.ClickAsync("#sign-in");
        await ExpectResultAsync(session.Page, s_signedIn);

        await session.Page.ClickAsync("#revoke");
        await ExpectResultAsync(session.Page, "revoked, then invalid_grant");
    }

    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task SignIn_ProviderDeclines_ShowsOAuth2Exception(string engine)
    {
        await using var session = await OpenAsync(engine);

        await session.Page.ClickAsync("#denied");
        await ExpectResultAsync(session.Page, "failed OAuth2Exception");
        session.AssertNoErrors();
    }

    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task SignIn_UserClosesPopup_ShowsOperationCanceledException(string engine)
    {
        await using var session = await OpenAsync(engine);

        var popup = await session.Page.RunAndWaitForPopupAsync(() => session.Page.ClickAsync("#waiting"));
        await popup.GetByText("Waiting for the user.").WaitForAsync();
        var closed = Stopwatch.StartNew();
        await popup.CloseAsync();

        // The manual check expects the page to notice within about a second.
        await ExpectResultAsync(session.Page, "failed OperationCanceledException", timeout: 3000);
        Assert.True(closed.Elapsed < TimeSpan.FromSeconds(3), $"The page noticed after {closed.Elapsed}.");
        session.AssertNoErrors();
    }

    // Playwright keeps the browsers from blocking popups, even with the blocker's switches restored, so the test makes
    // window.open answer as a blocked popup does, with null. Whether a browser blocks a late popup stays in the manual check.
    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task SignIn_PopupBlocked_ShowsPopupBlockedException(string engine)
    {
        await using var session = await OpenAsync(engine, "window.open = () => null;");

        await session.Page.ClickAsync("#sign-in");
        await ExpectResultAsync(session.Page, "failed PopupBlockedException");
        Assert.Single(session.Context.Pages);
        session.AssertNoErrors();
    }

    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task SignIn_PopupScriptFailsToLoad_ClosesPopupAndNextSignInSucceeds(string engine)
    {
        await using var session = await OpenAsync(engine);
        await session.Context.RouteAsync("**/popup.js", route => route.AbortAsync(), new() { Times = 1 });

        var popup = await session.Page.RunAndWaitForPopupAsync(() => session.Page.ClickAsync("#sign-in"));
        await ExpectResultAsync(session.Page, "failed JSException");
        Assert.True(await WaitUntilClosedAsync(popup), "The popup is still open.");

        await session.Page.ClickAsync("#sign-in");
        await ExpectResultAsync(session.Page, s_signedIn);
    }

    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task SignIn_OAuth2ProviderWithoutOpenIdConnect_ShowsMappedUser(string engine)
    {
        await using var session = await OpenAsync(engine);

        await session.Page.ClickAsync("#oauth2");
        await ExpectResultAsync(session.Page, $"signed in {FakeProviderValues.OAuth2AccountId}|{FakeProviderValues.UserName}|{FakeProviderValues.Email}");
        session.AssertNoErrors();
    }

    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task AuthorizeImplicit_ReadsTokenFromFragment(string engine)
    {
        await using var session = await OpenAsync(engine);

        await session.Page.ClickAsync("#implicit");
        await ExpectResultAsync(session.Page, "authorized Bearer 01:00:00");
        session.AssertNoErrors();
    }

    // The browser follows the redirect, so only a real one shows whether the token goes along. The API answers 401 on purpose, so the
    // browser reports errors here.
    [BrowserTheory]
    [MemberData(nameof(Engines))]
    public async Task Session_RefreshesAndDoesNotSendTokenToRedirectedHost(string engine)
    {
        await using var session = await OpenAsync(engine);

        await session.Page.ClickAsync("#session");
        // .NET in the browser does not say that a request was redirected, so the handler repeats the one that ended with a 401. It goes to
        // the address of the API again, and the browser leaves the new token out of the redirect as well.
        await ExpectResultAsync(session.Page, "session: api:first, api:second, redirect OK none, redirect Unauthorized none none, signed out");
    }

    private async Task<BrowserSession> OpenAsync(string engine, string? initScript = null)
    {
        var browser = await _fixture.GetBrowserAsync(engine);
        // The fake provider's certificate comes from a CA created for the run, which the browsers do not trust.
        var context = await browser.NewContextAsync(new() { IgnoreHTTPSErrors = true });
        if (initScript is not null)
            await context.AddInitScriptAsync(initScript);
        var session = new BrowserSession(context, await context.NewPageAsync());
        await session.Page.GotoAsync(BrowserTestEnvironment.PageUrl);
        await session.Page.Locator("#ready").GetByText("ready").WaitForAsync(new() { Timeout = 60000 });
        return session;
    }

    private static async Task<bool> WaitUntilClosedAsync(IPage popup)
    {
        var closed = new TaskCompletionSource();
        popup.Close += (_, _) => closed.TrySetResult();
        if (popup.IsClosed)
            return true;
        return await Task.WhenAny(closed.Task, Task.Delay(TimeSpan.FromSeconds(5))) == closed.Task;
    }

    private static async Task ExpectResultAsync(IPage page, string expected, float timeout = 15000)
    {
        var result = page.Locator("#result");
        try
        {
            await result.GetByText(expected).WaitForAsync(new() { Timeout = timeout });
        }
        catch (TimeoutException)
        {
            Assert.Fail($"Expected a result starting with \"{expected}\", but the page shows \"{await result.TextContentAsync()}\".");
        }
    }

    /// <summary>
    /// A browser context with the test page, which records the errors of every page in it, the popups included.
    /// </summary>
    private sealed class BrowserSession : IAsyncDisposable
    {
        private readonly List<string> _errors = [];

        public BrowserSession(IBrowserContext context, IPage page)
        {
            Context = context;
            Page = page;
            // The browser's own request for a page's favicon fails with 404 and reaches only the console, which names no
            // address. Failed requests of the pages are recorded from their responses instead.
            context.Console += (_, message) =>
            {
                if (message.Type == "error" && !message.Text.StartsWith("Failed to load resource", StringComparison.Ordinal))
                    _errors.Add(message.Text);
            };
            context.Response += (_, response) =>
            {
                if (response.Status >= 400)
                    _errors.Add($"{response.Status} {response.Url}");
            };
            context.WebError += (_, error) => _errors.Add(error.Error);
        }

        public IBrowserContext Context { get; }

        public IPage Page { get; }

        public void AssertNoErrors()
        {
            Assert.True(_errors.Count == 0, "The browser reported errors:\n" + string.Join("\n", _errors));
        }

        public ValueTask DisposeAsync()
        {
            return new ValueTask(Context.CloseAsync());
        }
    }
}
