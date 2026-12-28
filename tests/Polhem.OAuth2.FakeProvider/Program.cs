using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Polhem.OAuth2;
using Polhem.OAuth2.AspNetCore;
using Polhem.OAuth2.FakeProvider;

// Usage: dotnet run -- --port 7443 --ca-certificate <path> [--browser-app <folder> --browser-port 7444]
// The CA certificate is written once the server listens, so a script can wait for the file before it starts the tests.
// With --browser-app the server also serves that folder, the published wwwroot of a WebAssembly application, on the browser
// port. The application then runs on an origin of its own, so its requests to the provider are cross-origin, as they are to
// a real provider.
const string WebClientId = "fake-web";
const string WebClientSecret = "fake-web-secret";
const string CallbackPath = "/auth/callback";

var builder = WebApplication.CreateBuilder(args);
int port = builder.Configuration.GetValue("port", 7443);
string caCertificatePath = builder.Configuration["ca-certificate"]
    ?? throw new InvalidOperationException("Pass --ca-certificate with the path where the CA certificate is written.");
string origin = $"https://localhost:{port}";
string? browserAppFolder = builder.Configuration["browser-app"];
int browserPort = builder.Configuration.GetValue("browser-port", 7444);
string browserOrigin = $"https://localhost:{browserPort}";

using var certificates = TestCertificateAuthority.Create();
using var httpClient = certificates.CreateHttpClient();

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.ListenLocalhost(port, listen => listen.UseHttps(certificates.ServerCertificate));
    if (browserAppFolder is not null)
        kestrel.ListenLocalhost(browserPort, listen => listen.UseHttps(certificates.ServerCertificate));
});

// A provider that accepts a public client in the browser allows cross-origin requests to its token and user information
// endpoints. FakeAuthorizationServer applies the policy to those endpoints only.
builder.Services.AddCors(cors =>
{
    cors.AddPolicy(FakeAuthorizationServer.BrowserCorsPolicy, policy => policy
        .WithOrigins(browserOrigin)
        .WithMethods(HttpMethods.Get, HttpMethods.Post)
        .WithHeaders("Authorization", "Content-Type"));
    // After a redirect from one other origin to the next, a browser sends the origin `null` instead of the one of the page.
    cors.AddPolicy(FakeAuthorizationServer.OtherHostCorsPolicy, policy => policy
        .WithOrigins(browserOrigin, "null")
        .WithMethods(HttpMethods.Get)
        .WithHeaders("Authorization"));
});

// The relay signs in to this process as its web client, the way a back end signs in to Auth0.
builder.Services.AddOAuth2Client(FakeProviderValues.RelayClientName, new Auth0OAuth2Options
{
    Domain = $"localhost:{port}",
    ClientId = WebClientId,
    ClientSecret = WebClientSecret,
    RedirectUri = origin + CallbackPath
}, httpClient);
// The Sign in with Apple mode keeps the issuer of Apple's ID tokens and only moves the endpoints to this process.
builder.Services.AddOAuth2Client(FakeProviderValues.AppleRelayClientName, new AppleOAuth2Options
{
    ClientId = WebClientId,
    ClientSecret = WebClientSecret,
    RedirectUri = origin + CallbackPath,
    AuthorizationEndpoint = origin + FakeProviderValues.ApplePath + "/auth/authorize",
    TokenEndpoint = origin + FakeProviderValues.ApplePath + "/auth/token"
}, httpClient);
// An application signs in to GitHub only through the relay, because GitHub needs the client secret for every code exchange.
// The fake provider accepts the PKCE verifier of the relay instead, so this path does not test that requirement.
builder.Services.AddOAuth2Client(FakeProviderValues.GitHubRelayClientName, new GitHubOAuth2Options
{
    ClientId = WebClientId,
    ClientSecret = WebClientSecret,
    RedirectUri = origin + CallbackPath,
    AuthorizationEndpoint = origin + "/github/login/oauth/authorize",
    TokenEndpoint = origin + "/github/login/oauth/access_token",
    UserInfoEndpoint = origin + "/github/user"
}, httpClient);
// The OpenID Connect mode has no user information endpoint, so the relay reads the user from the ID token. The endpoints are
// set by hand, because the discovery document cannot be read before this process listens.
builder.Services.AddOAuth2Client(FakeProviderValues.OidcRelayClientName, new OidcOAuth2Options
{
    ProviderName = "Fake OpenID Connect",
    ClientId = WebClientId,
    ClientSecret = WebClientSecret,
    RedirectUri = origin + CallbackPath,
    AuthorizationEndpoint = origin + "/authorize",
    TokenEndpoint = origin + FakeProviderValues.OidcPath + "/token",
    Issuer = origin + FakeProviderValues.OidcPath,
    ClientAuthentication = ClientAuthenticationMethod.ClientSecretPost
}, httpClient);
var oauth2 = FakeOAuth2Options.Create(origin, WebClientId, origin + CallbackPath);
oauth2.ClientSecret = WebClientSecret;
builder.Services.AddOAuth2Client(FakeProviderValues.OAuth2RelayClientName, oauth2, httpClient);
builder.Services.AddOAuth2AppRelay(options =>
{
    options.AppRedirectUris.Add(FakeProviderValues.RelayRedirectUri);
    options.AppRedirectUris.Add(FakeProviderValues.DesktopRelayRedirectUri);
});

