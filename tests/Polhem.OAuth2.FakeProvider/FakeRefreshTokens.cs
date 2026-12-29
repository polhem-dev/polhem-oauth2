using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// The refresh tokens of the fake provider and their revocation (RFC 7009). Every sign-in gets a refresh token of its own, so
    /// revoking one does not affect another test. An access token is accepted by the revocation endpoints and keeps working, as
    /// it does at a provider whose access tokens are checked without asking the authorization server.
    /// </summary>
    internal sealed class FakeRefreshTokens
    {
        private const string RefreshTokenField = "refresh_token";

        private readonly ConcurrentDictionary<string, bool> _tokens = new(StringComparer.Ordinal);
        private readonly string _accessToken;

        public FakeRefreshTokens(string accessToken)
        {
            _accessToken = accessToken;
        }

        public string Issue()
        {
            string token = "fake-refresh-token-" + WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
            _tokens[token] = true;
            return token;
        }

        public bool IsValid(string token)
        {
            return _tokens.ContainsKey(token);
        }

        /// <summary>
        /// Revokes a token and answers 200 for one that is not known, as the specification asks.
        /// </summary>
        public Task<IResult> RevokeAsync(HttpRequest request)
        {
            return RevokeAsync(request, clientSecret: null, reportUnknown: false);
        }

        /// <summary>
        /// Revokes a token and answers <c>invalid_token</c> for one that is not known, as Google does.
        /// </summary>
        public Task<IResult> RevokeKnownAsync(HttpRequest request)
        {
            return RevokeAsync(request, clientSecret: null, reportUnknown: true);
        }

        /// <summary>
        /// Revokes a token for a client that must send its secret, as Apple requires.
        /// </summary>
        public Task<IResult> RevokeAuthenticatedAsync(HttpRequest request, string clientSecret)
        {
            return RevokeAsync(request, clientSecret, reportUnknown: false);
        }

        /// <summary>
        /// Revokes a token the way LINE does: the parameter is named after the kind of the token, and the standard one is refused.
        /// </summary>
        public async Task<IResult> RevokeLineAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            if (form.ContainsKey("token") || form.ContainsKey(RefreshTokenField) == form.ContainsKey("access_token"))
                return Error("invalid_request");
            bool known = form.ContainsKey(RefreshTokenField)
                ? _tokens.TryRemove(form[RefreshTokenField].ToString(), out _)
                : form["access_token"] == _accessToken;
            return known ? Results.Ok() : Error("invalid_request");
        }

        private async Task<IResult> RevokeAsync(HttpRequest request, string? clientSecret, bool reportUnknown)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            // Only the clients that must authenticate may send a secret, because every other client is a public one.
            if (form["client_id"].ToString().Length == 0 || form["client_secret"].FirstOrDefault() != clientSecret)
                return Error("invalid_client");

            string token = form["token"].ToString();
            string hint = form["token_type_hint"].ToString();
            if (token.Length == 0 || hint is not (RefreshTokenField or "access_token"))
                return Error("invalid_request");

            bool known = hint == RefreshTokenField ? _tokens.TryRemove(token, out _) : token == _accessToken;
            return known || !reportUnknown ? Results.Ok() : Error("invalid_token");
        }

        private static IResult Error(string code)
        {
            return Results.Json(new Dictionary<string, string> { ["error"] = code }, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
