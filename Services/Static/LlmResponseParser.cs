using AutoTranslator.Models.DTO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace AutoTranslator.Services.Static;

public static class LlmResponseParser
{
    private static readonly JsonSerializerOptions ResponseOptions = new(JsonOptionsProvider.Default)
    {
        PropertyNameCaseInsensitive = true
    };

    public static LlmResponse Parse(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new JsonException("The LLM returned an empty response.");

        var json = RemoveMarkdownFence(raw);
        var response = JsonSerializer.Deserialize<LlmResponse>(json, ResponseOptions)
            ?? throw new JsonException("The LLM response is empty.");

        response.RawContent = raw;

        if (response.Translations is null || response.DictionaryUpdate is null)
            throw new JsonException("The LLM response does not match the expected schema.");

        if (response.Translations.Any(item => item is null || item.Id < 0 || string.IsNullOrWhiteSpace(item.Text)))
            throw new JsonException("The LLM response contains an invalid translation item.");

        var duplicateId = response.Translations
            .GroupBy(item => item.Id)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicateId is not null)
            throw new JsonException($"The LLM response contains duplicate block id {duplicateId.Key}.");

        if (response.DictionaryUpdate.Any(item =>
                item is null ||
                string.IsNullOrWhiteSpace(item.Original) ||
                string.IsNullOrWhiteSpace(item.Translation)))
        {
            throw new JsonException("The LLM response contains an invalid dictionary entry.");
        }

        foreach (var entry in response.DictionaryUpdate)
        {
            entry.Original = entry.Original.Trim();
            entry.Translation = entry.Translation.Trim();
        }

        var duplicateTerm = response.DictionaryUpdate
            .GroupBy(entry => entry.Original, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicateTerm is not null)
            throw new JsonException($"The LLM response contains duplicate dictionary term '{duplicateTerm.Key}'.");

        return response;
    }

    private static string RemoveMarkdownFence(string raw)
    {
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
            return trimmed;

        var contentStart = trimmed.IndexOf('\n');
        var closingFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);

        if (contentStart < 0 || closingFence <= contentStart)
            return trimmed;

        return trimmed[(contentStart + 1)..closingFence].Trim();
    }
}
