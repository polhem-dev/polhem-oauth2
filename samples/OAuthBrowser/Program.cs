using Avalonia;
using Avalonia.Browser;
using OAuthBrowser;

await AppBuilder.Configure<App>()
    .WithInterFont()
    .StartBrowserAppAsync("out");
