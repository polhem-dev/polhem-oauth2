using System.Text.Json.Serialization;

namespace Polhem.OAuth2
{
    /// <summary>
    /// The generated serializer of <see cref="StoredTokenContent"/>, which needs no reflection, so that it works in an application that is
    /// trimmed or compiled ahead of time.
    /// </summary>
    [JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(StoredTokenContent))]
    internal sealed partial class StoredTokenJsonContext : JsonSerializerContext
    {
    }
}
