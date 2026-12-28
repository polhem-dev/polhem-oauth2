using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// Tokens that change with every refresh, as GitHub issues them, and an API that needs them. A refresh invalidates the refresh
    /// token that it used and the access token that came with it, at once, so a client that loses the new tokens is signed out.
    /// </summary>
    /// <remarks>
    /// The API can redirect to the same server under its other host name, <c>127.0.0.1</c>, which is another origin. Each request there is
    /// recorded with whether it had an <c>Authorization</c> header, so that a test sees whether a platform sends the token along.
    /// </remarks>
    internal sealed class FakeSessionApi
    {
        private const string OtherHost = "127.0.0.1";

        // Refresh token to access token. Both are valid as long as the entry exists.
        private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, ConcurrentQueue<bool>> _received = new(StringComparer.Ordinal);

        public void Map(IEndpointRouteBuilder endpoints)
        {
            const string Path = FakeProviderValues.SessionPath;
            endpoints.MapMethods(Path + "/api", [HttpMethods.Get, HttpMethods.Post], AnswerAsync).RequireCors(FakeAuthorizationServer.BrowserCorsPolicy);
            endpoints.MapGet(Path + "/redirect", Redirect).RequireCors(FakeAuthorizationServer.BrowserCorsPolicy);
            endpoints.MapPost(Path + "/revoke", RevokeAsync).RequireCors(FakeAuthorizationServer.BrowserCorsPolicy);
            // The other origin accepts a request with an Authorization header from anywhere, so that a browser that sent one would not
            // be stopped by the policy, and the test would see it.
            endpoints.MapGet(Path + "/other", ReceiveOnOtherHost).RequireCors(FakeAuthorizationServer.OtherHostCorsPolicy);
            endpoints.MapGet(Path + "/received", GetReceived).RequireCors(FakeAuthorizationServer.BrowserCorsPolicy);
        }

        public IResult Issue()
        {
            string refreshToken = "fake-session-refresh-" + CreateSecret();
            string accessToken = "fake-session-access-" + CreateSecret();
            _tokens[refreshToken] = accessToken;
            return Results.Json(new Dictionary<string, object>
            {
                ["access_token"] = accessToken,
                ["token_type"] = "Bearer",
                ["expires_in"] = 3600,
                ["refresh_token"] = refreshToken
            });
        }

        public IResult Refresh(string refreshToken)
        {
            return _tokens.TryRemove(refreshToken, out _) ? Issue() : Results.Json(
                new Dictionary<string, string> { ["error"] = "invalid_grant" }, statusCode: StatusCodes.Status400BadRequest);
        }

        // Returns the body of the request, so that a test sees that a repeated request still has it.
        private async Task<IResult> AnswerAsync(HttpRequest request)
        {
            if (!HasValidToken(request))
                return Results.Unauthorized();
            using var reader = new StreamReader(request.Body);
            return Results.Text("api:" + await reader.ReadToEndAsync(request.HttpContext.RequestAborted));
        }

        private IResult Redirect(HttpRequest request)
        {
            if (!HasValidToken(request))
                return Results.Unauthorized();
            var target = new UriBuilder(Uri.UriSchemeHttps, OtherHost, request.Host.Port ?? 443, FakeProviderValues.SessionPath + "/other")
            {
                Query = QueryString.Create("id", request.Query["id"].ToString()).Add("status", request.Query["status"].ToString()).ToUriComponent()
            };
            return Results.Redirect(target.Uri.AbsoluteUri);
        }

        private IResult ReceiveOnOtherHost(HttpRequest request)
        {
            if (request.Host.Host != OtherHost)
                return Results.BadRequest("This address stands for another host.");
            _received.GetOrAdd(request.Query["id"].ToString(), _ => new()).Enqueue(request.Headers.ContainsKey("Authorization"));
            return request.Query["status"] == "401" ? Results.Unauthorized() : Results.Text("other");
        }

        // One word for each request that reached the other host: "token" or "none".
        private IResult GetReceived(HttpRequest request)
        {
            return Results.Text(_received.TryGetValue(request.Query["id"].ToString(), out var received)
                ? string.Join(' ', received.Select(hadToken => hadToken ? "token" : "none"))
                : string.Empty);
        }

        private async Task<IResult> RevokeAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            string token = form["token"].ToString();
            // An access token ends alone, so a test can make the API answer 401 while the refresh token still works.
            if (form["token_type_hint"] == "access_token")
            {
                foreach (var pair in _tokens.Where(pair => pair.Value == token))
                    _tokens[pair.Key] = string.Empty;
            }
            else
            {
                _tokens.TryRemove(token, out _);
            }
            return Results.Ok();
        }

        private bool HasValidToken(HttpRequest request)
        {
            const string Scheme = "Bearer ";
            string authorization = request.Headers.Authorization.ToString();
            return authorization.Length > Scheme.Length && authorization.StartsWith(Scheme, StringComparison.Ordinal)
                && _tokens.Values.Contains(authorization[Scheme.Length..]);
        }

        private static string CreateSecret()
        {
            return WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
        }
    }
}
