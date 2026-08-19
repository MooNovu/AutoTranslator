using AutoTranslator.Models.DTO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AutoTranslator.Services.Static;

public static class LlmResponseParser
{
    private static readonly Regex StringValueStartPattern = new(
        "\"(?:text|original|translation)\"\\s*:\\s*\"",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex StringPropertyPattern = new(
        "\"(?:text|original|translation)\"\\s*:",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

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

        var json = RemoveMarkdownFence(raw);
        LlmResponse response;

        try
        {
            response = Deserialize(json, responseKind);
        }
        catch (JsonException originalException)
        {
            var repairedJson = RepairCommonSyntaxErrors(json);
            if (string.Equals(json, repairedJson, StringComparison.Ordinal))
                throw;

            try
            {
                response = Deserialize(repairedJson, responseKind);
                Validate(response);
            }
            catch (JsonException repairedException)
            {
                throw new LlmJsonRepairException(
                    $"Automatic JSON repair failed. Original parser error: {originalException.Message} " +
                    $"Repaired parser error: {repairedException.Message}",
                    repairedJson,
                    repairedException);
            }

            response.RawContent = raw;
            return response;
        }

        response.RawContent = raw;
        Validate(response);
        return response;
    }

    private static LlmResponse Deserialize(string json, LlmResponseKind responseKind)
    {
        return responseKind switch
        {
            LlmResponseKind.Translations => new LlmResponse
            {
                Translations = JsonSerializer.Deserialize<LlmTranslationsResponse>(json, ResponseOptions)?.Translations
                    ?? throw new JsonException("The LLM translation response is empty.")
            },
            LlmResponseKind.Dictionary => new LlmResponse
            {
                DictionaryUpdate = JsonSerializer.Deserialize<LlmDictionaryResponse>(json, ResponseOptions)?.DictionaryUpdate
                    ?? throw new JsonException("The LLM dictionary response is empty.")
            },
            _ => JsonSerializer.Deserialize<LlmResponse>(json, ResponseOptions)
                 ?? throw new JsonException("The LLM response is empty.")
        };
    }

    private static void Validate(LlmResponse response)
    {
        if (response.Translations is null || response.DictionaryUpdate is null)
            throw new JsonException("The LLM response does not match the expected schema.");

        if (response.Translations.Any(item => item is null || item.Id < 0 || string.IsNullOrWhiteSpace(item.Text)))
            throw new JsonException("The LLM response contains an invalid translation item.");

        var duplicateId = response.Translations
            .GroupBy(item => item.Id)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicateId is not null)
            throw new JsonException($"The LLM response contains duplicate block id {duplicateId.Key}.");

        if (response.DictionaryUpdate.Any(item => item is null))
        {
            throw new JsonException("The LLM response contains an invalid dictionary entry.");
        }

        // Tiny models sometimes add quote characters or other punctuation as terms.
        // Such values cannot be reused as terminology, so ignore them.
        response.DictionaryUpdate = response.DictionaryUpdate
            .Where(entry =>
                !string.IsNullOrWhiteSpace(entry.Original) &&
                !string.IsNullOrWhiteSpace(entry.Translation) &&
                entry.Original.Any(char.IsLetterOrDigit) &&
                entry.Translation.Any(char.IsLetterOrDigit))
            .ToList();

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

    }

    private static string RepairCommonSyntaxErrors(string json)
    {
        var normalizedQuotes = new StringBuilder(json.Length);
        var inString = false;

        for (var index = 0; index < json.Length; index++)
        {
            var current = json[index];

            if (!inString)
            {
                if (current == '\\' && index + 1 < json.Length && json[index + 1] == '"')
                {
                    normalizedQuotes.Append('"');
                    inString = true;
                    index++;
                    continue;
                }

                normalizedQuotes.Append(current);
                if (current == '"')
                    inString = true;

                continue;
            }

            if (current == '\\' && index + 1 < json.Length)
            {
                var escaped = json[index + 1];
                if (escaped == '"' && IsStructuralQuote(json, index + 2))
                {
                    normalizedQuotes.Append('"');
                    inString = false;
                    index++;
                    continue;
                }

                normalizedQuotes.Append(current);
                normalizedQuotes.Append(escaped);
                index++;
                continue;
            }

            normalizedQuotes.Append(current);
            if (current == '"')
                inString = false;
        }

        var repairedStarts = RepairMissingOpeningValueQuotes(normalizedQuotes.ToString());
        var repairedValues = RepairUnescapedValueQuotes(repairedStarts);
        return RemoveTrailingCommas(repairedValues);
    }

