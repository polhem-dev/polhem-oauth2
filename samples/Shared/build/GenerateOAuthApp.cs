// Run by the build of the MAUI and browser samples as a file-based program:
//   dotnet run GenerateOAuthApp.cs -- <config> <output directory> <client types> [<default scheme>]
//
// OAuthConfig.json holds the client secrets of the desktop and web clients, so it is never packaged as a whole. This program
// copies an allowlist of fields of the named client types, a comma-separated list such as iOS,Android,Desktop,Web, into
// OAuthApp.json, which the application carries. No ClientSecret is ever written. With a default scheme, as for the MAUI
// sample, it also copies the relay settings and derives the callback schemes each platform must register from the redirect
// URIs.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

string configFile = args[0];
string outputDirectory = args[1];
string[] clientTypes = args[2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
string? defaultScheme = args.Length > 3 ? args[3] : null;

var clientFields = new[] { "ClientId", "RedirectUri", "Scopes", "UsePkce" };
var sharedFields = new[] { "Domain", "Tenant", "AuthorizationServerId" };
var appleSchemes = new SortedSet<string>(StringComparer.Ordinal);
var androidSchemes = new SortedSet<string>(StringComparer.Ordinal);
if (defaultScheme is not null)
{
    appleSchemes.Add(defaultScheme);
    androidSchemes.Add(defaultScheme);
}
var providersOut = new JsonObject();
JsonObject? relayOut = null;

if (File.Exists(configFile))
{
    var root = JsonNode.Parse(File.ReadAllText(configFile)) as JsonObject;
    var providers = root?["Providers"] as JsonObject;
    if (providers != null)
    {
        foreach (var provider in providers)
        {
            var section = provider.Value as JsonObject;
            if (section == null)
                continue;
            var providerOut = new JsonObject();
            foreach (var field in section)
            {
                if (sharedFields.Contains(field.Key, StringComparer.OrdinalIgnoreCase))
                {
                    providerOut[field.Key] = field.Value?.DeepClone();
                    continue;
                }
                var client = field.Value as JsonObject;
                string clientType = field.Key;
                if (client == null || !clientTypes.Contains(clientType, StringComparer.OrdinalIgnoreCase))
                    continue;
                string? clientId = client["ClientId"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(clientId))
                    continue;
                var clientOut = new JsonObject();
                // A web client only tells the application that the back end can relay this provider.
                string[] allowed = clientType.Equals("Web", StringComparison.OrdinalIgnoreCase) ? new[] { "ClientId" } : clientFields;
                foreach (var value in client)
                {
                    if (allowed.Contains(value.Key, StringComparer.OrdinalIgnoreCase))
                        clientOut[value.Key] = value.Value?.DeepClone();
                }
                providerOut[clientType] = clientOut;
                if (Uri.TryCreate(client["RedirectUri"]?.GetValue<string>(), UriKind.Absolute, out var redirect) && redirect.Scheme != "https")
                {
                    if (clientType.Equals("iOS", StringComparison.OrdinalIgnoreCase))
                        appleSchemes.Add(redirect.Scheme);
                    else if (clientType.Equals("Android", StringComparison.OrdinalIgnoreCase))
                        androidSchemes.Add(redirect.Scheme);
                }
            }
            if (providerOut.Any(field => !sharedFields.Contains(field.Key, StringComparer.OrdinalIgnoreCase)))
                providersOut[provider.Key] = providerOut;
        }
    }

    var relay = defaultScheme is null ? null : root?["AppRelay"] as JsonObject;
    if (relay != null)
    {
        relayOut = new JsonObject
        {
            ["BackendUrl"] = relay["BackendUrl"]?.DeepClone(),
            ["RedirectUri"] = relay["RedirectUri"]?.DeepClone(),
            // The Windows platform signs in through the relay with this loopback URI (ADR-006).
            ["DesktopRedirectUri"] = relay["DesktopRedirectUri"]?.DeepClone()
        };
        if (Uri.TryCreate(relay["RedirectUri"]?.GetValue<string>(), UriKind.Absolute, out var relayRedirect))
        {
            appleSchemes.Add(relayRedirect.Scheme);
            androidSchemes.Add(relayRedirect.Scheme);
        }
    }
}
else
{
    Console.WriteLine("OAuthConfig.json : warning OAUTHAPP1: " + "OAuthConfig.json was not found, so the application carries no OAuth2 settings. Copy OAuthConfig.example.json in the repository root to OAuthConfig.json and fill it in.");
}

Directory.CreateDirectory(outputDirectory);
var output = new JsonObject { ["Providers"] = providersOut };
if (relayOut != null)
    output["AppRelay"] = relayOut;

// The allowlists above keep secrets out. This check fails the build if a later change to them lets one through.
if (FindSecret(output) is { } secretPath)
{
    Console.WriteLine($"OAuthConfig.json : error OAUTHAPP2: {secretPath} would be packaged into the application. An application cannot keep a secret.");
    return 1;
}
WriteIfChanged(Path.Combine(outputDirectory, "OAuthApp.json"), output.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

// Only an application with a callback scheme, the MAUI sample, registers the schemes.
if (defaultScheme is null)
    return 0;

var activity = new StringBuilder();
activity.AppendLine("// <auto-generated> by OAuthApp.targets from the redirect URIs in OAuthConfig.json. </auto-generated>");
activity.AppendLine("#if ANDROID");
activity.AppendLine("namespace OAuthMaui;");
activity.AppendLine();
activity.AppendLine("[Android.App.Activity(NoHistory = true, LaunchMode = Android.Content.PM.LaunchMode.SingleTop, Exported = true)]");
activity.AppendLine("[Android.App.IntentFilter(new[] { Android.Content.Intent.ActionView },");
activity.AppendLine("    Categories = new[] { Android.Content.Intent.CategoryDefault, Android.Content.Intent.CategoryBrowsable },");
activity.AppendLine("    DataSchemes = new[] { " + string.Join(", ", androidSchemes.Select(scheme => "\"" + scheme + "\"")) + " })]");
activity.AppendLine("public class OAuthCallbackActivity : Microsoft.Maui.Authentication.WebAuthenticatorCallbackActivity");
activity.AppendLine("{");
activity.AppendLine("}");
activity.AppendLine("#endif");
WriteIfChanged(Path.Combine(outputDirectory, "OAuthCallbackActivity.g.cs"), activity.ToString());

var plist = new StringBuilder();
plist.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
plist.AppendLine("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">");
plist.AppendLine("<plist version=\"1.0\"><dict><key>CFBundleURLTypes</key><array><dict>");
plist.AppendLine("<key>CFBundleURLName</key><string>OAuth2 callbacks</string><key>CFBundleURLSchemes</key><array>");
foreach (string scheme in appleSchemes)
    plist.AppendLine("<string>" + System.Security.SecurityElement.Escape(scheme) + "</string>");
plist.AppendLine("</array></dict></array></dict></plist>");
WriteIfChanged(Path.Combine(outputDirectory, "OAuthUrlTypes.plist"), plist.ToString());

return 0;

static string? FindSecret(JsonNode? node, string path = "")
{
    if (node is not JsonObject obj)
        return null;
    foreach (var field in obj)
    {
        string fieldPath = path.Length == 0 ? field.Key : path + "." + field.Key;
        if (field.Key.Contains("Secret", StringComparison.OrdinalIgnoreCase) || field.Key.Contains("PrivateKey", StringComparison.OrdinalIgnoreCase))
            return fieldPath;
        if (FindSecret(field.Value, fieldPath) is { } found)
            return found;
    }
    return null;
}

void WriteIfChanged(string path, string content)
{
    if (!File.Exists(path) || File.ReadAllText(path) != content)
        File.WriteAllText(path, content);
}
      
