using System.Text.Json.Serialization;

namespace AutoTranslator.Models.Enums;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeepSeekReasoningEffort
{
    High,
    Max
}
