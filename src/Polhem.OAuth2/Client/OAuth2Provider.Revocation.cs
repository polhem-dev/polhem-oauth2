using System.Net;

namespace Polhem.OAuth2
{
    // Token revocation (RFC 7009).
    internal abstract partial class OAuth2Provider
    {
        /// <summary>
        /// Revokes a token at the revocation endpoint.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <param name="kind">The kind of the token.</param>
        /// <param name="publicClient">
        /// Whether the client is a public client, which cannot keep a client secret confidential and does not send it.
        /// </param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>A task that completes when the token is revoked or was already invalid.</returns>
        /// <exception cref="NotSupportedException">The options have no revocation endpoint.</exception>
        /// <exception cref="InvalidOperationException">The revocation endpoint of a built-in provider is on another host than its token endpoint.</exception>
        /// <exception cref="OAuth2Exception">
        /// The endpoint returned an error, also with a success status code. The error <c>invalid_token</c> is one only when the
        /// status code is neither a success nor 400.
        /// </exception>
        /// <exception cref="HttpRequestException">The request failed, or the endpoint returned status code 503 or an unsuccessful status code without an error code.</exception>
        /// <exception cref="OperationCanceledException">The request was canceled or timed out.</exception>
        public async Task RevokeTokenAsync(string token, TokenKind kind, bool publicClient, CancellationToken cancellationToken)
        {
            const string EndpointName = "revocation endpoint";
            if (string.IsNullOrEmpty(Options.RevocationEndpoint))
            {
                throw new NotSupportedException(
                    $"{ProviderName} has no revocation endpoint. Set {nameof(OAuth2OptionsBase.RevocationEndpoint)} if the provider has one that follows RFC 7009.");
            }
            if (Options.IsOnUnexpectedHost(Options.RevocationEndpoint))
            {
                throw new InvalidOperationException(
                    $"{nameof(OAuth2OptionsBase.TokenEndpoint)} and {nameof(OAuth2OptionsBase.RevocationEndpoint)} are on different hosts. "
                    + $"For {ProviderName} they must be on the same host; replace both or neither.");
            }

            var parameters = new Dictionary<string, string>(StringComparer.Ordinal) { [ClientIdParameter] = Options.ClientId };
            AddRevokedToken(parameters, token, kind);
            var authentication = AddClientAuthentication(parameters, publicClient);
            var response = await PostFormOrThrowHttpAsync(Options.RevocationEndpoint, parameters, authentication, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                // RFC 7009 gives the body of a success no meaning, but a provider can report an error with a success status, as
                // GitHub does at its token endpoint. The token may then still be valid, so the error is not taken for a success.
                if (ReadErrorResponse(response.Body) is { Error: not "invalid_token" } error)
                    throw error;
                return;
            }
            // RFC 7009, section 2.2.1: after status 503 the client must assume that the token still exists, whatever the body says.
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                throw CreateStatusException(response, EndpointName);

            var exception = CreateErrorResponseException(response, EndpointName);
            // RFC 7009, section 2.2, has a server answer 200 for a token that is not valid, because the purpose of the request is
            // achieved. Google answers 400 with this code instead. With status 401 the code comes from RFC 6750 and says that the
            // request was refused, which a gateway in front of the endpoint can do without revoking anything.
            if (response.StatusCode == HttpStatusCode.BadRequest && exception is OAuth2Exception { Error: "invalid_token" })
                return;
            throw exception;
        }

        /// <summary>
        /// Adds the token to the parameters of a revocation request. The default adds <c>token</c> and <c>token_type_hint</c>, as
        /// RFC 7009, section 2.1, defines.
        /// </summary>
        /// <param name="parameters">The parameters of the request.</param>
        /// <param name="token">The token.</param>
        /// <param name="kind">The kind of the token.</param>
        protected virtual void AddRevokedToken(Dictionary<string, string> parameters, string token, TokenKind kind)
        {
            parameters["token"] = token;
            parameters["token_type_hint"] = kind == TokenKind.RefreshToken ? "refresh_token" : "access_token";
        }
    }
}
