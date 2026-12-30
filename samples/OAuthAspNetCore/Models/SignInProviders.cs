namespace OAuthAspNetCore.Models
{
    /// <summary>
    /// The names of the registered clients, which the home page lists.
    /// </summary>
    public sealed record SignInProviders(IReadOnlyList<string> Names);
}
