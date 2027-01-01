namespace Polhem.OAuth2.AspNetCore
{
    /// <summary>
    /// The client that a name stands for in the current request.
    /// </summary>
    internal sealed class ResolvedClient
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ResolvedClient"/> class.
        /// </summary>
        /// <param name="client">The client.</param>
        /// <param name="settingsFingerprint">The <see cref="ClientSettingsFingerprint"/>, or null when the options are not known.</param>
        /// <param name="isFromSource">Whether the client comes from an <see cref="IOAuth2ClientSource"/>.</param>
        public ResolvedClient(OAuth2Client client, string? settingsFingerprint, bool isFromSource)
        {
            Client = client;
            SettingsFingerprint = settingsFingerprint;
            IsFromSource = isFromSource;
        }

        /// <summary>
        /// Gets the client.
        /// </summary>
        public OAuth2Client Client { get; }

        /// <summary>
        /// Gets the fingerprint of the options of the client, or null when they are not known, because a test double returned it.
        /// </summary>
        public string? SettingsFingerprint { get; }

        /// <summary>
        /// Gets a value indicating whether the client comes from an <see cref="IOAuth2ClientSource"/>.
        /// </summary>
        public bool IsFromSource { get; }

        /// <summary>
        /// Returns whether a sign-in that started with a fingerprint can be completed with this client.
        /// </summary>
        /// <param name="startedWith">The fingerprint in the cookie of the sign-in, or null when it has none.</param>
        /// <returns>False when the sign-in started with other settings.</returns>
        public bool CanComplete(string? startedWith)
        {
            // A cookie without a fingerprint was written by an earlier version, which had registered clients only.
            return startedWith is null
                ? !IsFromSource
                : SettingsFingerprint is null || string.Equals(startedWith, SettingsFingerprint, StringComparison.Ordinal);
        }
    }
}
