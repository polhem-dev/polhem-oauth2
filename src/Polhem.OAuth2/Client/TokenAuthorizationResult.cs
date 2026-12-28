using System.Diagnostics.CodeAnalysis;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The outcome of an authorization that asks only for tokens and does not read the user: the provider name, the tokens
    /// and the other parameters of the redirect when it succeeded, or the exception that made it fail.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="LoopbackOAuth2Client.AuthorizeAsync"/>, <see cref="AppOAuth2Client.AuthorizeAsync"/> and
    /// <see cref="DeviceOAuth2Client.AuthorizeAsync"/> return it, for an
    /// application that needs an access token for an API and no identity, such as one that asks Google only for the
    /// <c>https://www.googleapis.com/auth/drive.file</c> scope.
    /// </para>
    /// <para>
    /// IMPORTANT: <see cref="TokenResponse.IdToken"/> of <see cref="Token"/> is not checked: its issuer, audience and subject
    /// are not compared with anything. Do not use it as the identity of the user; sign in with <c>SignInAsync</c> for that.
    /// </para>
    /// </remarks>
    public sealed class TokenAuthorizationResult
    {
        private TokenAuthorizationResult(
            bool isSuccess, string? providerName, TokenResponse? token, IReadOnlyDictionary<string, string> callbackParameters, Exception? exception)
        {
            IsSuccess = isSuccess;
            ProviderName = providerName;
            Token = token;
            CallbackParameters = callbackParameters;
            Exception = exception;
        }

        /// <summary>
        /// Gets a value indicating whether the authorization succeeded. When it is <see langword="true"/>,
        /// <see cref="ProviderName"/> and <see cref="Token"/> are set; otherwise <see cref="Exception"/> is set.
        /// </summary>
        [MemberNotNullWhen(true, nameof(ProviderName), nameof(Token))]
        [MemberNotNullWhen(false, nameof(Exception))]
        public bool IsSuccess { get; }

        /// <summary>
        /// Gets the provider name, or null for a failed result.
        /// </summary>
        public string? ProviderName { get; }

        /// <summary>
        /// Gets the tokens returned by the token endpoint, or null for a failed result.
        /// </summary>
        public TokenResponse? Token { get; }

        /// <summary>
        /// Gets the parameters of the redirect other than <c>code</c>, <c>state</c>, <c>error</c> and <c>error_description</c>,
        /// such as the <c>picked_file_ids</c> that Google's picker for desktop applications returns. A failed result has none, and
        /// neither has one of <see cref="DeviceOAuth2Client"/>, which has no redirect.
        /// </summary>
        /// <remarks>
        /// The values come from the redirect, after its state matched the authorization, and are not checked by the
        /// provider's responses. Read the granted scopes from <see cref="TokenResponse.Scope"/>, not from a <c>scope</c>
        /// parameter here.
        /// </remarks>
        public IReadOnlyDictionary<string, string> CallbackParameters { get; }

        /// <summary>
        /// Gets the exception that made the authorization fail, or null for a successful result.
        /// </summary>
        public Exception? Exception { get; }

        /// <summary>
        /// Creates a successful result.
        /// </summary>
        /// <param name="providerName">The provider name.</param>
        /// <param name="token">The tokens returned by the token endpoint.</param>
        /// <param name="callbackParameters">The other parameters of the redirect, or null for none.</param>
        /// <returns>The result.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="providerName"/> or <paramref name="token"/> is null.</exception>
        public static TokenAuthorizationResult Success(
            string providerName, TokenResponse token, IReadOnlyDictionary<string, string>? callbackParameters = null)
        {
            ArgumentNullException.ThrowIfNull(providerName);
            ArgumentNullException.ThrowIfNull(token);

            return new TokenAuthorizationResult(
                true, providerName, token, callbackParameters is null ? RedirectParameters.Empty : RedirectParameters.Create(callbackParameters), null);
        }

        /// <summary>
        /// Creates a failed result.
        /// </summary>
        /// <param name="exception">The exception that made the authorization fail.</param>
        /// <returns>The result.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="exception"/> is null.</exception>
        public static TokenAuthorizationResult Failure(Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);

            return new TokenAuthorizationResult(false, null, null, RedirectParameters.Empty, exception);
        }
    }
}
