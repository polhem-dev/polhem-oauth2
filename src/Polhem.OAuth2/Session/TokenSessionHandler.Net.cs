using System.Net.Http.Json;

namespace Polhem.OAuth2
{
    public sealed partial class TokenSessionHandler
    {
        /// <summary>
        /// Not supported, because the session obtains tokens asynchronously. Without this override the request would be sent without the
        /// access token.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">Not used.</param>
        /// <returns>Never returns.</returns>
        /// <exception cref="NotSupportedException">Always.</exception>
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException($"{nameof(TokenSessionHandler)} does not support synchronous requests. Use SendAsync.");
        }

        private static partial bool IsRepeatablePlatformContent(HttpContent content)
        {
            return content is JsonContent or ReadOnlyMemoryContent;
        }
    }
}
