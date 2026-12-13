using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using OAuthSamples;
using Polhem.OAuth2;
using Polhem.OAuth2.Wasm;

namespace OAuthBrowser;

/// <summary>
/// Offers one button for each provider with a <c>Browser</c> section in <c>OAuthConfig.json</c>, and shows the result.
/// </summary>
public sealed class MainView : UserControl
{
    private readonly TextBlock _output = new() { TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("monospace") };

    public MainView()
    {
        var panel = new StackPanel { Margin = new Avalonia.Thickness(24), Spacing = 12, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(new TextBlock { Text = "Polhem.OAuth2 in the browser", FontSize = 22 });

        IReadOnlyList<OAuthClientEntry> clients = LoadClients();
        if (clients.Count == 0)
        {
            _output.Text = "OAuthConfig.json has no Browser client. Fill in a Browser section and build again.";
        }

        foreach (OAuthClientEntry entry in clients)
        {
            // Google's Web application client refuses a code exchange without the client secret, so the browser gets
            // an access token through the implicit grant and does not sign the user in (ADR-012).
            bool implicitGrant = entry.ProviderName == "Google";
            var button = new Button { Content = implicitGrant ? $"Authorize {entry.ProviderName}" : $"Sign in with {entry.ProviderName}" };
            button.Click += async (_, _) => await RunAsync(entry, implicitGrant);
            panel.Children.Add(button);
        }

        panel.Children.Add(_output);
        Content = new ScrollViewer { Content = panel };
    }

    private static IReadOnlyList<OAuthClientEntry> LoadClients()
    {
        using Stream stream = typeof(MainView).Assembly.GetManifestResourceStream("OAuthApp.json")
            ?? throw new InvalidOperationException("The build embeds OAuthApp.json in the assembly.");
        using var reader = new StreamReader(stream);
        return OAuthConfig.Parse(reader.ReadToEnd(), "OAuthApp.json").GetClients(OAuthClientType.Browser);
    }

    // IMPORTANT: The browser lets a page open a popup only while it handles the user's click. AuthorizeImplicitAsync and
    // SignInAsync open it before their first await, so nothing may be awaited before calling them.
    private async Task RunAsync(OAuthClientEntry entry, bool implicitGrant)
    {
        var client = new AppOAuth2Client(entry.Options, BrowserPopup.AuthenticateAsync);
        _output.Text = "Waiting for the sign-in window...";

        if (implicitGrant)
        {
            TokenAuthorizationResult result = await client.AuthorizeImplicitAsync();
            _output.Text = result.IsSuccess
                ? $"Access token for {result.Token.Scope}, valid for {result.Token.ExpiresIn}. Authorize again when it expires."
                : Describe(result.Exception);
            return;
        }

        AuthorizationResult signIn = await client.SignInAsync();
        if (!signIn.IsSuccess)
        {
            _output.Text = Describe(signIn.Exception);
            return;
        }

        string refreshToken = signIn.Token.RefreshToken is null ? "none" : "issued";
        _output.Text = $"{signIn.UserInfo.UserName} <{signIn.UserInfo.Email}>, user ID {signIn.UserInfo.UserId}. Refresh token: {refreshToken}.";
    }

    private static string Describe(Exception exception)
    {
        return exception switch
        {
            PopupBlockedException => "The browser blocked the sign-in window. Allow popups for this site and try again.",
            OperationCanceledException => "The sign-in window was closed.",
            _ => $"The sign-in failed: {exception.Message}"
        };
    }
}
