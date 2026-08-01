
using AutoTranslator.Models;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AutoTranslator.Models.DTO;

public class LlmRequest
{
    public string SystemPrompt { get; set; } = string.Empty;
    public string UserPrompt { get; set; } = string.Empty;
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class LlmResponse
{
    [JsonRequired]
    public List<LlmTranslation> Translations { get; set; } = [];

    [JsonRequired]
    public List<LlmDictionaryEntry> DictionaryUpdate { get; set; } = [];

    [JsonIgnore] public string RawContent { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class LlmTranslation
{
    [JsonRequired]
    public int Id { get; set; }

    [JsonRequired]
    public string Text { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class LlmDictionaryEntry
{
    [JsonRequired]
    public string Original { get; set; } = string.Empty;

    [JsonRequired]
    public string Translation { get; set; } = string.Empty;
}

public class TranslationResult
{
    public List<MergedBlock> Blocks { get; set; } = [];
    public Dictionary<string, string> DictionaryUpdate { get; set; } = [];
}
