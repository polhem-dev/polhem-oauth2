using System.Collections.Concurrent;
using Microsoft.Playwright;

namespace Polhem.OAuth2.BrowserTests;

/// <summary>
/// Starts Playwright once for the test class and launches each browser engine on first use.
/// </summary>
public sealed class BrowserFixture : IAsyncLifetime
{
    private readonly ConcurrentDictionary<string, Lazy<Task<IBrowser>>> _browsers = new(StringComparer.Ordinal);
    private IPlaywright? _playwright;

    public async Task InitializeAsync()
    {
        if (BrowserTestEnvironment.AppUrl is null)
            return;

        // Installs the browsers that this version of Playwright drives, and does nothing when they are present. On Linux the
        // system libraries they need are installed separately, as the browser-tests job of build-ci.yml does.
        int exitCode = Microsoft.Playwright.Program.Main(["install", "chromium", "firefox", "webkit"]);
        if (exitCode != 0)
            throw new InvalidOperationException($"Installing the Playwright browsers failed with exit code {exitCode}.");
        _playwright = await Playwright.CreateAsync();
    }

    public Task<IBrowser> GetBrowserAsync(string engine)
    {
        return _browsers.GetOrAdd(engine, name => new Lazy<Task<IBrowser>>(() => LaunchAsync(name))).Value;
    }

    public async Task DisposeAsync()
    {
        foreach (var browser in _browsers.Values.Where(browser => browser.IsValueCreated))
            await (await browser.Value).CloseAsync();
        _playwright?.Dispose();
    }

    private Task<IBrowser> LaunchAsync(string engine)
    {
        var playwright = _playwright ?? throw new InvalidOperationException("Playwright is not started.");
        return engine switch
        {
            // The full Chromium in its new headless mode, which behaves as Chrome does, rather than the default headless shell.
            "chromium" => playwright.Chromium.LaunchAsync(new() { Channel = "chromium" }),
            "firefox" => playwright.Firefox.LaunchAsync(),
            "webkit" => playwright.Webkit.LaunchAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown browser engine.")
        };
    }
}
