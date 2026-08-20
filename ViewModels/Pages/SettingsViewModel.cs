using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Exception;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using AutoTranslator.ViewModels.Base;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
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
    private string _llmBaseUrl;

    [ObservableProperty]
    private string _llmModel;

    [ObservableProperty]
    private string _llmApiKey;

    [ObservableProperty]
    private bool _llmSimplifiedMode;

    [ObservableProperty]
    private bool _llmDeepSeekThinkingEnabled;

    [ObservableProperty]
    private DeepSeekReasoningEffort _llmDeepSeekReasoningEffort;

    [ObservableProperty]
    private double _temperature;

    [ObservableProperty]
    private int _maxTokens;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpenCvTextErasingSelected))]
    private TextErasingMethodOption _selectedTextErasingMethod = null!;

    [ObservableProperty]
    private decimal _inpaintingMaskPadding;

    [ObservableProperty]
    private decimal _inpaintingRadius;

    [ObservableProperty]
    private string? _connectionStatus;

    public IEnumerable<Language> AvailableLanguages { get; } = Enum.GetValues<Language>();
    public IEnumerable<OcrProvider> AvailableOcrProviders { get; } = Enum.GetValues<OcrProvider>();
    public IEnumerable<DeepSeekReasoningEffort> AvailableDeepSeekReasoningEfforts { get; } =
        Enum.GetValues<DeepSeekReasoningEffort>();
    public ObservableCollection<string> AvailableLlmModels { get; } = [];
    public ObservableCollection<TextErasingMethodOption> AvailableTextErasingMethods { get; } = [];

    public bool IsHttpOcrSelected => OcrProvider == OcrProvider.HttpApi;
    public bool IsLocalOcrSelected => OcrProvider == OcrProvider.TesseractLocal;
    public bool IsDeepSeekProvider => LlmProviderDetector.IsDeepSeek(LlmBaseUrl);
    public bool IsDeepSeekReasoningEffortVisible =>
        IsDeepSeekProvider && LlmDeepSeekThinkingEnabled;
    public bool IsOpenCvTextErasingSelected =>
        SelectedTextErasingMethod?.Value is TextErasingMethod.OpenCvTelea or
            TextErasingMethod.OpenCvNavierStokes;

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

        Title = _localizationService["Settings"];

        var settings = _settingsService.Settings;
        DefaultProjectsFolder = settings.ProgramParentFolder;
        InterfaceLanguage = settings.InterfaceLanguage;
        OcrProvider = settings.Ocr.Provider;
        OcrApiUrl = settings.Ocr.ApiUrl;
        OcrApiKey = settings.Ocr.ApiKey;
        LocalOcrModelPath = settings.Ocr.LocalModelPath;

        LlmBaseUrl = settings.Llm.Connection.BaseUrl;
        LlmApiKey = settings.Llm.Connection.ApiKey;
        LlmModel = settings.Llm.Connection.Model;
        LlmSimplifiedMode = settings.Llm.SimplifiedMode;
        LlmDeepSeekThinkingEnabled = settings.Llm.DeepSeek.ThinkingEnabled;
        LlmDeepSeekReasoningEffort = settings.Llm.DeepSeek.ReasoningEffort;
        Temperature = settings.Llm.Temperature;
        MaxTokens = settings.Llm.MaxTokens;
        InpaintingMaskPadding = settings.TextErasing.MaskPadding;
        InpaintingRadius = settings.TextErasing.InpaintRadius;
        ResetTextErasingMethodOptions(settings.TextErasing.Method);

        if (!string.IsNullOrWhiteSpace(LlmModel))
            AvailableLlmModels.Add(LlmModel);
    }

    partial void OnLlmBaseUrlChanged(string value)
    {
        OnPropertyChanged(nameof(IsDeepSeekProvider));
        OnPropertyChanged(nameof(IsDeepSeekReasoningEffortVisible));
        ResetAvailableModels();
    }

    partial void OnLlmDeepSeekThinkingEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(IsDeepSeekReasoningEffortVisible));
    }

    partial void OnLlmApiKeyChanged(string value)
    {
        ResetAvailableModels();
    }

    private void ResetAvailableModels()
    {
        ConnectionStatus = null;
        AvailableLlmModels.Clear();
        LlmModel = string.Empty;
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
            settings.TextErasing = new TextErasingSettings
            {
                Method = SelectedTextErasingMethod.Value,
                MaskPadding = decimal.ToInt32(InpaintingMaskPadding),
                InpaintRadius = decimal.ToInt32(InpaintingRadius)
            };

            _localizationService.SetLanguage(settings.Localizations.Get(InterfaceLanguage));
            await _settingsService.SaveAsync();

            ShowMessage(_localizationService["Settings_Saved"]);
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
        ConnectionStatus = _localizationService["Llm_Connection_Checking"];

        try
        {
            var service = _llmServiceFactory.Create(settings);
            var models = await service.GetAvailableModelsAsync();
            var savedModel = LlmModel;

            AvailableLlmModels.Clear();
            foreach (var model in models)
                AvailableLlmModels.Add(model);

            LlmModel = AvailableLlmModels.Contains(savedModel)
                ? savedModel
                : AvailableLlmModels.Count > 0
                    ? AvailableLlmModels[0]
                    : string.Empty;

            ConnectionStatus = models.Count == 0
                ? _localizationService["Llm_Connection_Success_No_Models"]
                : Loc("Llm_Connection_Success", models.Count);
        }
        catch (ServiceException ex)
        {
            ConnectionStatus = ex.Message;
        }
        catch (Exception ex)
        {
            ConnectionStatus = Loc("Llm_Error_Connection_Check", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnInterfaceLanguageChanged(Language value)
    {
        _localizationService.SetLanguage(_settingsService.Settings.Localizations.Get(value));
        ResetTextErasingMethodOptions(SelectedTextErasingMethod?.Value ?? TextErasingMethod.WhiteFill);
    }

    private void ResetTextErasingMethodOptions(TextErasingMethod selectedMethod)
    {
        AvailableTextErasingMethods.Clear();
        AvailableTextErasingMethods.Add(new(
            TextErasingMethod.WhiteFill,
            _localizationService["Text_Erasing_Method_White_Fill"]));
        AvailableTextErasingMethods.Add(new(
            TextErasingMethod.OpenCvTelea,
            _localizationService["Text_Erasing_Method_OpenCv_Telea"]));
        AvailableTextErasingMethods.Add(new(
            TextErasingMethod.OpenCvNavierStokes,
            _localizationService["Text_Erasing_Method_OpenCv_Navier_Stokes"]));

        SelectedTextErasingMethod = AvailableTextErasingMethods.First(option =>
            option.Value == selectedMethod);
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
            error = _localizationService["Llm_Error_Invalid_Url"];
            return false;
        }

        if (requireModel &&
            (string.IsNullOrWhiteSpace(LlmModel) || !AvailableLlmModels.Contains(LlmModel)))
        {
            error = _localizationService["Llm_Error_Model_Required"];
            return false;
        }

        if (Temperature is < 0 or > 2)
        {
            error = _localizationService["Llm_Error_Temperature_Range"];
            return false;
        }

        if (MaxTokens <= 0)
        {
            error = _localizationService["Llm_Error_Max_Tokens"];
            return false;
        }

        settings = new LlmSettings
        {
            Connection = new LlmConnectionSettings
            {
                BaseUrl = LlmBaseUrl.Trim().TrimEnd('/'),
                Model = LlmModel?.Trim() ?? string.Empty,
                ApiKey = LlmApiKey?.Trim() ?? string.Empty
            },
            DeepSeek = new DeepSeekLlmSettings
            {
                ThinkingEnabled = LlmDeepSeekThinkingEnabled,
                ReasoningEffort = LlmDeepSeekReasoningEffort
            },
            SimplifiedMode = LlmSimplifiedMode,
            Temperature = Temperature,
            MaxTokens = MaxTokens
        };
        return true;
    }

    private string Loc(string key, params object[] args)
    {
        var value = _localizationService[key];
        return args.Length == 0 ? value : string.Format(value, args);
    }
}

public sealed record TextErasingMethodOption(TextErasingMethod Value, string DisplayName);
