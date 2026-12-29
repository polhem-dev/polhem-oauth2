namespace Polhem.OAuth2
{
    /// <summary>
    /// The exception that <see cref="TokenSession"/> throws when only a new sign-in of the user helps: nobody is signed in, or the
    /// provider no longer accepts the refresh token.
    /// </summary>
    /// <remarks>
    /// Catch it before <see cref="OAuth2Exception"/>, its base class, which stands for the errors that keep the user signed in. When the
    /// provider refused the refresh token, its answer is the inner exception, and <see cref="OAuth2Exception.Error"/> is its code.
    /// </remarks>
    public class SignInRequiredException : OAuth2Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SignInRequiredException"/> class.
        /// </summary>
        public SignInRequiredException()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SignInRequiredException"/> class with a message.
        /// </summary>
        /// <param name="message">The message that describes the failure, or null for a default message.</param>
        public SignInRequiredException(string? message) : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SignInRequiredException"/> class with a message and the exception that caused it.
        /// </summary>
        /// <param name="message">The message that describes the failure, or null for a default message.</param>
        /// <param name="innerException">
        /// The exception that caused the failure, or null. The error code of an <see cref="OAuth2Exception"/> is copied.
        /// </param>
        public SignInRequiredException(string? message, Exception? innerException)
            : base(message, innerException, (innerException as OAuth2Exception)?.Error, (innerException as OAuth2Exception)?.ErrorDescription)
        {
        }
    }
}
