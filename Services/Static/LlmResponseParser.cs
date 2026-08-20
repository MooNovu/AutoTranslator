using AutoTranslator.Models.DTO;
using System;
using System.Text.Json;

namespace AutoTranslator.Services.Static;

public static class LlmResponseParser
{
    private static readonly JsonSerializerOptions ResponseOptions = new(JsonOptionsProvider.Default)
    {
        PropertyNameCaseInsensitive = true
    };

    public static LlmResponse Parse(
        string raw,
        LlmResponseKind responseKind = LlmResponseKind.Full)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new JsonException("The LLM returned an empty response.");

        var json = ExtractJsonObject(raw);
        var response = JsonSerializer.Deserialize<LlmResponse>(json, ResponseOptions)
                       ?? throw new JsonException("The LLM returned an empty JSON object.");

        response.Translations ??= [];
        response.DictionaryUpdate ??= [];
        response.RawContent = raw;

        if (responseKind == LlmResponseKind.Translations && response.Translations.Count == 0)
            throw new JsonException("The response does not contain translations.");

        return response;
    }

    private static string ExtractJsonObject(string raw)
    {
        var trimmed = raw.Trim();
        var firstBrace = trimmed.IndexOf('{');
        var lastBrace = trimmed.LastIndexOf('}');

        if (firstBrace < 0 || lastBrace < firstBrace)
            throw new JsonException("The response does not contain a JSON object.");

        return trimmed[firstBrace..(lastBrace + 1)];
    }
}
