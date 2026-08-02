using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface IOcrResultStore
{
    Task<List<MergedBlock>?> LoadAsync(
        string imagePath,
        Language language,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        string imagePath,
        Language language,
        IReadOnlyCollection<MergedBlock> blocks,
        CancellationToken cancellationToken = default);
}
