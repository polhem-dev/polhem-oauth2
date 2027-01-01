using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Polhem.OAuth2.FakeProvider
{
    /// <summary>
    /// The authorization, token and user information endpoints of Auth0, reduced to what a sign-in needs. The authorization
    /// endpoint consents without a page, so a browser that follows the redirects completes the sign-in on its own.
    /// </summary>
    /// <remarks>
    /// Under <c>/github</c> the same server answers the way GitHub does: the token endpoint reports an error with status 200,
    /// answers in form encoding unless the request asks for JSON, and issues no refresh token; the API refuses a request
    /// without a <c>User-Agent</c> header; and <c>/user</c> has no email address, which <c>/user/emails</c> lists instead.
    /// Under <c>/oidc</c> it is an OpenID Connect provider with a discovery document and no user information endpoint, whose
    /// token endpoint returns the user in an ID token.
    /// Under <c>/oauth2</c> it is an OAuth2 provider without OpenID Connect: the authorization endpoint refuses a <c>scope</c>
    /// parameter, even an empty one, and names its issuer in the redirect as the OpenID Connect mode does, the token endpoint returns no ID token, and the user information endpoint answers only
    /// POST, with a numeric ID and field names of its own.
    /// Under <c>/apple</c> it answers the way Sign in with Apple does: the authorization endpoint requires
    /// <c>response_mode=form_post</c> for the <c>name</c> and <c>email</c> scopes and returns with a page that posts the code,
    /// the state and the <c>user</c> parameter to the redirect URI, and the token endpoint requires the client secret and
    /// returns the user in an ID token from the issuer of Apple.
    /// <para>
    /// Under <c>/session</c> it issues the tokens of <see cref="FakeSessionApi"/>, which change with every refresh, and has an API that needs
    /// them.
    /// </para>
    /// <para>
    /// Every mode but Apple's has a device authorization endpoint, which <see cref="FakeDeviceAuthorizations"/> answers. Every
    /// mode but GitHub's has a revocation endpoint, which <see cref="FakeRefreshTokens"/> answers.
    /// </para>
    /// <para>
    /// For the browser tests, the authorization endpoint also answers <c>response_type=token</c> with an access token in the
    /// fragment, as Google does for a browser application, and keeps the client <see cref="FakeProviderValues.WaitingClientId"/>
    /// on a page that never redirects, so a test can close the popup while the user would still be signing in.
    /// </para>
    /// </remarks>
    internal sealed class FakeAuthorizationServer
    {
        private const string AccessToken = "fake-access-token";
        private const string InvalidGrant = "invalid_grant";
        private const string EmailField = "email";
        private const string ClientIdParameter = "client_id";
        private const string StateParameter = "state";
        private const string IssuerParameter = "iss";
        private const string RefreshTokenField = "refresh_token";
        private const string BearerAccessToken = "Bearer " + AccessToken;
        private const string DeviceCodePath = "/device/code";
        private const string AuthorizePath = "/authorize";
        private const string TokenPath = "/token";

        /// <summary>
        /// The CORS policy that the program registers for the origin of the browser application.
        /// </summary>
        public const string BrowserCorsPolicy = "BrowserApplication";

        /// <summary>
        /// The CORS policy that the program registers for the address that stands for another host.
        /// </summary>
        public const string OtherHostCorsPolicy = "OtherHost";

        private static readonly string[] s_responseTypes = ["code"];
        private static readonly string[] s_subjectTypes = ["public"];
        private static readonly string[] s_signingAlgorithms = ["RS256"];
        private static readonly string[] s_codeChallengeMethods = ["S256"];
        private static readonly string[] s_clientAuthenticationMethods = ["client_secret_post"];

        private readonly ConcurrentDictionary<string, FakeAuthorizationCode> _codes = new(StringComparer.Ordinal);
        private readonly FakeDeviceAuthorizations _devices;
        private readonly FakeRefreshTokens _refreshTokens = new(AccessToken);
        private readonly FakeSessionApi _sessions = new();
        private readonly string _origin;
        private readonly string _webClientId;
        private readonly string _webClientSecret;
        private readonly string _browserOrigin;

        public FakeAuthorizationServer(string origin, string webClientId, string webClientSecret, string browserOrigin)
        {
            _devices = new FakeDeviceAuthorizations(origin);
            _origin = origin;
            _webClientId = webClientId;
            _webClientSecret = webClientSecret;
            _browserOrigin = browserOrigin;
        }

        private string OidcIssuer => _origin + FakeProviderValues.OidcPath;

        public void Map(IEndpointRouteBuilder endpoints)
        {
            endpoints.MapGet(AuthorizePath, Authorize);
            endpoints.MapPost("/oauth/token", ExchangeAsync).RequireCors(BrowserCorsPolicy);
            endpoints.MapGet("/userinfo", GetUser).RequireCors(BrowserCorsPolicy);

            endpoints.MapGet(FakeProviderValues.DevicePagePath, _devices.Visit);
            endpoints.MapPost("/oauth/device/code", _devices.CreateAsync);
            endpoints.MapPost("/github/login/device/code", _devices.CreateAsync);
            endpoints.MapPost(FakeProviderValues.OidcPath + DeviceCodePath, _devices.CreateAsync);
            endpoints.MapPost(FakeProviderValues.OAuth2Path + DeviceCodePath, _devices.CreateAsync);

            endpoints.MapPost("/oauth/revoke", _refreshTokens.RevokeAsync).RequireCors(BrowserCorsPolicy);
            endpoints.MapPost(FakeProviderValues.OidcPath + "/revoke", _refreshTokens.RevokeAsync);
            endpoints.MapPost(FakeProviderValues.OAuth2Path + "/revoke", _refreshTokens.RevokeKnownAsync).RequireCors(BrowserCorsPolicy);
            endpoints.MapPost(FakeProviderValues.LineRevocationPath, _refreshTokens.RevokeLineAsync);
            endpoints.MapPost(
                FakeProviderValues.ApplePath + "/auth/revoke",
                (HttpRequest request) => _refreshTokens.RevokeAuthenticatedAsync(request, _webClientSecret));

            endpoints.MapGet("/github/login/oauth/authorize", Authorize);
            endpoints.MapPost("/github/login/oauth/access_token", ExchangeGitHubAsync);
            endpoints.MapGet("/github/user", GetGitHubUser);
            endpoints.MapGet("/github/user/emails", GetGitHubEmails);

            endpoints.MapGet(FakeProviderValues.OidcPath + "/.well-known/openid-configuration", GetDiscoveryDocument);
            endpoints.MapGet(FakeProviderValues.OidcPath + AuthorizePath, AuthorizeOidc);
            endpoints.MapPost(FakeProviderValues.OidcPath + TokenPath, ExchangeOidcAsync);

            endpoints.MapGet(FakeProviderValues.OAuth2Path + AuthorizePath, AuthorizeOAuth2);
            endpoints.MapPost(FakeProviderValues.OAuth2Path + TokenPath, ExchangeAsync).RequireCors(BrowserCorsPolicy);
            endpoints.MapPost(FakeProviderValues.OAuth2Path + "/account", GetOAuth2Account).RequireCors(BrowserCorsPolicy);

            endpoints.MapGet(FakeProviderValues.ApplePath + "/auth/authorize", AuthorizeApple);
            endpoints.MapPost(FakeProviderValues.ApplePath + "/auth/token", ExchangeAppleAsync);

            endpoints.MapPost(FakeProviderValues.SessionPath + DeviceCodePath, _devices.CreateAsync);
            endpoints.MapPost(FakeProviderValues.SessionPath + TokenPath, ExchangeSessionAsync).RequireCors(BrowserCorsPolicy);
            _sessions.Map(endpoints);
        }

        // Apple posts the result from its own page. The page here submits itself, so a browser completes the sign-in on its own.
        private IResult AuthorizeApple(HttpRequest request)
        {
            string clientId = request.Query[ClientIdParameter].ToString();
            string redirectUri = request.Query["redirect_uri"].ToString();
            string[] scopes = request.Query["scope"].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool formPost = request.Query["response_mode"] == "form_post";

            if (request.Query["response_type"] != "code" || redirectUri.Length == 0 || clientId != _webClientId)
                return Results.BadRequest("The authorization request is not valid.");
            if (!formPost && scopes.Any(scope => scope is "name" or EmailField))
                return Results.BadRequest("response_mode must be form_post when name or email scope is requested.");

            string code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
            _codes[code] = new FakeAuthorizationCode(clientId, redirectUri, request.Query["code_challenge"].FirstOrDefault());
            string user = JsonSerializer.Serialize(new { name = new { firstName = "Fake", lastName = "User" }, email = FakeProviderValues.Email });
            var fields = new Dictionary<string, string> { ["code"] = code, [StateParameter] = request.Query[StateParameter].ToString(), ["user"] = user };

            var html = new StringBuilder("<!doctype html><html><body onload=\"document.forms[0].submit()\">");
            html.Append("<form method=\"post\" action=\"").Append(WebUtility.HtmlEncode(redirectUri)).Append("\">");
            foreach (var field in fields)
            {
                html.Append("<input type=\"hidden\" name=\"").Append(field.Key).Append("\" value=\"")
                    .Append(WebUtility.HtmlEncode(field.Value)).Append("\">");
            }
            html.Append("</form></body></html>");
            return Results.Content(html.ToString(), "text/html");
        }

        // Apple requires the client secret for every token request, and checks PKCE only when the code has a challenge.
        private async Task<IResult> ExchangeAppleAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            if (form["client_secret"] != _webClientSecret)
                return TokenError("invalid_client");
            string clientId = form[ClientIdParameter].ToString();
            if (Redeem(form, refreshable: true) is { } error)
                return TokenError(error);

            var token = CreateToken();
            token["id_token"] = CreateIdToken(clientId, "https://appleid.apple.com", includeName: false);
            return Results.Json(token);
        }

        // The document lists no user information endpoint.
        private IResult GetDiscoveryDocument()
        {
            return Results.Json(new Dictionary<string, object>
            {
                ["issuer"] = OidcIssuer,
                ["authorization_endpoint"] = OidcIssuer + AuthorizePath,
                ["authorization_response_iss_parameter_supported"] = true,
                ["token_endpoint"] = OidcIssuer + TokenPath,
                ["device_authorization_endpoint"] = OidcIssuer + DeviceCodePath,
                ["revocation_endpoint"] = OidcIssuer + "/revoke",
                ["jwks_uri"] = OidcIssuer + "/jwks",
                ["response_types_supported"] = s_responseTypes,
                ["subject_types_supported"] = s_subjectTypes,
                ["id_token_signing_alg_values_supported"] = s_signingAlgorithms,
                ["code_challenge_methods_supported"] = s_codeChallengeMethods,
                ["token_endpoint_auth_methods_supported"] = s_clientAuthenticationMethods
            });
        }

        private async Task<IResult> ExchangeOidcAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            if (FakeDeviceAuthorizations.IsDeviceGrant(form))
                return _devices.Poll(request, form, CreateOidcToken, StatusCodes.Status400BadRequest);
            return Redeem(form, refreshable: true) is { } error ? TokenError(error) : CreateOidcToken(form[ClientIdParameter].ToString());
        }

        private IResult CreateOidcToken(string clientId)
        {
            var token = CreateToken();
            token["id_token"] = CreateIdToken(clientId, OidcIssuer, includeName: true);
            return Results.Json(token);
        }

        // The library reads an ID token from the token endpoint without verifying its signature, so the signature is a placeholder.
        // Apple's ID tokens carry no name.
        private static string CreateIdToken(string clientId, string issuer, bool includeName)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var claims = new Dictionary<string, object>
            {
                ["iss"] = issuer,
                ["aud"] = clientId,
                ["sub"] = FakeProviderValues.UserId,
                [EmailField] = FakeProviderValues.Email,
                ["iat"] = now,
                ["exp"] = now + 300
            };
            if (includeName)
                claims["name"] = FakeProviderValues.UserName;
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(claims);
            return WebEncoders.Base64UrlEncode("""{"alg":"RS256","typ":"JWT"}"""u8.ToArray()) + "." + WebEncoders.Base64UrlEncode(payload) + ".fake-signature";
        }

        private IResult Authorize(HttpRequest request)
        {
            return AuthorizeAs(request, issuer: null);
        }

        private IResult AuthorizeOidc(HttpRequest request)
        {
            return AuthorizeAs(request, OidcIssuer);
        }

        // Names the issuer in the redirect (RFC 9207), also in one with an error, unless it is null.
        private IResult AuthorizeAs(HttpRequest request, string? issuer)
        {
            string clientId = request.Query[ClientIdParameter].ToString();
            string redirectUri = request.Query["redirect_uri"].ToString();
            string state = request.Query[StateParameter].ToString();
            string? challenge = request.Query["code_challenge"].FirstOrDefault();
            string responseType = request.Query["response_type"].ToString();

            if (responseType is not ("code" or "token") || redirectUri.Length == 0 || !IsKnownClient(clientId))
                return Results.BadRequest("The authorization request is not valid.");
            if (challenge is not null && request.Query["code_challenge_method"] != "S256")
                return Results.BadRequest("Only the S256 code challenge method is supported.");

            if (clientId == FakeProviderValues.DeniedClientId)
            {
                return Results.Redirect(QueryHelpers.AddQueryString(redirectUri, new Dictionary<string, string?>
                {
                    ["error"] = "access_denied",
                    ["error_description"] = "The user declined.",
                    [StateParameter] = state,
                    [IssuerParameter] = issuer
                }));
            }

            if (clientId == FakeProviderValues.WaitingClientId)
                return Results.Content("<!doctype html><html><body><p>Waiting for the user.</p></body></html>", "text/html");

            if (responseType == "token")
            {
                // Only the browser application uses the implicit grant, so the token goes only to a page of its origin, and
                // the address is rebuilt on the configured origin rather than taken whole from the request.
                string browserPrefix = _browserOrigin + "/";
                if (!redirectUri.StartsWith(browserPrefix, StringComparison.Ordinal))
                    return Results.BadRequest("The implicit grant redirects only to the browser application.");
                var fragment = QueryString.Create(new Dictionary<string, string?>
                {
                    ["access_token"] = AccessToken,
                    ["token_type"] = "Bearer",
                    ["expires_in"] = "3600",
                    [StateParameter] = state
                });
                return Results.Redirect(browserPrefix + redirectUri[browserPrefix.Length..] + "#" + fragment.ToUriComponent().TrimStart('?'));
            }

            string code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(24));
            _codes[code] = new FakeAuthorizationCode(clientId, redirectUri, challenge);
            return Results.Redirect(QueryHelpers.AddQueryString(redirectUri, new Dictionary<string, string?>
            {
                ["code"] = code,
                [StateParameter] = state,
                [IssuerParameter] = issuer
            }));
        }

        private async Task<IResult> ExchangeAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            // Auth0 answers a pending sign-in with status 403.
            if (FakeDeviceAuthorizations.IsDeviceGrant(form))
                return _devices.Poll(request, form, _ => Results.Json(CreateToken()), StatusCodes.Status403Forbidden);
            return Redeem(form, refreshable: true) is { } error ? TokenError(error) : Results.Json(CreateToken());
        }

        private async Task<IResult> ExchangeSessionAsync(HttpRequest request)
        {
            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            if (FakeDeviceAuthorizations.IsDeviceGrant(form))
                return _devices.Poll(request, form, _ => _sessions.Issue(), StatusCodes.Status400BadRequest);
            if (form["grant_type"] == RefreshTokenField)
                return _sessions.Refresh(form[RefreshTokenField].ToString());
            return Redeem(form, refreshable: false) is { } error ? TokenError(error) : _sessions.Issue();
        }

        private async Task<IResult> ExchangeGitHubAsync(HttpRequest request)
        {
            if (!HasUserAgent(request))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var form = await request.ReadFormAsync(request.HttpContext.RequestAborted);
            if (FakeDeviceAuthorizations.IsDeviceGrant(form))
                return _devices.Poll(request, form, _ => Results.Json(CreateGitHubToken()), StatusCodes.Status200OK);
            // GitHub's OAuth Apps issue no refresh token, so a refresh grant fails like any unknown grant.
            var fields = Redeem(form, refreshable: false) is { } error
                ? new Dictionary<string, string?> { ["error"] = error, ["error_description"] = "The fake provider refused the request." }
                : CreateGitHubToken();

            // Status 200 in both cases, as GitHub answers.
            bool json = request.Headers.Accept.Any(value => value is not null && value.Contains("application/json", StringComparison.OrdinalIgnoreCase));
            return json
                ? Results.Json(fields)
                : Results.Text(QueryString.Create(fields).ToUriComponent().TrimStart('?'), "application/x-www-form-urlencoded");
        }

        private static Dictionary<string, string?> CreateGitHubToken()
        {
            return new Dictionary<string, string?> { ["access_token"] = AccessToken, ["token_type"] = "bearer", ["scope"] = "read:user,user:email" };
        }

        // Returns the error code of the token request, or null when it succeeds.
        private string? Redeem(IFormCollection form, bool refreshable)
        {
            string grantType = form["grant_type"].ToString();

            if (grantType == RefreshTokenField && refreshable)
                return _refreshTokens.IsValid(form[RefreshTokenField].ToString()) ? null : InvalidGrant;
            // GitHub does not require grant_type for the code exchange.
            if (grantType != "authorization_code" && (refreshable || grantType.Length > 0))
                return "unsupported_grant_type";

            // A code is used once, whatever the outcome, as RFC 6749 requires.
            if (!_codes.TryRemove(form["code"].ToString(), out var issued))
                return InvalidGrant;
            if (form[ClientIdParameter] != issued.ClientId || form["redirect_uri"] != issued.RedirectUri)
                return InvalidGrant;

            return AuthenticateCodeExchange(form, issued);
        }

        // A code issued with a challenge is redeemed with its verifier; any other code needs the web client's secret.
        private string? AuthenticateCodeExchange(IFormCollection form, FakeAuthorizationCode issued)
        {
            if (issued.CodeChallenge is { } challenge)
            {
                string verifier = form["code_verifier"].ToString();
                string expected = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
                return verifier.Length == 0 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(challenge))
                    ? InvalidGrant
                    : null;
            }

            return issued.ClientId != _webClientId || form["client_secret"] != _webClientSecret ? "invalid_client" : null;
        }

        private static IResult GetUser(HttpRequest request)
        {
            if (request.Headers.Authorization != BearerAccessToken)
                return Results.Unauthorized();

            return Results.Json(new Dictionary<string, string>
            {
                ["sub"] = FakeProviderValues.UserId,
                ["name"] = FakeProviderValues.UserName,
                [EmailField] = FakeProviderValues.Email
            });
        }

        private IResult AuthorizeOAuth2(HttpRequest request)
        {
            return request.Query.ContainsKey("scope")
                ? Results.BadRequest("The scopes are set on the client, so the request cannot have a scope parameter.")
                : AuthorizeAs(request, _origin + FakeProviderValues.OAuth2Path);
        }

        private static IResult GetOAuth2Account(HttpRequest request)
        {
            if (request.Headers.Authorization != BearerAccessToken)
                return Results.Unauthorized();

            return Results.Json(new Dictionary<string, object>
            {
                ["account_id"] = FakeProviderValues.OAuth2AccountId,
                ["display_name"] = FakeProviderValues.UserName,
                ["contact"] = new Dictionary<string, string> { ["address"] = FakeProviderValues.Email }
            });
        }

        private static IResult GetGitHubUser(HttpRequest request)
        {
            if (!HasUserAgent(request))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (request.Headers.Authorization != BearerAccessToken)
                return Results.Unauthorized();

            // A user who keeps the email address private has none here.
            return Results.Json(new Dictionary<string, object?>
            {
                ["id"] = FakeProviderValues.GitHubUserId,
                ["login"] = FakeProviderValues.GitHubLogin,
                ["name"] = FakeProviderValues.UserName,
                [EmailField] = null
            });
        }

        private static IResult GetGitHubEmails(HttpRequest request)
        {
            if (!HasUserAgent(request))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (request.Headers.Authorization != BearerAccessToken)
                return Results.Unauthorized();

            // The primary address is not the first, and an unverified address comes before it, so a client has to look at both flags.
            return Results.Json(new[]
            {
                new Dictionary<string, object?> { [EmailField] = "unverified@example.com", ["primary"] = false, ["verified"] = false, ["visibility"] = null },
                new Dictionary<string, object?> { [EmailField] = "secondary@example.com", ["primary"] = false, ["verified"] = true, ["visibility"] = null },
                new Dictionary<string, object?> { [EmailField] = FakeProviderValues.Email, ["primary"] = true, ["verified"] = true, ["visibility"] = "private" }
            });
        }

        private static bool HasUserAgent(HttpRequest request)
        {
            return !string.IsNullOrWhiteSpace(request.Headers.UserAgent);
        }

        private bool IsKnownClient(string clientId)
        {
            return clientId == FakeProviderValues.ClientId || clientId == FakeProviderValues.DeniedClientId
                || clientId == FakeProviderValues.WaitingClientId || clientId == _webClientId;
        }

        private Dictionary<string, object> CreateToken()
        {
            return new Dictionary<string, object>
            {
                ["access_token"] = AccessToken,
                ["token_type"] = "Bearer",
                ["expires_in"] = 3600,
                [RefreshTokenField] = _refreshTokens.Issue()
            };
        }

        private static IResult TokenError(string error)
        {
            return Results.Json(new Dictionary<string, string> { ["error"] = error }, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
