using Polhem.OAuth2.FakeProvider;

namespace Polhem.OAuth2.BrowserTests.App
{
    /// <summary>
    /// The steps of the session button: calls the API of the fake provider through a <see cref="TokenSessionHandler"/> and describes what
    /// happened, for the test to read from the page.
    /// </summary>
    internal static class SessionCheck
    {
        public static async Task<string> RunAsync(AppOAuth2Client client, TokenResponse token, Uri provider)
        {
            var clock = new ShiftedClock();
            var session = new TokenSession(client.RefreshTokenAsync, options: new TokenSessionOptions { TimeProvider = clock, Revoke = client.RevokeTokenAsync });
            await session.StartAsync(token);
            // A token that has just been issued is not refreshed after a 401.
            clock.Offset = TimeSpan.FromMinutes(10);
            using var http = new HttpClient(new TokenSessionHandler(session, [provider]) { InnerHandler = new HttpClientHandler() });
            var api = new Uri(provider, FakeProviderValues.SessionPath + "/api");

            string first = await PostAsync(http, api, "first");
            // The API answers 401 to the next request, and the refresh token still works.
            await client.RevokeTokenAsync(await session.GetAccessTokenAsync(), TokenKind.AccessToken);
            string second = await PostAsync(http, api, "second");
            string redirected = await FollowAsync(http, provider, string.Empty);
            // Without this the token would be too new to be refreshed after a 401, whether the redirect is noticed or not.
            clock.Offset += TimeSpan.FromMinutes(10);
            string refused = await FollowAsync(http, provider, "401");
            await session.RevokeAndSignOutAsync();
            string end = await session.IsSignedInAsync() ? "still signed in" : "signed out";
            return $"session: {first}, {second}, {redirected}, {refused}, {end}";
        }

        private static async Task<string> PostAsync(HttpClient http, Uri api, string body)
        {
            using var response = await http.PostAsync(api, new StringContent(body));
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync() : response.StatusCode.ToString();
        }

        // Reports the status and what the other host received: one "none" for each request without a token.
        private static async Task<string> FollowAsync(HttpClient http, Uri provider, string status)
        {
            string id = Guid.NewGuid().ToString("N");
            using var response = await http.GetAsync(new Uri(provider, $"{FakeProviderValues.SessionPath}/redirect?id={id}&status={status}"));
            using var plain = new HttpClient();
            string received = await plain.GetStringAsync(new Uri(provider, $"{FakeProviderValues.SessionPath}/received?id={id}"));
            return $"redirect {response.StatusCode} {received}";
        }

        private sealed class ShiftedClock : TimeProvider
        {
            public TimeSpan Offset { get; set; }

            public override DateTimeOffset GetUtcNow()
            {
                return base.GetUtcNow() + Offset;
            }
        }
    }
}
