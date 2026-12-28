using System.ComponentModel;
using Polhem.OAuth2.FakeProvider;
using Polhem.OAuth2.UnitTests;

namespace Polhem.OAuth2.DeviceTests.EndToEnd;

/// <summary>
/// Revokes tokens at tests/Polhem.OAuth2.FakeProvider with the HTTP client of the platform. The tokens come from a sign-in with a
/// device code, which needs no browser. A refresh that fails afterwards shows that the provider revoked the token.
/// </summary>
public class FakeProviderRevocationTests
{
    private static readonly TimeSpan s_signInTimeout = TimeSpan.FromSeconds(90);

    [FakeProviderFact]
    [DisplayName("A revoked refresh token no longer refreshes, and revoking it again succeeds")]
    public async Task RevokeToken_RefreshToken_CannotRefresh()
    {
        await AssertRevokesAsync(FakeProvider.CreateOptions(FakeProviderValues.ClientId, string.Empty));
    }

    [FakeProviderFact]
    [DisplayName("A token is revoked at the revocation endpoint of a discovery document")]
    public async Task RevokeToken_FakeOidcDiscovery_CannotRefresh()
    {
        await AssertRevokesAsync(await FakeProvider.CreateOidcOptionsAsync(FakeProviderValues.ClientId, string.Empty).WithTimeout());
    }

    [FakeProviderFact]
    [DisplayName("A custom OAuth2 provider that reports invalid_token for a token revoked before counts as a success")]
    public async Task RevokeToken_FakeOAuth2_CannotRefresh()
    {
        await AssertRevokesAsync(FakeProvider.CreateOAuth2Options(FakeProviderValues.ClientId, string.Empty));
    }

    [FakeProviderFact]
    [DisplayName("The LINE options revoke with the parameters of LINE, which reports a token revoked before as invalid_request")]
    public async Task RevokeToken_FakeLine_UsesLineParameters()
    {
        var client = new DeviceOAuth2Client(new LineOAuth2Options
        {
            ClientId = FakeProviderValues.ClientId,
            DeviceAuthorizationEndpoint = FakeProvider.GetUri("oauth/device/code").AbsoluteUri,
            TokenEndpoint = FakeProvider.GetUri("oauth/token").AbsoluteUri,
            RevocationEndpoint = FakeProvider.GetUri(FakeProviderValues.LineRevocationPath).AbsoluteUri
        });
        var token = await SignInAsync(client);

        await client.RevokeTokenAsync(token.AccessToken, TokenKind.AccessToken).WithTimeout();
        await client.RevokeTokenAsync(token.RefreshToken!, TokenKind.RefreshToken).WithTimeout();

        await AssertCannotRefreshAsync(client, token);
        var exception = await Assert.ThrowsAsync<OAuth2Exception>(
            () => client.RevokeTokenAsync(token.RefreshToken!, TokenKind.RefreshToken).WithTimeout());
        Assert.Equal("invalid_request", exception.Error);
    }

    private static async Task AssertRevokesAsync(OAuth2OptionsBase options)
    {
        var client = new DeviceOAuth2Client(options);
        var token = await SignInAsync(client);

        await client.RevokeTokenAsync(token.AccessToken, TokenKind.AccessToken).WithTimeout();
        Assert.NotEmpty((await client.RefreshTokenAsync(token.RefreshToken!).WithTimeout()).AccessToken);

        await client.RevokeTokenAsync(token.RefreshToken!, TokenKind.RefreshToken).WithTimeout();
        await AssertCannotRefreshAsync(client, token);
        await client.RevokeTokenAsync(token.RefreshToken!, TokenKind.RefreshToken).WithTimeout();
    }

    private static async Task<TokenResponse> SignInAsync(DeviceOAuth2Client client)
    {
        var result = await client.AuthorizeAsync(FakeProvider.ApproveAsync).WithTimeout(s_signInTimeout);
        Assert.True(result.IsSuccess, result.Exception?.ToString());
        return result.Token;
    }

    private static async Task AssertCannotRefreshAsync(DeviceOAuth2Client client, TokenResponse token)
    {
        var exception = await Assert.ThrowsAsync<OAuth2Exception>(() => client.RefreshTokenAsync(token.RefreshToken!).WithTimeout());
        Assert.Equal("invalid_grant", exception.Error);
    }
}
