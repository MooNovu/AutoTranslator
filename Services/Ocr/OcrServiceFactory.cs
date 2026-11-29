using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Exception;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Net.Http;

namespace AutoTranslator.Services.Ocr;

public class OcrServiceFactory(IServiceProvider sp, ISettingsService settings) : IOcrServiceFactory
{
    private readonly ISettingsService _settings = settings;
    private readonly IHttpClientFactory _httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();

    public IOcrService Create()
    {
        var settings = _settings.Settings.Ocr;

        if (settings.Provider != OcrProvider.HttpApi)
            throw new ServiceException(sp.GetRequiredService<ILocalizationService>()["Ocr_Legacy_Provider"]);

        if (settings.ApiUrl is null)
            throw new ArgumentNullException(nameof(settings.ApiUrl));

        return new HttpOcrService(_httpClientFactory.CreateClient("OcrClient"), settings.ApiUrl, settings.ApiKey);
    }
}
