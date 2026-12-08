using System.Collections.ObjectModel;

namespace Polhem.OAuth2
{
    /// <summary>
    /// Creates the read-only dictionaries of redirect parameters that a result returns to the caller.
    /// </summary>
    internal static class RedirectParameters
    {
        /// <summary>
        /// Gets an empty dictionary.
        /// </summary>
        public static IReadOnlyDictionary<string, string> Empty { get; } =
            new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.Ordinal));

        /// <summary>
        /// Copies parameters into a dictionary that the caller cannot cast back and change.
        /// </summary>
        /// <param name="parameters">The parameters to copy.</param>
        /// <returns>The read-only copy, or <see cref="Empty"/> when there are no parameters.</returns>
        public static IReadOnlyDictionary<string, string> Create(IEnumerable<KeyValuePair<string, string>> parameters)
        {
            var copy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var parameter in parameters)
                copy[parameter.Key] = parameter.Value;
            return copy.Count == 0 ? Empty : new ReadOnlyDictionary<string, string>(copy);
        }
    }
}
