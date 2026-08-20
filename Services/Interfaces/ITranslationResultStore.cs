using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface ITranslationResultStore
{
    Task<List<MergedBlock>?> LoadAsync(
        string imagePath,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyCollection<MergedBlock> sourceBlocks,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        string imagePath,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyCollection<MergedBlock> sourceBlocks,
        IReadOnlyCollection<MergedBlock> translatedBlocks,
        CancellationToken cancellationToken = default);
}
