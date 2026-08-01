using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Exception;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.ViewModels.Base;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;

public partial class SettingsViewModel : ViewModelBase
{
    public Action? GoBack { get; set; }

    [ObservableProperty]
    private string _defaultProjectsFolder;

    [ObservableProperty]
    private Language _interfaceLanguage;

    [ObservableProperty]
    private OcrProvider _ocrProvider;

    [ObservableProperty]
    private string? _ocrApiUrl;

    [ObservableProperty]
    private string? _ocrApiKey;

    [ObservableProperty]
    private string? _localOcrModelPath;

    [ObservableProperty]
    private LlmConnectionPreset _llmPreset;

    [ObservableProperty]
    private string _llmBaseUrl;

    [ObservableProperty]
    private string _llmModel;

    [ObservableProperty]
    private string _llmApiKey;

    [ObservableProperty]
    private double _temperature;

    [ObservableProperty]
    private int _maxTokens;

    [ObservableProperty]
    private string? _connectionStatus;

    public IEnumerable<Language> AvailableLanguages { get; } = Enum.GetValues<Language>();
    public IEnumerable<OcrProvider> AvailableOcrProviders { get; } = Enum.GetValues<OcrProvider>();
    public IEnumerable<LlmConnectionPreset> AvailableLlmPresets { get; } = Enum.GetValues<LlmConnectionPreset>();
    public ObservableCollection<string> AvailableLlmModels { get; } = [];

    public bool IsHttpOcrSelected => OcrProvider == OcrProvider.HttpApi;
    public bool IsLocalOcrSelected => OcrProvider == OcrProvider.TesseractLocal;

    private readonly ISettingsService _settingsService;
    private readonly ILocalizationService _localizationService;
    private readonly IFolderPicker _folderPicker;
    private readonly ILlmServiceFactory _llmServiceFactory;

    public SettingsViewModel(IServiceProvider sp) : base(sp)
    {
        _settingsService = sp.GetRequiredService<ISettingsService>();
        _localizationService = sp.GetRequiredService<ILocalizationService>();
        _folderPicker = sp.GetRequiredService<IFolderPicker>();
        _llmServiceFactory = sp.GetRequiredService<ILlmServiceFactory>();

        Title = "Настройки";

        var settings = _settingsService.Settings;
        DefaultProjectsFolder = settings.ProgramParentFolder;
        InterfaceLanguage = settings.InterfaceLanguage;
        OcrProvider = settings.Ocr.Provider;
        OcrApiUrl = settings.Ocr.ApiUrl;
        OcrApiKey = settings.Ocr.ApiKey;
        LocalOcrModelPath = settings.Ocr.LocalModelPath;

        LlmPreset = settings.Llm.Connection.Preset;
        LlmBaseUrl = settings.Llm.Connection.BaseUrl;
        LlmModel = settings.Llm.Connection.Model;
        LlmApiKey = settings.Llm.Connection.ApiKey;
        Temperature = settings.Llm.Temperature;
        MaxTokens = settings.Llm.MaxTokens;

        if (!string.IsNullOrWhiteSpace(LlmModel))
            AvailableLlmModels.Add(LlmModel);
    }

    partial void OnLlmPresetChanged(LlmConnectionPreset value)
    {
        ConnectionStatus = null;

        switch (value)
        {
            case LlmConnectionPreset.OllamaLocal:
                LlmBaseUrl = "http://localhost:11434/v1";
                LlmApiKey = string.Empty;
                LlmModel = "gemma3:12b";
                break;
            case LlmConnectionPreset.OpenAi:
                LlmBaseUrl = "https://api.openai.com/v1";
                LlmModel = string.Empty;
                break;
            case LlmConnectionPreset.Custom:
                break;
        }

        AvailableLlmModels.Clear();
        if (!string.IsNullOrWhiteSpace(LlmModel))
            AvailableLlmModels.Add(LlmModel);
    }

    partial void OnOcrProviderChanged(OcrProvider value)
    {
        OnPropertyChanged(nameof(IsHttpOcrSelected));
        OnPropertyChanged(nameof(IsLocalOcrSelected));
    }

