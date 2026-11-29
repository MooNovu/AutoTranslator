using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AutoTranslator.Services.Static;

public static class ProjectHelper
{
    public const string ProjectFileExtension = ".atproj";
    public const string OriginalImageSuffix = "_orig";
    public const string TranslatedImageSuffix = "_done";
    public const string CleanedImageSuffix = "_clean";
    public const string OcrResultSuffix = "_ocr";
    public const string TranslationResultSuffix = "_translation";
    public const string ImageExtension = ".png";
    public const string ChapterSeparator = "_";

    public static string SanitizeFileName(string name)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        return string.Join("_", name.Split(invalidChars, StringSplitOptions.RemoveEmptyEntries));
    }

    public static string EnsureUniqueFolder(string basePath)
    {
        var path = basePath;
        int counter = 1;

        while (Directory.Exists(path))
            path = $"{basePath}_{counter++}";

        return path;
    }
    public static string FormatChapterFolder(int chapterNumber, string chapterName)
        => $"{chapterNumber:D3}{ChapterSeparator}{chapterName}";

    public static string? FindChapterDirectory(Project project, int chapterNumber)
    {
        if (!Directory.Exists(project.FolderPath))
            return null;

        return Directory.EnumerateDirectories(project.FolderPath).FirstOrDefault(path =>
        {
            var name = Path.GetFileName(path);
            var separator = name.IndexOf(ChapterSeparator, StringComparison.Ordinal);
            return separator > 0 && int.TryParse(name.AsSpan(0, separator), out var number) &&
                number == chapterNumber;
        });
    }

    public static string FormatPageFile(int pageNumber, bool translated)
        => $"{pageNumber:D3}{(translated ? TranslatedImageSuffix : OriginalImageSuffix)}{ImageExtension}";

    public static string FromOrigToCleaned(string origFileName) =>
        origFileName.Replace(OriginalImageSuffix, CleanedImageSuffix);
    public static string FromOrigToDone(string origFileName) =>
        origFileName.Replace(OriginalImageSuffix, TranslatedImageSuffix);

    public static string SystemPrompt(Language source, Language target)
    {
        return
            $$"""
            You are an expert manga/comic translator with a deep understanding of visual storytelling and dialogue flow.

            Translate the following text from {{source.GetDisplayName()}} to {{target.GetDisplayName()}}.

            TRANSLATION RULES:
            - The input contains ordered dialogue or narration blocks from sequential panels.
            - Translate every block exactly once and preserve its numeric id.
            - Return one translation object for every input id. Never skip, duplicate, or invent ids.
            - text must never be empty. If a block does not require translation, copy its original text unchanged.
            - Treat adjacent blocks as connected context and maintain dialogue flow across them.
            - Match each character's voice, tone, honorifics, and level of formality.
            - Prefer a natural connected translation over a literal one.
            - Use translations from establishedTerms whenever the corresponding original term appears.

            DICTIONARY RULES:
            - dictionaryUpdate must contain only new or deliberately changed proper nouns, locations, and recurring fictional terms.
            - Do not repeat unchanged entries from establishedTerms.
            - Do not add common words.
            - Never add a complete dialogue line or sentence to dictionaryUpdate.
            - Each original value must be a short reusable term, usually a name or named place.
            - Return an empty dictionaryUpdate array when there are no updates.

            OUTPUT FORMAT:
            Return raw JSON only, without Markdown fences or commentary:
            {
              "translations": [
                { "id": 0, "text": "translated text" }
              ],
              "dictionaryUpdate": [
                { "original": "original term", "translation": "translated term" }
              ]
            }
            """;
    }

    public static string UserPrompt(
        List<MergedBlock> blocks,
        IReadOnlyDictionary<string, string> dictionary)
    {
        var payload = new
        {
            establishedTerms = dictionary.Select(pair => new
            {
                original = pair.Key,
                translation = pair.Value
            }),
            blocks = blocks.Select((block, id) => new { id, text = block.Text })
        };

        return JsonSerializer.Serialize(payload, JsonOptionsProvider.Default);
    }

    public static string SimplifiedTranslationSystemPrompt(
        Language source,
        Language target,
        IReadOnlyDictionary<string, string> dictionary)
    {
        var terms = JsonSerializer.Serialize(dictionary, JsonOptionsProvider.Default);
        return
            $$"""
            Translate the text values from {{source.GetDisplayName()}} to {{target.GetDisplayName()}}.
            Return the same translations array and preserve every numeric id.
            Replace only text values; never return empty text.
            Write naturally and apply the established terms below.
            Return raw JSON only, without Markdown fences or commentary.
            Expected shape: { "translations": [{ "id": 0, "text": "translated text" }] }
            Established terms: {{terms}}
            """;
    }

    public static string SimplifiedDictionarySystemPrompt(
        Language source,
        Language target,
        IReadOnlyDictionary<string, string> dictionary)
    {
        var terms = JsonSerializer.Serialize(dictionary, JsonOptionsProvider.Default);
        return
            $$"""
            Extract reusable terms translated from {{source.GetDisplayName()}} to {{target.GetDisplayName()}}.
            Add only new names, named places, and recurring fictional terms.
            Never add common words, sentences, punctuation, or established terms.
            Copy spellings from the supplied original and translation pairs.
            Return raw JSON only, without Markdown fences or commentary.
            Expected shape: { "dictionaryUpdate": [{ "original": "term", "translation": "translation" }] }
            Use an empty dictionaryUpdate array when there are no updates.
            Established terms: {{terms}}
            """;
    }

    public static string SimplifiedTranslationUserPrompt(List<MergedBlock> blocks)
    {
        var payload = new
        {
            translations = blocks.Select((block, id) => new { id, text = block.Text })
        };

        return JsonSerializer.Serialize(payload, JsonOptionsProvider.Default);
    }

    public static string SimplifiedDictionaryUserPrompt(
        List<MergedBlock> originalBlocks,
        IReadOnlyList<MergedBlock> translatedBlocks)
    {
        var payload = originalBlocks.Select((block, id) => new
        {
            id,
            original = block.Text,
            translation = translatedBlocks[id].Text
        });

        return JsonSerializer.Serialize(payload, JsonOptionsProvider.Default);
    }
}
