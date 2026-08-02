using AutoTranslator.Models.DTO;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Interfaces;

public interface ILlmService
{
    Task<LlmResponse> TranslateAsync(LlmRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetAvailableModelsAsync(CancellationToken cancellationToken = default);
}
