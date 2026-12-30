using Microsoft.AspNetCore.Authentication.Cookies;
using OAuthAspNetCore.Models;
using OAuthSamples;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// The cookie that keeps the user signed in to this application after the provider returned them. A page with [Authorize]
// sends a user without it to the home page, which lists the providers.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    });

// Register every provider the shared settings file configures for a web client, under the name AuthController uses.
var oauthConfig = OAuthConfig.Load();
var webClients = oauthConfig.GetClients(OAuthClientType.Web);
builder.Services.AddSingleton(new SignInProviders(webClients.Select(client => client.ProviderName).ToList()));
foreach (var client in webClients)
    builder.Services.AddOAuth2Client(client.ProviderName, client.Options);

// The OAuthMaui and OAuthConsole samples sign in through these web clients as well, when the settings file has an AppRelay
// section (ADR-006).
if (oauthConfig.AppRelay is { } relay)
{
    builder.Services.AddOAuth2AppRelay(options =>
    {
        options.AppRedirectUris.Add(relay.RedirectUri);
        if (relay.DesktopRedirectUri is { } desktopRedirectUri)
            options.AppRedirectUris.Add(desktopRedirectUri);
    });
}

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

await app.RunAsync();
