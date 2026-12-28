using System.Text.Json.Serialization;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The JSON that a <see cref="TokenSession"/> hands to its <see cref="ITokenStore"/>. <see cref="StoredToken"/> reads and writes it.
    /// </summary>
    internal sealed class StoredTokenContent
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("sign_in_id")]
        public string? SignInId { get; set; }

        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("token_type")]
        public string? TokenType { get; set; }

        [JsonPropertyName("obtained_at")]
        public DateTimeOffset ObtainedAt { get; set; }

        [JsonPropertyName("expires_at")]
        public DateTimeOffset? ExpiresAt { get; set; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("scope")]
        public string? Scope { get; set; }
    }
}
