namespace Polhem.OAuth2
{
    /// <summary>
    /// The place where an application keeps the tokens of one <see cref="TokenSession"/>, such as an entry of the platform's key
    /// chain. The library decides what the text contains; the store only keeps it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// IMPORTANT: The text grants access to the user's account. Keep it where only the application of that user can read it, and
    /// leave it out of logs and exception messages.
    /// </para>
    /// <para>
    /// An instance stands for one place, and each client needs a place of its own. Two sessions of different clients that shared
    /// one would send the refresh token of one client to the provider of the other.
    /// </para>
    /// <para>
    /// The session calls the store for one operation at a time, on any thread. A store that blocks, for example because the platform
    /// asks the user for permission in a dialog, must do its work on another thread. Each operation must complete or fail in the end,
    /// because the next one waits for it, and with it the next refresh. The store must return what was written: a text that is missing
    /// later means to the session that another process has signed out.
    /// </para>
    /// </remarks>
    public interface ITokenStore
    {
        /// <summary>
        /// Reads the text.
        /// </summary>
        /// <param name="cancellationToken">Cancels the operation.</param>
        /// <returns>The text that was written last, or null when there is none.</returns>
        Task<string?> ReadAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Writes the text, in place of the earlier one.
        /// </summary>
        /// <param name="value">The text to keep.</param>
        /// <param name="cancellationToken">
        /// Cancels the operation. The session never cancels it, because the provider may already have invalidated the tokens that the
        /// store still holds.
        /// </param>
        /// <returns>A task that completes when the text is kept.</returns>
        Task WriteAsync(string value, CancellationToken cancellationToken);

        /// <summary>
        /// Deletes the text. Deleting one that does not exist succeeds.
        /// </summary>
        /// <param name="cancellationToken">Cancels the operation. The session never cancels it.</param>
        /// <returns>A task that completes when the text is gone.</returns>
        Task DeleteAsync(CancellationToken cancellationToken);
    }
}
