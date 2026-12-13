namespace Polhem.OAuth2.BrowserTests;

/// <summary>
/// Where the test application and the fake provider run, from the environment that run-browser-tests.sh sets.
/// </summary>
internal static class BrowserTestEnvironment
{
    public static Uri? AppUrl { get; } = Read("BROWSER_TEST_APP_URL");

    public static Uri? ProviderUrl { get; } = Read("FAKE_PROVIDER_URL");

    /// <summary>
    /// Gets the address of the test page, which names the fake provider in its query.
    /// </summary>
    public static string PageUrl => new Uri(AppUrl!, "?provider=" + Uri.EscapeDataString(ProviderUrl!.GetLeftPart(UriPartial.Authority))).AbsoluteUri;

    private static Uri? Read(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : new Uri(value);
    }
}
