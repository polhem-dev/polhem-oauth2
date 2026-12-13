namespace Polhem.OAuth2.Wasm
{
    /// <summary>
    /// The exception that is thrown when the browser blocks the sign-in popup, typically because it was not opened during a
    /// click of the user.
    /// </summary>
    /// <remarks>
    /// It derives from <see cref="OperationCanceledException"/>, so that <see cref="AppOAuth2Client"/> returns it as a failed
    /// result, as it does when the user closes the popup. Test for this type to ask the user to click again.
    /// </remarks>
    public class PopupBlockedException : OperationCanceledException
    {
        /// <summary>
        /// Initializes a new instance with a message that says the browser blocked the popup.
        /// </summary>
        public PopupBlockedException()
            : base("The browser blocked the sign-in popup. Start the sign-in from a click of the user.")
        {
        }

        /// <summary>
        /// Initializes a new instance with a message.
        /// </summary>
        /// <param name="message">The message.</param>
        public PopupBlockedException(string? message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance with a message and the exception that caused it.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <param name="innerException">The exception that caused this one.</param>
        public PopupBlockedException(string? message, Exception? innerException)
            : base(message, innerException)
        {
        }
    }
}