    private static string RepairMissingOpeningValueQuotes(string json)
    {
        var result = new StringBuilder(json.Length);
        var searchStart = 0;

        while (searchStart < json.Length)
        {
            var match = StringPropertyPattern.Match(json, searchStart);
            if (!match.Success)
            {
                result.Append(json, searchStart, json.Length - searchStart);
                break;
            }

            var valueStart = SkipWhitespace(json, match.Index + match.Length);
            if (valueStart >= json.Length || json[valueStart] == '"')
            {
                result.Append(json, searchStart, match.Index + match.Length - searchStart);
                searchStart = match.Index + match.Length;
                continue;
            }

            var valueEnd = FindValueClosingQuote(json, valueStart);
            if (valueEnd < 0)
            {
                result.Append(json, searchStart, match.Index + match.Length - searchStart);
                searchStart = match.Index + match.Length;
                continue;
            }

            result.Append(json, searchStart, valueStart - searchStart);
            result.Append('"');
            result.Append(json, valueStart, valueEnd - valueStart + 1);
            searchStart = valueEnd + 1;
        }

        return result.ToString();
    }

    private static string RepairUnescapedValueQuotes(string json)
    {
        var result = new StringBuilder(json.Length);
        var searchStart = 0;

        while (searchStart < json.Length)
        {
            var match = StringValueStartPattern.Match(json, searchStart);
            if (!match.Success)
            {
                result.Append(json, searchStart, json.Length - searchStart);
                break;
            }

            var valueStart = match.Index + match.Length;
            var valueEnd = FindValueClosingQuote(json, valueStart);
            if (valueEnd < 0)
            {
                result.Append(json, searchStart, json.Length - searchStart);
                break;
            }

            result.Append(json, searchStart, valueStart - searchStart);
            result.Append(NormalizeInnerQuotes(json[valueStart..valueEnd]));
            result.Append('"');
            searchStart = valueEnd + 1;
        }

        return result.ToString();
    }

    private static int FindValueClosingQuote(string json, int valueStart)
    {
        for (var index = valueStart; index < json.Length; index++)
        {
            if (json[index] == '\\' && index + 1 < json.Length)
            {
                index++;
                continue;
            }

            if (json[index] == '"' && IsValueTerminator(json, index + 1))
                return index;
        }

        return -1;
    }

    private static bool IsValueTerminator(string json, int searchStart)
    {
        var index = SkipWhitespace(json, searchStart);
        if (index >= json.Length || json[index] is '}' or ']')
            return true;

        if (json[index] != ',')
            return false;

        index = SkipWhitespace(json, index + 1);
        return index >= json.Length || json[index] is '"' or '}' or ']';
    }

    private static int SkipWhitespace(string value, int start)
    {
        var index = start;
        while (index < value.Length && char.IsWhiteSpace(value[index]))
            index++;

        return index;
    }

    private static string NormalizeInnerQuotes(string value)
    {
        var unescapedQuoteCount = 0;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 1 < value.Length)
            {
                index++;
                continue;
            }

            if (value[index] == '"')
                unescapedQuoteCount++;
        }

        if (unescapedQuoteCount == 0)
            return value;

        var pairedQuoteCount = unescapedQuoteCount - unescapedQuoteCount % 2;
        var quoteNumber = 0;
        var result = new StringBuilder(value.Length);

        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '\\' && index + 1 < value.Length)
            {
                result.Append(value[index]);
                result.Append(value[++index]);
                continue;
            }

            if (value[index] != '"')
            {
                result.Append(value[index]);
                continue;
            }

            if (quoteNumber < pairedQuoteCount)
                result.Append(quoteNumber % 2 == 0 ? '«' : '»');

            quoteNumber++;
        }

        return result.ToString();
    }

    private static bool IsStructuralQuote(string json, int searchStart)
    {
        for (var index = searchStart; index < json.Length; index++)
        {
            if (char.IsWhiteSpace(json[index]))
                continue;

            return json[index] is ':' or ',' or '}' or ']';
        }

        return true;
    }

    private static string RemoveTrailingCommas(string json)
    {
        var result = new StringBuilder(json.Length);
        var inString = false;

        for (var index = 0; index < json.Length; index++)
        {
            var current = json[index];

            if (inString && current == '\\' && index + 1 < json.Length)
            {
                result.Append(current);
                result.Append(json[++index]);
                continue;
            }

            if (current == '"')
                inString = !inString;

            if (!inString && current == ',' && IsFollowedByContainerEnd(json, index + 1))
                continue;

            result.Append(current);
        }

        return result.ToString();
    }

    private static bool IsFollowedByContainerEnd(string json, int searchStart)
    {
        for (var index = searchStart; index < json.Length; index++)
        {
            if (char.IsWhiteSpace(json[index]))
                continue;

            return json[index] is '}' or ']';
        }

        return false;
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

public sealed class LlmJsonRepairException : JsonException
{
    public LlmJsonRepairException(string message, string repairedJson, System.Exception innerException)
        : base(message, innerException)
    {
        RepairedJson = repairedJson;
    }

    public string RepairedJson { get; }
}
