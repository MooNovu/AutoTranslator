using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Models.Enums;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface ITranslationOrchestrator
{
    public Task<List<MergedBlock>> RunOcrAsync(
        string imagePath,
        Language language = Language.English,
        CancellationToken cancellationToken = default);
    public Task<TranslationResult> TranslateBlocksAsync(
        List<MergedBlock> blocks,
        Language fromLang,
        Language toLang,
        IReadOnlyDictionary<string, string> dictionary,
        LlmTranslationCheckpoint? checkpoint = null,
        CancellationToken cancellationToken = default);
}
