using System.ComponentModel;
using System.Globalization;
using Polhem.OAuth2.FakeProvider;
using Polhem.OAuth2.UnitTests;

namespace Polhem.OAuth2.DeviceTests.EndToEnd;

/// <summary>
/// Signs in to tests/Polhem.OAuth2.FakeProvider with a device code, with the clock and the HTTP client of the platform. A
/// request to the verification page stands for the user on the other device. Returning from the background cannot be
/// automated here; ADR-014 records how it was checked by hand.
/// </summary>
public class FakeProviderDeviceFlowTests
{
    private static readonly TimeSpan s_signInTimeout = TimeSpan.FromSeconds(90);

    [FakeProviderFact]
    [DisplayName("A sign-in with a device code returns the user, and its refresh token works")]
    public async Task DeviceSignIn_FakeProvider_ReturnsUserAndRefreshes()
    {
        var client = new DeviceOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.ClientId, string.Empty));

        var result = await client.SignInAsync(ApproveAsync).WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
        Assert.NotEmpty((await client.RefreshTokenAsync(result.Token!.RefreshToken!).WithTimeout()).AccessToken);
    }

    [FakeProviderFact]
    [DisplayName("A sign-in with a device code survives a lost connection, a server error and slow_down")]
    public async Task DeviceSignIn_UnstableProvider_ReturnsUser()
    {
        var client = new DeviceOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.UnstableClientId, string.Empty));

        var result = await client.SignInAsync(ApproveAsync).WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
    }

    [FakeProviderFact]
    [DisplayName("A sign-in with a device code that the user declines returns a failed result with the error code")]
    public async Task DeviceSignIn_Declined_ReturnsFailedResult()
    {
        var client = new DeviceOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.DeniedClientId, string.Empty));

        var result = await client.SignInAsync(ApproveAsync).WithTimeout(s_signInTimeout);

        Assert.Equal("access_denied", Assert.IsType<OAuth2Exception>(result.Exception).Error);
    }

    [FakeProviderFact]
    [DisplayName("A device code that nobody enters expires with a TimeoutException")]
    public async Task DeviceSignIn_NotApproved_Expires()
    {
        var client = new DeviceOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.WaitingClientId, string.Empty));

        var result = await client.SignInAsync(_ => Task.CompletedTask).WithTimeout(s_signInTimeout);

        Assert.IsType<TimeoutException>(result.Exception);
    }

    [FakeProviderFact]
    [DisplayName("Canceling the wait for the user returns a failed result")]
    public async Task DeviceSignIn_Canceled_ReturnsFailedResult()
    {
        var client = new DeviceOAuth2Client(FakeProvider.CreateOptions(FakeProviderValues.ClientId, string.Empty));
        using var cancellation = new CancellationTokenSource();

        var result = await client.SignInAsync(
            _ =>
            {
                cancellation.CancelAfter(TimeSpan.FromSeconds(2));
                return Task.CompletedTask;
            },
            cancellation.Token).WithTimeout(s_signInTimeout);

        Assert.IsType<OperationCanceledException>(result.Exception, exactMatch: false);
    }

    [FakeProviderFact]
    [DisplayName("A sign-in with the device endpoint of a discovery document returns the user of the ID token")]
    public async Task DeviceSignIn_FakeOidcDiscovery_ReturnsUserOfIdToken()
    {
        var options = await FakeProvider.CreateOidcOptionsAsync(FakeProviderValues.ClientId, string.Empty).WithTimeout();

        var result = await new DeviceOAuth2Client(options).SignInAsync(ApproveAsync).WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownUser(result.UserInfo));
    }

    [FakeProviderFact]
    [DisplayName("A sign-in with a device code to an OAuth2 provider without OpenID Connect returns the user that the options map")]
    public async Task DeviceSignIn_FakeOAuth2_ReturnsMappedUser()
    {
        var options = FakeProvider.CreateOAuth2Options(FakeProviderValues.ClientId, string.Empty);

        var result = await new DeviceOAuth2Client(options).SignInAsync(ApproveAsync).WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.True(FakeProvider.IsKnownOAuth2Account(result.UserInfo));
    }

    [FakeProviderFact]
    [DisplayName("A sign-in with a device code to the GitHub mode, which reports errors with status 200, needs no client secret")]
    public async Task DeviceSignIn_FakeGitHub_ReturnsUserWithPrimaryEmail()
    {
        var options = new GitHubOAuth2Options
        {
            ClientId = FakeProviderValues.ClientId,
            DeviceAuthorizationEndpoint = FakeProvider.GetUri("github/login/device/code").AbsoluteUri,
            TokenEndpoint = FakeProvider.GetUri("github/login/oauth/access_token").AbsoluteUri,
            UserInfoEndpoint = FakeProvider.GetUri("github/user").AbsoluteUri
        };

        var result = await new DeviceOAuth2Client(options).SignInAsync(ApproveAsync).WithTimeout(s_signInTimeout);

        Assert.True(result.IsSuccess, result.Exception?.ToString());
        Assert.Equal(FakeProviderValues.GitHubUserId.ToString(CultureInfo.InvariantCulture), result.UserInfo!.UserId);
        Assert.Equal(FakeProviderValues.Email, result.UserInfo.Email);
    }

    // Opens the verification page, which the fake provider takes as the decision of the user.
    private static async Task ApproveAsync(DeviceCodeInfo code)
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync(code.VerificationUriComplete).WithTimeout();
        response.EnsureSuccessStatusCode();
    }
}
