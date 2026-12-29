using System.Text.Json;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The tokens that a <see cref="TokenSession"/> holds, with the time they expire. It does not override <c>ToString</c>, so that the
    /// tokens do not reach a log.
    /// </summary>
    internal sealed class StoredToken
    {
        // A version that this build does not know is left alone, so that an application that is downgraded for a while does not destroy
        // the tokens of the newer one. Raise it only for a change that an older build would misread; it ignores unknown fields.
        private const int CurrentVersion = 1;

        private StoredToken(StoredTokenContent content)
        {
            SignInId = content.SignInId!;
            AccessToken = content.AccessToken!;
            TokenType = content.TokenType;
            ObtainedAt = content.ObtainedAt;
            ExpiresAt = content.ExpiresAt;
            RefreshToken = string.IsNullOrEmpty(content.RefreshToken) ? null : content.RefreshToken;
            Scope = content.Scope;
        }

        /// <summary>
        /// Gets the random identifier of the sign-in that the tokens come from. Refreshed tokens keep it, so it tells new tokens of the same
        /// user from those of a new sign-in, which can be another user.
        /// </summary>
        public string SignInId { get; }

        public string AccessToken { get; }

        public string? TokenType { get; }

        public DateTimeOffset ObtainedAt { get; }

        /// <summary>
        /// Gets when the access token expires, or null when the provider did not say. The session then uses it until an API refuses it.
        /// </summary>
        public DateTimeOffset? ExpiresAt { get; }

        public string? RefreshToken { get; }

        public string? Scope { get; }

        /// <summary>
        /// Creates the tokens from a response of the provider.
        /// </summary>
        /// <param name="response">The response.</param>
        /// <param name="obtainedAt">When the tokens were obtained.</param>
        /// <param name="previous">
        /// The tokens that were refreshed, or null for a sign-in. Its refresh token and scope stay valid when the response has none.
        /// </param>
        /// <returns>The tokens.</returns>
        public static StoredToken FromResponse(TokenResponse response, DateTimeOffset obtainedAt, StoredToken? previous)
        {
            return new StoredToken(new StoredTokenContent
            {
                SignInId = previous?.SignInId ?? Guid.NewGuid().ToString("N"),
                AccessToken = response.AccessToken,
                TokenType = response.TokenType,
                ObtainedAt = obtainedAt,
                ExpiresAt = response.ExpiresIn is { } lifetime ? Add(obtainedAt, lifetime) : null,
                RefreshToken = string.IsNullOrEmpty(response.RefreshToken) ? previous?.RefreshToken : response.RefreshToken,
                Scope = response.Scope ?? previous?.Scope
            });
        }

        /// <summary>
        /// Reads the text of a store.
        /// </summary>
        /// <param name="text">The text, or null.</param>
        /// <param name="kind">What the text is.</param>
        /// <returns>The tokens, or null when the text has none that this version can read.</returns>
        public static StoredToken? Deserialize(string? text, out StoredTextKind kind)
        {
            kind = StoredTextKind.None;
            if (text is null || text.Length == 0)
                return null;

            StoredTokenContent? content = null;
            int? version;
            try
            {
                content = JsonSerializer.Deserialize(text, StoredTokenJsonContext.Default.StoredTokenContent);
                version = content?.Version;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                // `ArgumentException` is the answer to text that is not valid UTF-16. A later version can change the type of a field.
                version = ReadVersion(text);
            }
            if (version > CurrentVersion)
            {
                kind = StoredTextKind.LaterVersion;
                return null;
            }
            if (content is { Version: CurrentVersion, SignInId.Length: > 0, AccessToken.Length: > 0 })
            {
                kind = StoredTextKind.Tokens;
                return new StoredToken(content);
            }
            kind = StoredTextKind.Damaged;
            return null;
        }

        private static int? ReadVersion(string text)
        {
            try
            {
                using var document = JsonDocument.Parse(text);
                return document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("version", out var version)
                    && version.ValueKind == JsonValueKind.Number
                    && version.TryGetInt32(out int number) ? number : null;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Writes the tokens as the text for a store.
        /// </summary>
        /// <returns>The text.</returns>
        public string Serialize()
        {
            var content = new StoredTokenContent
            {
                Version = CurrentVersion,
                SignInId = SignInId,
                AccessToken = AccessToken,
                TokenType = TokenType,
                ObtainedAt = ObtainedAt,
                ExpiresAt = ExpiresAt,
                RefreshToken = RefreshToken,
                Scope = Scope
            };
            return JsonSerializer.Serialize(content, StoredTokenJsonContext.Default.StoredTokenContent);
        }

        /// <summary>
        /// Gets a value indicating whether the access token has expired.
        /// </summary>
        /// <param name="now">The current time.</param>
        public bool IsExpired(DateTimeOffset now)
        {
            return ExpiresAt is { } expiresAt && now >= expiresAt;
        }

        /// <summary>
        /// Gets a value indicating whether it is time to refresh the access token.
        /// </summary>
        /// <param name="now">The current time.</param>
        /// <param name="margin">How long before the expiration to refresh. At most half the lifetime of the token is used.</param>
        public bool NeedsRefresh(DateTimeOffset now, TimeSpan margin)
        {
            if (ExpiresAt is not { } expiresAt)
                return false;
            var halfLifetime = TimeSpan.FromTicks(Math.Max(0, (expiresAt - ObtainedAt).Ticks / 2));
            return expiresAt - now <= (margin < halfLifetime ? margin : halfLifetime);
        }

        /// <summary>
        /// Gets a value indicating whether another instance comes from the same sign-in.
        /// </summary>
        /// <param name="other">The other instance, or null.</param>
        public bool HasSameSignIn(StoredToken? other)
        {
            return string.Equals(SignInId, other?.SignInId, StringComparison.Ordinal);
        }

        /// <summary>
        /// Gets a value indicating whether another instance holds the same access token and refresh token.
        /// </summary>
        /// <param name="other">The other instance.</param>
        public bool HasSameTokens(StoredToken other)
        {
            return string.Equals(AccessToken, other.AccessToken, StringComparison.Ordinal)
                && string.Equals(RefreshToken, other.RefreshToken, StringComparison.Ordinal);
        }

        // An application can pass any time span. One that leaves the range of dates means "never" or "long ago".
        private static DateTimeOffset Add(DateTimeOffset time, TimeSpan span)
        {
            if (span > DateTimeOffset.MaxValue - time)
                return DateTimeOffset.MaxValue;
            return span < DateTimeOffset.MinValue - time ? DateTimeOffset.MinValue : time + span;
        }
    }
}
