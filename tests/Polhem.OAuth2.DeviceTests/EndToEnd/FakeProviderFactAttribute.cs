namespace Polhem.OAuth2.DeviceTests.EndToEnd;

/// <summary>
/// A fact that signs in to the fake provider without a browser, on every platform. It is skipped when the build has no fake
/// provider.
/// </summary>
public sealed class FakeProviderFactAttribute : FactAttribute
{
    public FakeProviderFactAttribute()
    {
        if (FakeProvider.Origin is null)
            Skip = "No fake provider was passed to the build.";
    }
}
