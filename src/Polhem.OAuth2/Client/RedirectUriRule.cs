namespace Polhem.OAuth2
{
    /// <summary>
    /// The rule that a client checks <see cref="OAuth2OptionsBase.RedirectUri"/> with.
    /// </summary>
    internal enum RedirectUriRule
    {
        /// <summary>
        /// An absolute http or https URI, for <see cref="OAuth2Client"/> and <see cref="LoopbackOAuth2Client"/>.
        /// </summary>
        Web,

        /// <summary>
        /// A URI that returns to an application, for <see cref="AppOAuth2Client"/>.
        /// </summary>
        App,

        /// <summary>
        /// No check, for <see cref="DeviceOAuth2Client"/>, which has no redirect.
        /// </summary>
        None
    }
}