var app = builder.Build();

if (browserAppFolder is not null)
    ServeBrowserApplication(app, Path.GetFullPath(browserAppFolder), browserPort);

// Each request is written to the log, so a failed end-to-end test shows how far the browser got.
app.Use(async (context, next) =>
{
    await next(context);
    if (app.Logger.IsEnabled(LogLevel.Information))
        app.Logger.LogInformation("{Method} {Path} -> {StatusCode}", context.Request.Method, context.Request.Path, context.Response.StatusCode);
});

app.UseCors();

new FakeAuthorizationServer(origin, WebClientId, WebClientSecret, browserOrigin).Map(app);

app.MapGet("/auth/app/{clientName}", (HttpContext context, OAuth2Manager manager, string clientName) =>
{
    return manager.TryRedirectToAppAuthorization(context, clientName, context.Request.Query["redirect_uri"], context.Request.Query["code_challenge"])
        ? Results.Empty
        : Results.BadRequest("The client, the redirect URI or the code challenge is not valid.");
});

// GET for the providers that redirect back, and POST for the Sign in with Apple mode, which returns with a form POST.
app.MapMethods(CallbackPath, [HttpMethods.Get, HttpMethods.Post], async (HttpContext context, OAuth2Manager manager) =>
{
    var result = await manager.CompleteAuthorizationAsync(context, context.RequestAborted);
    return await manager.RedirectToAppAsync(context, result, context.RequestAborted)
        ? Results.Empty
        : Results.BadRequest("The sign-in was not started by an application.");
});

app.MapPost("/auth/app/redeem", async (HttpContext context, OAuth2Manager manager) =>
{
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var user = await manager.RedeemAppCodeAsync(form["client"].ToString(), form["code"].ToString(), form["code_verifier"].ToString(), context.RequestAborted);
    return user is null
        ? Results.BadRequest("The code is not valid.")
        : Results.Json(new { userId = user.UserId, userName = user.UserName, email = user.Email });
});

app.Lifetime.ApplicationStarted.Register(() =>
{
    certificates.WriteAuthorityPem(caCertificatePath);
    Console.WriteLine($"The fake provider listens on {origin}. The CA certificate is at {Path.GetFullPath(caCertificatePath)}.");
});

await app.RunAsync();

// The browser port serves only the application, so nothing of the provider is same-origin with it.
static void ServeBrowserApplication(WebApplication app, string folder, int browserPort)
{
    var files = new PhysicalFileProvider(folder);
    // The runtime loads files that the default map does not know, such as the ICU data in .dat files.
    var contentTypes = new FileExtensionContentTypeProvider();
    contentTypes.Mappings[".dat"] = "application/octet-stream";
    contentTypes.Mappings[".blat"] = "application/octet-stream";
    app.MapWhen(context => context.Connection.LocalPort == browserPort, branch =>
    {
        branch.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        branch.UseStaticFiles(new StaticFileOptions { FileProvider = files, ContentTypeProvider = contentTypes });
        branch.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        });
    });
}
