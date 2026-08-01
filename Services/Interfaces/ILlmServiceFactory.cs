
using AutoTranslator.Models;

namespace AutoTranslator.Services.Interfaces;

public interface ILlmServiceFactory
{
    ILlmService Create();
    ILlmService Create(LlmSettings settings);
}
