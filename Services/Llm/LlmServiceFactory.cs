using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Net.Http;

namespace AutoTranslator.Services.Llm;

public class LlmServiceFactory(IServiceProvider sp) : ILlmServiceFactory
{
    private readonly ISettingsService _settings = sp.GetRequiredService<ISettingsService>();
    private readonly ILocalizationService _localization = sp.GetRequiredService<ILocalizationService>();
    private readonly IHttpClientFactory _httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();

    public ILlmService Create()
    {
        return Create(_settings.Settings.Llm);
    }

    public ILlmService Create(LlmSettings settings)
    {
        var httpClient = _httpClientFactory.CreateClient("LlmClient");
        return new OpenAiCompatibleLlmService(httpClient, settings, _localization);
    }
}
