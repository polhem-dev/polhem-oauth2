using System.ComponentModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Polhem.OAuth2.FakeProvider;
using Polhem.OAuth2.UnitTests;

namespace Polhem.OAuth2.DeviceTests.EndToEnd;

/// <summary>
/// Signs in to tests/Polhem.OAuth2.FakeProvider through the browser of the platform, in each mode that the platform table
/// of ADR-006 lists. A user canceling the browser cannot be automated here and is checked by hand.
/// </summary>
public class FakeProviderSignInTests
{
    // The first sign-in of a run starts the browser of the platform, which did not finish within 30 seconds for Mac Catalyst
    // on GitHub-hosted runners; the later ones take a few seconds. The runner stops waiting for the application after the
    // `DeviceRunnersDataTimeout` of device-tests.yml, 120 seconds, so this stays below it.
    private static readonly TimeSpan s_signInTimeout = TimeSpan.FromSeconds(90);

    [AppSignInFact]
    [DisplayName("A direct sign-in through WebAuthenticator returns the user of the fake provider")]
    public async Task AppSignIn_FakeProvider_ReturnsUser()
    {
        var client = new AppOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.ClientId, FakeProviderValues.AppRedirectUri), AuthenticateAsync);

        var result = await client.SignInAsync().WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
    }

    [AppSignInFact]
    [DisplayName("A direct sign-in that the provider denies returns a failed result with the error code")]
    public async Task AppSignIn_ProviderDenies_ReturnsFailedResult()
    {
        var client = new AppOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.DeniedClientId, FakeProviderValues.AppRedirectUri), AuthenticateAsync);

        var result = await client.SignInAsync().WithTimeout(s_signInTimeout);

        Assert.False(result.IsSuccess);
        Assert.Equal("access_denied", Assert.IsType<OAuth2Exception>(result.Exception).Error);
    }

    [AppSignInFact]
    [DisplayName("A relayed sign-in to the GitHub mode of the fake provider returns the numeric ID and the primary email address")]
    public async Task RelaySignIn_FakeGitHub_RedeemsUserWithPrimaryEmail()
    {
        using var user = await RelaySignInAsync(FakeProviderValues.GitHubRelayClientName);

        Assert.Equal(FakeProviderValues.GitHubUserId.ToString(CultureInfo.InvariantCulture), user.RootElement.GetProperty("userId").GetString());
        Assert.Equal(FakeProviderValues.UserName, user.RootElement.GetProperty("userName").GetString());
        Assert.Equal(FakeProviderValues.Email, user.RootElement.GetProperty("email").GetString());
    }

    [AppSignInFact]
    [DisplayName("A direct sign-in to an OpenID Connect provider read from its discovery document returns the user of the ID token")]
    public async Task AppSignIn_FakeOidcDiscovery_ReturnsUserOfIdToken()
    {
        var options = await FakeProvider.CreateOidcOptionsAsync(FakeProviderValues.ClientId, FakeProviderValues.AppRedirectUri).WithTimeout();
        var client = new AppOAuth2Client(options, AuthenticateAsync);

        var result = await client.SignInAsync().WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.Equal("Fake OpenID Connect", result.ProviderName);
        Assert.Empty(options.UserInfoEndpoint);
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
    }

    [AppSignInFact]
    [DisplayName("A sign-in through the back-end relay returns the user after the application redeems its code")]
    public async Task RelaySignIn_FakeProvider_RedeemsUser()
    {
        using var user = await RelaySignInAsync(FakeProviderValues.RelayClientName);

        Assert.Equal(FakeProviderValues.UserId, user.RootElement.GetProperty("userId").GetString());
        Assert.Equal(FakeProviderValues.Email, user.RootElement.GetProperty("email").GetString());
    }

    [AppSignInFact]
    [DisplayName("A relayed sign-in to the Sign in with Apple mode, which returns to the back end with a form POST, returns the user with the name of the user parameter")]
    public async Task RelaySignIn_FakeAppleFormPost_RedeemsUserWithName()
    {
        using var user = await RelaySignInAsync(FakeProviderValues.AppleRelayClientName);

        Assert.Equal(FakeProviderValues.UserId, user.RootElement.GetProperty("userId").GetString());
        Assert.Equal(FakeProviderValues.UserName, user.RootElement.GetProperty("userName").GetString());
        Assert.Equal(FakeProviderValues.Email, user.RootElement.GetProperty("email").GetString());
    }

    [AppSignInFact]
    [DisplayName("A relayed sign-in to an OpenID Connect provider without a user information endpoint returns the user of the ID token")]
    public async Task RelaySignIn_FakeOidc_RedeemsUserOfIdToken()
    {
        using var user = await RelaySignInAsync(FakeProviderValues.OidcRelayClientName);

        Assert.Equal(FakeProviderValues.UserId, user.RootElement.GetProperty("userId").GetString());
        Assert.Equal(FakeProviderValues.UserName, user.RootElement.GetProperty("userName").GetString());
        Assert.Equal(FakeProviderValues.Email, user.RootElement.GetProperty("email").GetString());
    }

    [AppSignInFact]
    [DisplayName("A direct sign-in to an OAuth2 provider without OpenID Connect returns the user that the options map")]
    public async Task AppSignIn_FakeOAuth2_ReturnsMappedUser()
    {
        var options = FakeProvider.CreateOAuth2Options(FakeProviderValues.ClientId, FakeProviderValues.AppRedirectUri);

        var result = await new AppOAuth2Client(options, AuthenticateAsync).SignInAsync().WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.Equal(FakeProviderValues.OAuth2ProviderName, result.ProviderName);
        Assert.True(FakeProvider.IsKnownOAuth2Account(result.UserInfo));
    }

    [AppSignInFact]
    [DisplayName("A relayed sign-in to an OAuth2 provider without OpenID Connect returns the user that the options map")]
    public async Task RelaySignIn_FakeOAuth2_RedeemsMappedUser()
    {
        using var user = await RelaySignInAsync(FakeProviderValues.OAuth2RelayClientName);

        Assert.Equal(FakeProviderValues.OAuth2AccountId.ToString(CultureInfo.InvariantCulture), user.RootElement.GetProperty("userId").GetString());
        Assert.Equal(FakeProviderValues.UserName, user.RootElement.GetProperty("userName").GetString());
        Assert.Equal(FakeProviderValues.Email, user.RootElement.GetProperty("email").GetString());
    }

    private static async Task<JsonDocument> RelaySignInAsync(string clientName)
    {
        string verifier = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));
        string challenge = Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var start = FakeProvider.GetUri($"auth/app/{clientName}"
            + $"?redirect_uri={Uri.EscapeDataString(FakeProviderValues.RelayRedirectUri)}&code_challenge={challenge}");

        var callback = await AuthenticateAsync(start, new Uri(FakeProviderValues.RelayRedirectUri), CancellationToken.None).WithTimeout(s_signInTimeout);
        string? code = CallbackQuery.FromUri(callback).Code;
        Assert.False(string.IsNullOrEmpty(code), callback.ToString());

        return await RedeemAsync(clientName, code!, verifier);
    }

    private static async Task<JsonDocument> RedeemAsync(string clientName, string code, string verifier)
    {
        using var http = new HttpClient();
        using var response = await http.PostAsync(FakeProvider.GetUri("auth/app/redeem"), new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client"] = clientName,
            ["code"] = code,
            ["code_verifier"] = verifier
        })).WithTimeout();
        string body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, body);
        return JsonDocument.Parse(body);
    }

    [LoopbackSignInFact]
    [DisplayName("A loopback sign-in through the default browser returns the user of the fake provider")]
    public async Task LoopbackSignIn_FakeProvider_ReturnsUser()
    {
        var client = new LoopbackOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.ClientId, "http://127.0.0.1:0/callback"));

        var result = await client.SignInAsync().WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
    }

    [LoopbackSignInFact]
    [DisplayName("A loopback sign-in to an OpenID Connect provider read from its discovery document returns the user of the ID token")]
    public async Task LoopbackSignIn_FakeOidcDiscovery_ReturnsUserOfIdToken()
    {
        var options = await FakeProvider.CreateOidcOptionsAsync(FakeProviderValues.ClientId, "http://127.0.0.1:0/callback").WithTimeout();

        var result = await new LoopbackOAuth2Client(options).SignInAsync().WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
    }

    [LoopbackSignInFact]
    [DisplayName("A loopback sign-in to an OAuth2 provider without OpenID Connect returns the user that the options map")]
    public async Task LoopbackSignIn_FakeOAuth2_ReturnsMappedUser()
    {
        var options = FakeProvider.CreateOAuth2Options(FakeProviderValues.ClientId, "http://127.0.0.1:0/callback");

        var result = await new LoopbackOAuth2Client(options).SignInAsync().WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownOAuth2Account(result.UserInfo));
    }

    [LoopbackSignInFact]
    [DisplayName("A desktop sign-in through the back-end relay returns the user after the application redeems its code")]
    public async Task LoopbackRelaySignIn_FakeProvider_RedeemsUser()
    {
        var client = new LoopbackRelayClient("http://127.0.0.1:0/callback");

        var result = await client.SignInAsync((redirectUri, codeChallenge) => FakeProvider.GetUri(
            $"auth/app/{FakeProviderValues.RelayClientName}?redirect_uri={Uri.EscapeDataString(redirectUri.AbsoluteUri)}&code_challenge={codeChallenge}"))
            .WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        using var user = await RedeemAsync(FakeProviderValues.RelayClientName, result.Code, result.CodeVerifier);
        Assert.Equal(FakeProviderValues.UserId, user.RootElement.GetProperty("userId").GetString());
        Assert.Equal(FakeProviderValues.Email, user.RootElement.GetProperty("email").GetString());
    }

    // An ephemeral session shares no cookies with the browser, so iOS and Mac Catalyst skip the prompt that asks the user
    // whether the application may sign in, which a test cannot answer.
    private static Task<Uri> AuthenticateAsync(Uri url, Uri callbackUrl, CancellationToken cancellationToken)
    {
        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var result = await WebAuthenticator.Default.AuthenticateAsync(new WebAuthenticatorOptions
            {
                Url = url,
                CallbackUrl = callbackUrl,
                PrefersEphemeralWebBrowserSession = true
            });
            return result.CallbackUri;
        });
    }
}
