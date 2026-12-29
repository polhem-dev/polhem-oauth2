namespace Polhem.OAuth2
{
    /// <summary>
    /// Reads the parameters that a provider sends with the redirect back to the application.
    /// </summary>
    internal static class CallbackQuery
    {
        private const string CodeParameter = "code";
        private const string StateParameter = "state";
        private const string ErrorParameter = "error";
        private const string ErrorDescriptionParameter = "error_description";
        private const string IssuerParameter = "iss";

        private static readonly char[] s_pairSeparator = { '&' };
        private static readonly string[] s_namedParameters = { CodeParameter, StateParameter, ErrorParameter, ErrorDescriptionParameter };

        /// <summary>
        /// Reads the callback parameters from a query string that has no leading question mark. When a name repeats, the first value is used, and a
        /// repeated <c>iss</c> becomes empty.
        /// </summary>
        /// <param name="query">The query string.</param>
        /// <returns>The callback parameters.</returns>
        public static AuthorizationCallback FromQuery(string query)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            AddParameters(values, query);
            return ToCallback(values);
        }

        /// <summary>
        /// Reads the callback parameters from the URI the provider redirected to: first from its query, then from its
        /// fragment. When a name repeats, the first value is used, and a repeated <c>iss</c> becomes empty.
        /// </summary>
        /// <param name="callbackUri">The URI the provider redirected to.</param>
        /// <returns>The callback parameters.</returns>
        /// <remarks>
        /// The original string is split at the first <c>#</c> and <c>?</c> itself, because <see cref="Uri"/> does not parse
        /// the query and fragment of every custom scheme the same way.
        /// </remarks>
        public static AuthorizationCallback FromUri(Uri callbackUri)
        {
            string value = callbackUri.OriginalString;
            string fragment = string.Empty;
            int hash = value.IndexOf('#');
            if (hash >= 0)
            {
                fragment = value.Substring(hash + 1);
                value = value.Substring(0, hash);
            }

            int question = value.IndexOf('?');
            string query = question >= 0 ? value.Substring(question + 1) : string.Empty;

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            AddParameters(values, query);
            AddParameters(values, fragment);
            return ToCallback(values);
        }

        private static void AddParameters(Dictionary<string, string> values, string parameters)
        {
            foreach (string pair in parameters.Split(s_pairSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = pair.IndexOf('=');
                string name = Decode(equals >= 0 ? pair.Substring(0, equals) : pair);
                if (!values.ContainsKey(name))
                    values[name] = equals >= 0 ? Decode(pair.Substring(equals + 1)) : string.Empty;
                else if (string.Equals(name, IssuerParameter, StringComparison.Ordinal))
                {
                    // WARNING: The first value must not win here. An attacker who can add a query to the redirect URI would put
                    // the expected issuer in front of the one that the provider appends. No issuer equals an empty string.
                    values[name] = string.Empty;
                }
            }
        }

        private static AuthorizationCallback ToCallback(Dictionary<string, string> values)
        {
            string? code = Find(values, CodeParameter);
            string? state = Find(values, StateParameter);
            string? error = Find(values, ErrorParameter);
            string? errorDescription = Find(values, ErrorDescriptionParameter);
            string? issuer = Find(values, IssuerParameter);
            foreach (string name in s_namedParameters)
                values.Remove(name);
            return AuthorizationCallback.FromQuery(code, state, error, errorDescription, issuer, RedirectParameters.Create(values));
        }

        private static string? Find(Dictionary<string, string> values, string name)
        {
            return values.TryGetValue(name, out var value) ? value : null;
        }

        // A query string encodes a space as "+", which UnescapeDataString leaves unchanged.
        private static string Decode(string value)
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
    }
}
