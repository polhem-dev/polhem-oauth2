using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;

namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// The device authorization grant (RFC 8628) of the fake provider: issues the codes, lets a request to the verification page
    /// stand for the user who enters the code, and answers the polls of the token endpoint.
    /// </summary>
    internal sealed class FakeDeviceAuthorizations
    {
        private const string GrantType = "urn:ietf:params:oauth:grant-type:device_code";

        private readonly ConcurrentDictionary<string, FakeDeviceCode> _codes = new(StringComparer.Ordinal);
        private readonly string _verificationUri;

        public FakeDeviceAuthorizations(string origin)
        {
            _verificationUri = origin + FakeProviderValues.DevicePagePath;
        }

        public static bool IsDeviceGrant(IFormCollection form)
        {
            return form["grant_type"] == GrantType;
        }

        /// <summary>
        /// Issues the codes. No client of the fake provider may send a secret, because every device client is a public one.
        /// </summary>
        public async Task<IResult> CreateAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            string clientId = form["client_id"].ToString();
            if (form.ContainsKey("client_secret")
                || clientId is not (FakeProviderValues.ClientId or FakeProviderValues.DeniedClientId or FakeProviderValues.WaitingClientId or FakeProviderValues.UnstableClientId))
            {
                return Results.Json(new Dictionary<string, string> { ["error"] = "invalid_client" }, statusCode: StatusCodes.Status401Unauthorized);
            }

            string deviceCode = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
            string userCode = RandomNumberGenerator.GetString("BCDFGHJKLMNPQRSTVWXZ", 8);
            // The waiting client never gets an approval, so its code expires within a test.
            int lifetime = clientId == FakeProviderValues.WaitingClientId ? 4 : 300;
            _codes[deviceCode] = new FakeDeviceCode(clientId, userCode, DateTimeOffset.UtcNow.AddSeconds(lifetime));
            return Results.Json(new Dictionary<string, object>
            {
                ["device_code"] = deviceCode,
                ["user_code"] = userCode,
                ["verification_uri"] = _verificationUri,
                ["verification_uri_complete"] = QueryHelpers.AddQueryString(_verificationUri, "user_code", userCode),
                ["expires_in"] = lifetime,
                ["interval"] = 1
            });
        }

        /// <summary>
        /// The page where the user enters the code. Opening it with a code completes the sign-in without asking.
        /// </summary>
        public IResult Visit(HttpRequest request)
        {
            string userCode = request.Query["user_code"].ToString();
            var code = _codes.Values.FirstOrDefault(code => code.UserCode == userCode);
            if (code is null)
                return Results.NotFound("The code is not known.");

            code.IsVisited = true;
            return Results.Content("<!doctype html><html><body><p>Return to the application.</p></body></html>", "text/html");
        }

        /// <summary>
        /// Answers one poll.
        /// </summary>
        /// <param name="request">The token request.</param>
        /// <param name="form">The form of the request.</param>
        /// <param name="createToken">Creates the token response for a client ID.</param>
        /// <param name="errorStatus">The status code of an error, 200 for the GitHub mode.</param>
        /// <returns>The response.</returns>
        public IResult Poll(HttpRequest request, IFormCollection form, Func<string, IResult> createToken, int errorStatus)
        {
            string deviceCode = form["device_code"].ToString();
            if (!_codes.TryGetValue(deviceCode, out var code) || form["client_id"] != code.ClientId || form.ContainsKey("client_secret"))
                return Error("invalid_grant", errorStatus);
            if (DateTimeOffset.UtcNow >= code.ExpiresAt)
                return Error("expired_token", errorStatus);

            int poll = code.CountPoll();
            if (code.ClientId == FakeProviderValues.UnstableClientId)
            {
                switch (poll)
                {
                    case 1:
                        // The connection ends without a response.
                        request.HttpContext.Abort();
                        return Results.Empty;
                    case 2:
                        return Results.Content("<html>unavailable</html>", "text/html", statusCode: StatusCodes.Status503ServiceUnavailable);
                    case 3:
                        return Error("slow_down", errorStatus);
                }
            }
            // The first poll is always too early, so every sign-in waits at least once more.
            if (poll == 1 || !code.IsVisited)
                return Error("authorization_pending", errorStatus);

            // The code is used once, whatever the outcome.
            if (!_codes.TryRemove(deviceCode, out _))
                return Error("invalid_grant", errorStatus);
            return code.ClientId == FakeProviderValues.DeniedClientId ? Error("access_denied", errorStatus) : createToken(code.ClientId);
        }

        private static IResult Error(string error, int status)
        {
            return Results.Json(new Dictionary<string, string> { ["error"] = error }, statusCode: status);
        }
    }
}
