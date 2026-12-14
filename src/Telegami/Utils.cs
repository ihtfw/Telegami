using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Telegami
{
    /// <summary>Provides diagnostic formatting for bot data.</summary>
    public static class Utils
    {
        /// <summary>Serializes a value as indented JSON for diagnostic output, omitting null properties.</summary>
        public static string ToJsonDebug(object obj)
        {
            var json = JsonSerializer.Serialize(obj, new JsonSerializerOptions()
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                WriteIndented = true
            });

            return json;
        }
    }
}
