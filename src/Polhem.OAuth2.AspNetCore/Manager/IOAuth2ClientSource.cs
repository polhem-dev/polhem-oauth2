namespace Polhem.OAuth2.AspNetCore
{
    /// <summary>
    /// Supplies OAuth2 clients while the application runs, for an application whose providers are settings that an
    /// administrator changes, such as rows of a database. Register it with
    /// <see cref="Microsoft.Extensions.DependencyInjection.OAuth2ServiceCollectionExtensions.AddOAuth2ClientSource{TSource}"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="OAuth2Manager"/> asks the source when a sign-in starts and again when it returns from the provider, and keeps
    /// nothing in between, so a change takes effect with the next request on every server. The source caches what is slow to
    /// read, such as a discovery document. It is a singleton, so calls arrive in parallel.
    /// </para>
    /// <para>
    /// A client registered under the same name takes precedence, and the source is not asked for it.
    /// </para>
    /// </remarks>
    public interface IOAuth2ClientSource
    {
        /// <summary>
        /// Gets the current options of a client.
        /// </summary>
        /// <param name="clientName">
        /// The name, which is never empty. It can be a value that a caller of the application made up, when the application
        /// passes a name from the request.
        /// </param>
        /// <param name="cancellationToken">Cancels the lookup.</param>
        /// <returns>
        /// The options, whose type selects the provider, or null when there is no such client or it is turned off. They are
        /// copied, so the source may return the same object again, but it must not change an object that it has returned.
        /// </returns>
        Task<OAuth2OptionsBase?> GetOptionsAsync(string clientName, CancellationToken cancellationToken);
    }
}
