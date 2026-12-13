namespace Polhem.OAuth2.BrowserTests;

/// <summary>
/// A theory that runs in a browser against the test application and the fake provider. It is skipped when the environment
/// does not name them, so a plain <c>dotnet test</c> passes without a browser.
/// </summary>
public sealed class BrowserTheoryAttribute : TheoryAttribute
{
    public BrowserTheoryAttribute()
    {
        if (BrowserTestEnvironment.AppUrl is null || BrowserTestEnvironment.ProviderUrl is null)
            Skip = "BROWSER_TEST_APP_URL and FAKE_PROVIDER_URL are not set; run tests/Polhem.OAuth2.BrowserTests/run-browser-tests.sh.";
    }
}
