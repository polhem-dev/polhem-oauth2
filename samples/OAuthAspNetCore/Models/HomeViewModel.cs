namespace OAuthAspNetCore.Models
{
    public class HomeViewModel
    {
        public required IReadOnlyList<string> Providers { get; init; }

        public bool IsSignInRequired { get; init; }

        public bool HasSignInFailed { get; init; }
    }
}
