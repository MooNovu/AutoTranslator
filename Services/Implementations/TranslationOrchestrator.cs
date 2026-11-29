using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Exception;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public class TranslationOrchestrator(
    IOcrServiceFactory ocrFactory,
    ILlmServiceFactory llmFactory,
    ISettingsService settingsService,
    ILocalizationService localization,
    ILogger<TranslationOrchestrator> logger) : ITranslationOrchestrator
{
    private readonly IOcrServiceFactory _ocrFactory = ocrFactory;
    private readonly ILlmServiceFactory _llmFactory = llmFactory;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILocalizationService _localization = localization;
    private readonly ILogger<TranslationOrchestrator> _logger = logger;
    public async Task<List<MergedBlock>> RunOcrAsync(
        string imagePath,
        Language language = Language.English,
        CancellationToken cancellationToken = default)
    {
        IOcrService ocrService = _ocrFactory.Create();

        _logger.LogInformation("Starting OCR for {ImagePath}", imagePath);

        try
        {
            var words = await ocrService.RecognizeAsync(imagePath, GetLang(language), cancellationToken);
            _logger.LogDebug("OCR return {Count} words", words.Count);

            var realWords = words
                .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                .ToList();

            List<MergedBlock> result = OcrGrouping.MergeTextBlocks(realWords);

            _logger.LogInformation("OCR completed successfully. Created {BlockCount} merged blocks", result.Count);

            return result;
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("OCR canceled for {ImagePath}", imagePath);
            throw;
        }
        catch (System.Exception ex)
        {
            _logger.LogError(ex, "OCR Error for {ImagePath}", imagePath);
            throw;
        }
    }

    public async Task<TranslationResult> TranslateBlocksAsync(
        List<MergedBlock> blocks,
        Language fromLang,
        Language toLang,
        IReadOnlyDictionary<string, string> dictionary,
        LlmTranslationCheckpoint? checkpoint = null,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting translation of {BlockCount} blocks from {FromLang} to {ToLang}", blocks.Count, fromLang, toLang);

        try
        {
            var llmService = _llmFactory.Create();
            if (_settingsService.Settings.Llm.SimplifiedMode)
            {
                checkpoint ??= new LlmTranslationCheckpoint();
                if (checkpoint.TranslatedBlocks is null)
                {
                    var translationRequest = new LlmRequest
                    {
                        SystemPrompt = ProjectHelper.SimplifiedTranslationSystemPrompt(fromLang, toLang, dictionary),
                        UserPrompt = ProjectHelper.SimplifiedTranslationUserPrompt(blocks),
                        ResponseKind = LlmResponseKind.Translations
                    };
                    var translationResponse = await llmService.TranslateAsync(translationRequest, cancellationToken);
                    checkpoint.TranslatedBlocks = ValidateAndMapTranslations(blocks, translationResponse);
                }

                var dictionaryRequest = new LlmRequest
                {
                    SystemPrompt = ProjectHelper.SimplifiedDictionarySystemPrompt(fromLang, toLang, dictionary),
                    UserPrompt = ProjectHelper.SimplifiedDictionaryUserPrompt(
                        blocks,
                        checkpoint.TranslatedBlocks),
                    ResponseKind = LlmResponseKind.Dictionary
                };
                var dictionaryResponse = await llmService.TranslateAsync(dictionaryRequest, cancellationToken);

                _logger.LogInformation("Simplified translation completed successfully for {BlockCount} blocks", blocks.Count);
                return new TranslationResult
                {
                    Blocks = checkpoint.TranslatedBlocks,
                    DictionaryUpdate = ToDictionary(dictionaryResponse.DictionaryUpdate)
                };
            }

            var request = new LlmRequest
            {
                SystemPrompt = ProjectHelper.SystemPrompt(fromLang, toLang),
                UserPrompt = ProjectHelper.UserPrompt(blocks, dictionary)
            };
            var response = await llmService.TranslateAsync(request, cancellationToken);
            var translatedBlocks = ValidateAndMapTranslations(blocks, response);

            _logger.LogInformation("Translation completed successfully for {BlockCount} blocks", translatedBlocks.Count);

            return new TranslationResult
            {
                Blocks = translatedBlocks,
                DictionaryUpdate = ToDictionary(response.DictionaryUpdate)
            };
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("LLM translation canceled");
            throw;
        }
        catch (LlmException ex)
        {
            _logger.LogError(ex, "LLM translation failed");
            throw;
        }
        catch (System.Exception ex)
        {
            _logger.LogError(ex, "Unexpected error during LLM translation");
            throw new LlmException(ex.Message, true, ex);
        }
    }

    private List<MergedBlock> ValidateAndMapTranslations(
        List<MergedBlock> blocks,
        LlmResponse response)
    {
        var validTranslations = response.Translations
            .Where(item => item is not null)
            .ToList();
        var translationsById = validTranslations
            .GroupBy(item => item.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var hasDuplicateIds = translationsById.Count != validTranslations.Count;
        var hasInvalidText = validTranslations.Any(item => string.IsNullOrWhiteSpace(item.Text));
        var hasEveryBlock = !hasDuplicateIds &&
                            !hasInvalidText &&
                            validTranslations.Count == response.Translations.Count &&
                            translationsById.Count == blocks.Count &&
                            Enumerable.Range(0, blocks.Count).All(translationsById.ContainsKey);

        if (hasEveryBlock)
            return MapTranslatedBlocks(blocks, translationsById);

        _logger.LogWarning(
            "LLM returned incomplete translation. Expected {ExpectedCount}, got {ActualCount}",
            blocks.Count,
            response.Translations.Count);

        var expectedIds = Enumerable.Range(0, blocks.Count).ToArray();
        var missingIds = expectedIds.Except(translationsById.Keys).ToArray();
        var unexpectedIds = translationsById.Keys.Except(expectedIds).OrderBy(id => id).ToArray();
        var missingText = missingIds.Length == 0 ? "—" : string.Join(", ", missingIds);
        var unexpectedText = unexpectedIds.Length == 0 ? "—" : string.Join(", ", unexpectedIds);

        var message = string.Format(
                          _localization["Llm_Error_Incomplete_Translation"],
                          blocks.Count,
                          response.Translations.Count,
                          missingText,
                          unexpectedText) +
                      Environment.NewLine + Environment.NewLine +
                      _localization["Llm_Debug_Raw_Response"] +
                      Environment.NewLine +
                      LimitDebugOutput(response.RawContent);

        throw new LlmException(message, true);
    }

    private static Dictionary<string, string> ToDictionary(IEnumerable<LlmDictionaryEntry> entries) =>
        entries
            .Where(entry =>
                entry is not null &&
                !string.IsNullOrWhiteSpace(entry.Original) &&
                !string.IsNullOrWhiteSpace(entry.Translation))
            .GroupBy(entry => entry.Original.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Last().Translation.Trim(),
                StringComparer.OrdinalIgnoreCase);

    private static List<MergedBlock> MapTranslatedBlocks(
        List<MergedBlock> blocks,
        IReadOnlyDictionary<int, LlmTranslation> translations)
    {
        List<MergedBlock> result = [];
        for (int i = 0; i < blocks.Count; i++)
        {
            MergedBlock block = new()
            {
                Text = translations[i].Text,
                Bounds = blocks[i].Bounds,
                Confidence = blocks[i].Confidence,
                OriginalBlocks = blocks[i].OriginalBlocks,
                IsEnabled = blocks[i].IsEnabled,
            };
            result.Add(block);
        }
        return result;
    }

    private string LimitDebugOutput(string value)
    {
        const int maxLength = 12000;
        if (value.Length <= maxLength)
            return value;

        return value[..maxLength] +
               System.Environment.NewLine +
               _localization["Llm_Debug_Response_Truncated"];
    }
    private static string GetLang(Language language)
    {
        return language switch
        {
            Language.English => "en",
            Language.Russian => "ru",
            Language.Japanese => "japan",
            Language.Korean => "korean",
            Language.Chinese => "ch",
            Language.German => "german",
            Language.French => "french",
            Language.Spanish => "es",
            _ => "en",
        };
    }
}
