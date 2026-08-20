
using AutoTranslator.Models;
using System.Collections.Generic;

namespace AutoTranslator.Models.DTO;

public class LlmRequest
{
    public string SystemPrompt { get; set; } = string.Empty;
    public string UserPrompt { get; set; } = string.Empty;
    public LlmResponseKind ResponseKind { get; set; } = LlmResponseKind.Full;
}

public enum LlmResponseKind
{
    Full,
    Translations,
    Dictionary
}

public class LlmResponse
{
    public List<LlmTranslation> Translations { get; set; } = [];

    public List<LlmDictionaryEntry> DictionaryUpdate { get; set; } = [];

    public string RawContent { get; set; } = string.Empty;
}

public class LlmTranslation
{
    public int Id { get; set; }

    public string Text { get; set; } = string.Empty;
}

public class LlmDictionaryEntry
{
    public string Original { get; set; } = string.Empty;

    public string Translation { get; set; } = string.Empty;
}

public class LlmTranslationCheckpoint
{
    public List<MergedBlock>? TranslatedBlocks { get; set; }
}

public class TranslationResult
{
    public List<MergedBlock> Blocks { get; set; } = [];
    public Dictionary<string, string> DictionaryUpdate { get; set; } = [];
}
