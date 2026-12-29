using System.ComponentModel;
using System.Net;
using Polhem.OAuth2.FakeProvider;
using Polhem.OAuth2.UnitTests;

namespace Polhem.OAuth2.DeviceTests.EndToEnd;

/// <summary>
/// Keeps a <see cref="TokenSession"/> at the mode of tests/Polhem.OAuth2.FakeProvider whose tokens change with every refresh, and calls
/// its API with the HTTP handler of the platform. The tokens come from a sign-in with a device code, which needs no browser. The clock
/// of the session is moved by the test, the provider's is not, so the provider decides which tokens it accepts.
/// </summary>
public class FakeProviderSessionTests
{
    private static readonly TimeSpan s_signInTimeout = TimeSpan.FromSeconds(90);
    private static readonly Uri s_api = GetSessionUri("api");

    [FakeProviderFact]
    [DisplayName("A session refreshes with the latest refresh token each time, and the next run continues with it")]
    public async Task Session_RotatingRefreshToken_KeepsWorking()
    {
        var test = await StartAsync();
        string first = await test.Session.GetAccessTokenAsync().WithTimeout();
        for (int i = 0; i < 3; i++)
        {
            test.Clock.Advance(TimeSpan.FromHours(2));
            await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => test.Session.GetAccessTokenAsync())).WithTimeout();
        }

        var next = new TokenSession(test.Client.RefreshTokenAsync, test.Store, new TokenSessionOptions { TimeProvider = test.Clock });
        test.Clock.Advance(TimeSpan.FromHours(2));
        using var http = CreateHttpClient(next);
        Assert.Equal("api:", await http.GetStringAsync(s_api).WithTimeout());
        Assert.NotEqual(first, await next.GetAccessTokenAsync().WithTimeout());
    }

    [FakeProviderFact]
    [DisplayName("After a 401 the platform's handler sends the request again with a new token and the same body")]
    public async Task Handler_Unauthorized_RefreshesAndRepeats()
    {
        var test = await StartAsync();
        using var http = CreateHttpClient(test.Session);
        await test.EndAccessTokenAsync();

        using var response = await http.PostAsync(s_api, new StringContent("body")).WithTimeout();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("api:body", await response.Content.ReadAsStringAsync().WithTimeout());
    }

    [FakeProviderFact]
    [DisplayName("A redirect to another host does not take the access token along")]
    public async Task Handler_RedirectToOtherHost_DoesNotSendToken()
    {
        var test = await StartAsync();
        using var http = CreateHttpClient(test.Session);
        string id = Guid.NewGuid().ToString("N");

        using var response = await http.GetAsync(GetSessionUri("redirect?id=" + id)).WithTimeout();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("other", await response.Content.ReadAsStringAsync().WithTimeout());
        Assert.Equal("none", await GetReceivedAsync(id));
    }

    [FakeProviderFact]
    [DisplayName("A 401 from the host of a redirect does not send a token there")]
    public async Task Handler_RedirectedHostAnswers401_DoesNotSendToken()
    {
        var test = await StartAsync();
        using var http = CreateHttpClient(test.Session);
        string id = Guid.NewGuid().ToString("N");

        using var response = await http.GetAsync(GetSessionUri("redirect?status=401&id=" + id)).WithTimeout();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("token", await GetReceivedAsync(id));
    }

    [FakeProviderFact]
    [DisplayName("Revoking ends the refresh token at the provider")]
    public async Task RevokeAndSignOut_EndsRefreshToken()
    {
        var test = await StartAsync();
        string refreshToken = StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken!;

        await test.Session.RevokeAndSignOutAsync().WithTimeout();

        Assert.Null(test.Store.Value);
        var exception = await Assert.ThrowsAsync<OAuth2Exception>(() => test.Client.RefreshTokenAsync(refreshToken).WithTimeout());
        Assert.Equal("invalid_grant", exception.Error);
    }

    [FakeProviderFact]
    [DisplayName("A refresh token that was already used ends the sign-in")]
    public async Task Session_UsedRefreshToken_EndsSignIn()
    {
        var test = await StartAsync();
        await test.Client.RefreshTokenAsync(StoredToken.Deserialize(test.Store.Value, out _)!.RefreshToken!).WithTimeout();
        test.Clock.Advance(TimeSpan.FromHours(2));

        var exception = await Assert.ThrowsAsync<SignInRequiredException>(() => test.Session.GetAccessTokenAsync().WithTimeout());

        Assert.Equal("invalid_grant", exception.Error);
        Assert.Null(test.Store.Value);
    }

    private static Uri GetSessionUri(string pathAndQuery)
    {
        // A field initializer reads this also when the tests are skipped.
        return FakeProvider.Origin is null ? new Uri("https://localhost") : FakeProvider.GetUri(FakeProviderValues.SessionPath + "/" + pathAndQuery);
    }

    // The default handler of the platform follows redirects, which is what an application gets when it changes nothing.
    private static HttpClient CreateHttpClient(TokenSession session)
    {
        return new HttpClient(new TokenSessionHandler(session, [new Uri(s_api.GetLeftPart(UriPartial.Authority))]) { InnerHandler = new HttpClientHandler() });
    }

    private static async Task<string> GetReceivedAsync(string id)
    {
        using var http = new HttpClient();
        return await http.GetStringAsync(GetSessionUri("received?id=" + id)).WithTimeout();
    }

    private static async Task<SignedInSession> StartAsync()
    {
        var client = new DeviceOAuth2Client(FakeOAuth2Options.CreateSession(s_api.GetLeftPart(UriPartial.Authority), string.Empty));
        var result = await client.AuthorizeAsync(FakeProvider.ApproveAsync).WithTimeout(s_signInTimeout);
        Assert.True(result.IsSuccess, result.Exception?.ToString());

        var clock = new SessionTestClock();
        var store = new FakeTokenStore();
        var session = new TokenSession(client.RefreshTokenAsync, store, new TokenSessionOptions { TimeProvider = clock, Revoke = client.RevokeTokenAsync });
        await session.StartAsync(result.Token);
        // A token that has just been issued is not refreshed after a 401.
        clock.Advance(TimeSpan.FromMinutes(10));
        return new SignedInSession(client, session, store, clock);
    }

    private sealed record SignedInSession(DeviceOAuth2Client Client, TokenSession Session, FakeTokenStore Store, SessionTestClock Clock)
    {
        // The refresh token stays valid.
        public async Task EndAccessTokenAsync()
        {
            await Client.RevokeTokenAsync(await Session.GetAccessTokenAsync(), TokenKind.AccessToken).WithTimeout();
        }
    }
}