    [RelayCommand]
    private void Back()
    {
        var lang = _settingsService.Settings.InterfaceLanguage;
        _localizationService.SetLanguage(_settingsService.Settings.Localizations.Get(lang));
        GoBack?.Invoke();
    }

    [RelayCommand]
    private async Task SaveSettings()
    {
        if (!TryCreateLlmSettings(requireModel: true, out var llmSettings, out var error))
        {
            ConnectionStatus = error;
            return;
        }

        IsBusy = true;
        try
        {
            var settings = _settingsService.Settings;
            settings.ProgramParentFolder = DefaultProjectsFolder;
            settings.InterfaceLanguage = InterfaceLanguage;
            settings.Ocr.Provider = OcrProvider;
            settings.Ocr.ApiUrl = OcrApiUrl;
            settings.Ocr.ApiKey = OcrApiKey;
            settings.Ocr.LocalModelPath = LocalOcrModelPath;
            settings.Llm = llmSettings;

            _localizationService.SetLanguage(settings.Localizations.Get(InterfaceLanguage));
            await _settingsService.SaveAsync();

            ShowMessage("Настройки сохранены");
            GoBack?.Invoke();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task TestLlmConnectionAsync()
    {
        if (!TryCreateLlmSettings(requireModel: false, out var settings, out var error))
        {
            ConnectionStatus = error;
            return;
        }

        IsBusy = true;
        ConnectionStatus = "Проверка подключения…";

        try
        {
            var service = _llmServiceFactory.Create(settings);
            var models = await service.GetAvailableModelsAsync();

            AvailableLlmModels.Clear();
            foreach (var model in models)
                AvailableLlmModels.Add(model);

            if (string.IsNullOrWhiteSpace(LlmModel) && AvailableLlmModels.Count > 0)
                LlmModel = AvailableLlmModels[0];

            ConnectionStatus = models.Count == 0
                ? "Подключение успешно, но сервис не вернул модели."
                : $"Подключение успешно. Доступно моделей: {models.Count}.";
        }
        catch (ServiceException ex)
        {
            ConnectionStatus = ex.Message;
        }
        catch (Exception ex)
        {
            ConnectionStatus = $"Не удалось проверить подключение: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnInterfaceLanguageChanged(Language value)
    {
        _localizationService.SetLanguage(_settingsService.Settings.Localizations.Get(value));
    }

    [RelayCommand]
    private async Task SelectProjectsFolderAsync()
    {
        var folder = await _folderPicker.PickFolderAsync();
        if (!string.IsNullOrEmpty(folder))
            DefaultProjectsFolder = folder;
    }

    [RelayCommand]
    private async Task SelectOcrModelPathAsync()
    {
        var folder = await _folderPicker.PickFolderAsync();
        if (!string.IsNullOrEmpty(folder))
            LocalOcrModelPath = folder;
    }

    private bool TryCreateLlmSettings(
        bool requireModel,
        out LlmSettings settings,
        out string error)
    {
        settings = new LlmSettings();
        error = string.Empty;

        if (!Uri.TryCreate(LlmBaseUrl?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "Укажите корректный базовый HTTP(S)-адрес API.";
            return false;
        }

        if (requireModel && string.IsNullOrWhiteSpace(LlmModel))
        {
            error = "Укажите модель или загрузите список моделей.";
            return false;
        }

        if (Temperature is < 0 or > 2)
        {
            error = "Температура должна быть от 0 до 2.";
            return false;
        }

        if (MaxTokens <= 0)
        {
            error = "Максимальное количество токенов должно быть больше нуля.";
            return false;
        }

        settings = new LlmSettings
        {
            Connection = new LlmConnectionSettings
            {
                Preset = LlmPreset,
                BaseUrl = LlmBaseUrl.Trim().TrimEnd('/'),
                Model = LlmModel?.Trim() ?? string.Empty,
                ApiKey = LlmApiKey?.Trim() ?? string.Empty
            },
            Temperature = Temperature,
            MaxTokens = MaxTokens
        };
        return true;
    }
}
