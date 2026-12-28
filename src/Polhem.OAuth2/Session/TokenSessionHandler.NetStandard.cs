namespace Polhem.OAuth2
{
    public sealed partial class TokenSessionHandler
    {
        // The types that .NET adds are not part of netstandard2.0.
        private static partial bool IsRepeatablePlatformContent(HttpContent content)
        {
            return false;
        }
    }
}
