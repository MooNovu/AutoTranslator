using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Exception;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using AutoTranslator.ViewModels.Base;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;

public partial class SettingsViewModel : ViewModelBase
{
    public Action? GoBack { get; set; }

    [ObservableProperty]
    private string _projectsFolder;

    [ObservableProperty]
    private Language _interfaceLanguage;

    [ObservableProperty]
    private OcrProvider _ocrProvider;

    [ObservableProperty]
    private string? _ocrApiUrl;

    [ObservableProperty]
    private string? _ocrApiKey;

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
    private MaxTokensOption _selectedMaxTokensOption = null!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFont))]
    private FontLibraryItem? _selectedFont;

    [ObservableProperty]
    private string? _fontStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesInpaintingMask))]
    [NotifyPropertyChangedFor(nameof(UsesInpaintingRadius))]
    [NotifyPropertyChangedFor(nameof(IsHttpInpaintingSelected))]
    private TextErasingMethodOption _selectedTextErasingMethod = null!;

    [ObservableProperty]
    private decimal _inpaintingMaskPadding;

    [ObservableProperty]
    private decimal _inpaintingRadius;

    [ObservableProperty]
    private string? _inpaintingApiUrl;

    [ObservableProperty]
    private string? _inpaintingApiKey;

    [ObservableProperty]
    private string? _connectionStatus;

    [ObservableProperty]
    private bool _showLlmErrorDetails;

    [ObservableProperty]
    private LlmConnectionPreset? _selectedLlmPreset;

    [ObservableProperty]
    private string _llmPresetName = string.Empty;

    private bool _updatingPreset;
    private CancellationTokenSource? _connectionCheckCancellation;
    public ObservableCollection<LlmConnectionPreset> LlmPresets { get; } = [];

    public IEnumerable<Language> AvailableLanguages { get; } = Enum.GetValues<Language>();
    public IEnumerable<OcrProvider> AvailableOcrProviders { get; } = [OcrProvider.HttpApi];
    public IEnumerable<DeepSeekReasoningEffort> AvailableDeepSeekReasoningEfforts { get; } =
        Enum.GetValues<DeepSeekReasoningEffort>();
    public ObservableCollection<string> AvailableLlmModels { get; } = [];
    public ObservableCollection<TextErasingMethodOption> AvailableTextErasingMethods { get; } = [];
    public ObservableCollection<MaxTokensOption> AvailableMaxTokenOptions { get; } = [];
    public ObservableCollection<FontLibraryItem> AvailableFonts { get; } = [];
    public int MaxTokens => SelectedMaxTokensOption?.Value ?? 16384;
    public bool HasSelectedFont => SelectedFont is not null;
    public string FontsFolder => _fontLibraryService.FontsFolder;

    public bool IsHttpOcrSelected => OcrProvider == OcrProvider.HttpApi;
    public bool IsDeepSeekProvider => LlmProviderDetector.IsDeepSeek(LlmBaseUrl);
    public bool IsDeepSeekReasoningEffortVisible =>
        IsDeepSeekProvider && LlmDeepSeekThinkingEnabled;
    public bool IsHttpInpaintingSelected => SelectedTextErasingMethod?.Value == TextErasingMethod.HttpApi;
    public bool UsesInpaintingMask =>
        UsesInpaintingRadius || IsHttpInpaintingSelected || SelectedTextErasingMethod?.Value == TextErasingMethod.OpenCvFsrFast;
    public bool UsesInpaintingRadius =>
        SelectedTextErasingMethod?.Value is TextErasingMethod.OpenCvTelea or
            TextErasingMethod.OpenCvNavierStokes;

    private readonly ISettingsService _settingsService;
    private readonly ILocalizationService _localizationService;
    private readonly IFolderPicker _folderPicker;
    private readonly ILlmServiceFactory _llmServiceFactory;
    private readonly IFontLibraryService _fontLibraryService;
    private readonly IFilePicker _filePicker;
    private readonly ILogger<SettingsViewModel> _logger;

    public SettingsViewModel(IServiceProvider sp) : base(sp)
    {
        _settingsService = sp.GetRequiredService<ISettingsService>();
        _localizationService = sp.GetRequiredService<ILocalizationService>();
        _folderPicker = sp.GetRequiredService<IFolderPicker>();
        _llmServiceFactory = sp.GetRequiredService<ILlmServiceFactory>();
        _fontLibraryService = sp.GetRequiredService<IFontLibraryService>();
        _filePicker = sp.GetRequiredService<IFilePicker>();
        _logger = sp.GetRequiredService<ILogger<SettingsViewModel>>();

        Title = _localizationService["Settings"];

        var settings = _settingsService.Settings;
        ProjectsFolder = settings.ProjectFolder;
        InterfaceLanguage = settings.InterfaceLanguage;
        OcrProvider = OcrProvider.HttpApi;
        OcrApiUrl = settings.Ocr.ApiUrl;
        OcrApiKey = settings.Ocr.ApiKey;
        ShowLlmErrorDetails = settings.ShowLlmErrorDetails;
        if (settings.Ocr.Provider != OcrProvider.HttpApi)
            StatusMessage = _localizationService["Ocr_Legacy_Provider"];

        LlmBaseUrl = settings.Llm.Connection.BaseUrl;
        LlmApiKey = settings.Llm.Connection.ApiKey;
        LlmModel = settings.Llm.Connection.Model;
        LlmSimplifiedMode = settings.Llm.SimplifiedMode;
        LlmDeepSeekThinkingEnabled = settings.Llm.DeepSeek.ThinkingEnabled;
        LlmDeepSeekReasoningEffort = settings.Llm.DeepSeek.ReasoningEffort;
        Temperature = settings.Llm.Temperature;
        ResetMaxTokenOptions(settings.Llm.MaxTokens);
        RefreshFonts(settings.DefaultFontFileName);
        InpaintingMaskPadding = settings.TextErasing.MaskPadding;
        InpaintingRadius = settings.TextErasing.InpaintRadius;
        InpaintingApiUrl = settings.TextErasing.ApiUrl;
        InpaintingApiKey = settings.TextErasing.ApiKey;
        ResetTextErasingMethodOptions(settings.TextErasing.Method);

        if (!string.IsNullOrWhiteSpace(LlmModel))
            AvailableLlmModels.Add(LlmModel);

        foreach (var preset in settings.LlmConnectionPresets)
            LlmPresets.Add(preset);
        _updatingPreset = true;
        SelectedLlmPreset = FindPreset(LlmBaseUrl, LlmApiKey);
        LlmPresetName = SelectedLlmPreset?.Name ?? string.Empty;
        _updatingPreset = false;
    }

    public override Task OnNavigatedFromAsync()
    {
        _connectionCheckCancellation?.Cancel();
        return Task.CompletedTask;
    }

    private static string NormalizeUrl(string url) =>
        Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            ? uri.AbsoluteUri.TrimEnd('/')
            : url.Trim().TrimEnd('/');

    private LlmConnectionPreset? FindPreset(string url, string key) =>
        LlmPresets.FirstOrDefault(preset =>
            NormalizeUrl(preset.BaseUrl) == NormalizeUrl(url) && preset.ApiKey == key.Trim());

    partial void OnSelectedLlmPresetChanged(LlmConnectionPreset? value)
    {
        if (_updatingPreset || value is null)
            return;

        _updatingPreset = true;
        LlmBaseUrl = value.BaseUrl;
        LlmApiKey = value.ApiKey;
        ResetAvailableModels();
        LlmModel = value.Model;
        if (!string.IsNullOrWhiteSpace(value.Model))
            AvailableLlmModels.Add(value.Model);
        LlmPresetName = value.Name;
        _updatingPreset = false;
    }

    [RelayCommand]
    private void NewLlmConnection()
    {
        _updatingPreset = true;
        SelectedLlmPreset = null;
        LlmBaseUrl = string.Empty;
        LlmApiKey = string.Empty;
        LlmPresetName = string.Empty;
        ResetAvailableModels();
        _updatingPreset = false;
    }

    [RelayCommand]
    private void DeleteLlmPreset()
    {
        if (SelectedLlmPreset is not { } preset)
            return;

        NewLlmConnection();
        LlmPresets.Remove(preset);
    }

    private void UpdateSavedPreset(List<LlmConnectionPreset> presets, LlmConnectionSettings connection)
    {
        var previous = FindPreset(connection.BaseUrl, connection.ApiKey);
        var uri = new Uri(connection.BaseUrl);
        var preset = new LlmConnectionPreset
        {
            Name = string.IsNullOrWhiteSpace(LlmPresetName)
                ? uri.Authority + uri.AbsolutePath.TrimEnd('/')
                : LlmPresetName.Trim(),
            BaseUrl = connection.BaseUrl,
            ApiKey = connection.ApiKey,
            Model = connection.Model
        };

        if (previous is not null)
            presets[presets.IndexOf(previous)] = preset;
        else
            presets.Add(preset);
    }

    private void RefreshFonts(string? selectedFileName)
    {
        AvailableFonts.Clear();
        foreach (var font in _fontLibraryService.GetFonts())
            AvailableFonts.Add(font);

        SelectedFont = AvailableFonts.FirstOrDefault(font =>
                           string.Equals(font.FileName, selectedFileName, StringComparison.OrdinalIgnoreCase))
                       ?? AvailableFonts.FirstOrDefault();
        OnPropertyChanged(nameof(FontsFolder));
    }

    [RelayCommand]
    private async Task ImportFontsAsync()
    {
        var paths = await _filePicker.PickFontFilesAsync();
        if (paths.Count == 0)
            return;

        try
        {
            var result = await _fontLibraryService.ImportAsync(paths);
            var preferredFile = paths.Select(System.IO.Path.GetFileName)
                .FirstOrDefault(fileName => _fontLibraryService.GetFonts().Any(font =>
                    string.Equals(font.FileName, fileName, StringComparison.OrdinalIgnoreCase)));
            RefreshFonts(preferredFile ?? SelectedFont?.FileName);
            FontStatus = string.Format(
                _localizationService["Fonts_Import_Result"],
                result.ImportedCount,
                result.SkippedCount);
        }
        catch (Exception ex)
        {
            FontStatus = string.Format(_localizationService["Fonts_Error"], ex.Message);
        }
    }

    [RelayCommand]
    private async Task DeleteFontAsync()
    {
        if (SelectedFont is not { } font ||
            Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        var owner = desktop.Windows.FirstOrDefault(window => window.IsActive) ?? desktop.MainWindow;
        if (owner is null)
            return;

        var dialog = new ConfirmationDialog
        {
            DataContext = new ConfirmationDialogViewModel(
                _localizationService["Fonts_Delete_Title"],
                string.Format(_localizationService["Fonts_Delete_Confirmation"], font.DisplayName))
        };
        if (!await dialog.ShowDialog<bool>(owner))
            return;

        try
        {
            var deletedFileName = font.FileName;
            _fontLibraryService.Delete(font.FileName);
            RefreshFonts(null);
            if (string.Equals(
                    _settingsService.Settings.DefaultFontFileName,
                    deletedFileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                _settingsService.Settings.DefaultFontFileName = SelectedFont?.FileName;
                await _settingsService.SaveAsync();
            }
            FontStatus = _localizationService["Fonts_Deleted"];
        }
        catch (Exception ex)
        {
            FontStatus = string.Format(_localizationService["Fonts_Error"], ex.Message);
        }
    }

    private void ResetMaxTokenOptions(int selectedValue)
    {
        int[] standardValues = [4096, 8192, 16384, 32768, 65536, 131072];
        var values = standardValues.Contains(selectedValue) || selectedValue <= 0
            ? standardValues
            : standardValues.Append(selectedValue).OrderBy(value => value).ToArray();

        AvailableMaxTokenOptions.Clear();
        foreach (var value in values)
        {
            AvailableMaxTokenOptions.Add(new MaxTokensOption(
                value,
                value % 1024 == 0 ? $"{value / 1024}K" : $"{value:N0}"));
        }

        var effectiveValue = selectedValue > 0 ? selectedValue : 16384;
        SelectedMaxTokensOption = AvailableMaxTokenOptions.First(option => option.Value == effectiveValue);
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
        if (!_updatingPreset && SelectedLlmPreset is not null)
        {
            _updatingPreset = true;
            SelectedLlmPreset = null;
            LlmPresetName = string.Empty;
            _updatingPreset = false;
        }
    }

    partial void OnOcrProviderChanged(OcrProvider value)
    {
        OnPropertyChanged(nameof(IsHttpOcrSelected));
    }

    [RelayCommand]
    private void Back()
    {
        if (SaveSettingsCommand.IsRunning)
            return;

        var lang = _settingsService.Settings.InterfaceLanguage;
        _localizationService.SetLanguage(_settingsService.Settings.Localizations.Get(lang));
        GoBack?.Invoke();
    }

    [RelayCommand]
    private async Task SaveSettingsAsync()
    {
        if (IsBusy)
            return;

        IsBusy = true;
        StatusMessage = null;
        try
        {
            var previous = _settingsService.Settings;
            if (IsHttpInpaintingSelected && !InpaintingApiEndpoint.TryCreate(InpaintingApiUrl, out _))
            {
                StatusMessage = Loc("Text_Erasing_Http_Api_Invalid_Url");
                return;
            }

            var llmValid = TryCreateLlmSettings(requireModel: true, out var llmSettings, out var error);
            var presets = LlmPresets.ToList();
            if (llmValid)
                UpdateSavedPreset(presets, llmSettings.Connection);

            var selectedProjectsFolder = string.IsNullOrWhiteSpace(ProjectsFolder)
                ? ApplicationPaths.DefaultProjectsDirectory
                : Path.GetFullPath(ProjectsFolder.Trim());
            var settings = new AppSettings
            {
                ProjectsFolder = PathsEqual(selectedProjectsFolder, ApplicationPaths.DefaultProjectsDirectory)
                    ? null
                    : selectedProjectsFolder,
                InterfaceLanguage = InterfaceLanguage,
                DefaultFontFileName = SelectedFont?.FileName,
                ShowLlmErrorDetails = ShowLlmErrorDetails,
                Localizations = previous.Localizations,
                Ocr = new OcrSettings
                {
                    Provider = OcrProvider.HttpApi,
                    ApiUrl = OcrApiUrl?.Trim(),
                    ApiKey = OcrApiKey,
                    LocalModelPath = previous.Ocr.LocalModelPath
                },
                Llm = llmValid ? llmSettings : previous.Llm,
                LlmConnectionPresets = presets,
                TextErasing = new TextErasingSettings
                {
                    Method = SelectedTextErasingMethod.Value,
                    MaskPadding = decimal.ToInt32(InpaintingMaskPadding),
                    InpaintRadius = decimal.ToInt32(InpaintingRadius),
                    ApiUrl = InpaintingApiUrl?.Trim(),
                    ApiKey = InpaintingApiKey?.Trim()
                }
            };

            await _settingsService.SaveAsync(settings);

            if (llmValid)
                GoBack?.Invoke();
            else
            {
                ConnectionStatus = error;
                StatusMessage = Loc("Settings_Saved_Without_Llm", error);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = Loc("Settings_Save_Error", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task TestLlmConnectionAsync()
    {
        if (IsBusy)
            return;

        if (!TryCreateLlmSettings(requireModel: false, out var settings, out var error))
        {
            ConnectionStatus = error;
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _connectionCheckCancellation = cancellation;
        IsBusy = true;
        var savedModel = string.IsNullOrWhiteSpace(LlmModel)
            ? FindPreset(settings.Connection.BaseUrl, settings.Connection.ApiKey)?.Model ?? string.Empty
            : LlmModel;
        ConnectionStatus = _localizationService["Llm_Connection_Checking"];

        try
        {
            var service = _llmServiceFactory.Create(settings);
            var models = await service.GetAvailableModelsAsync(cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();

            if (models.Count > 0)
            {
                LlmModel = string.Empty;
                AvailableLlmModels.Clear();
                foreach (var model in models)
                    AvailableLlmModels.Add(model);
                LlmModel = AvailableLlmModels.Contains(savedModel) ? savedModel : AvailableLlmModels[0];
            }

            ConnectionStatus = models.Count == 0
                ? _localizationService["Llm_Connection_Success_No_Models"]
                : Loc("Llm_Connection_Success", models.Count);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!cancellation.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "LLM connection check failed");
                ConnectionStatus = ShowLlmErrorDetails
                    ? ex is ServiceException ? ex.Message : Loc("Llm_Error_Connection_Check", ex.Message)
                    : _localizationService["Llm_Connection_Failed"];
            }
        }
        finally
        {
            _connectionCheckCancellation = null;
            IsBusy = false;
        }
    }

    partial void OnInterfaceLanguageChanged(Language value)
    {
        _localizationService.SetLanguage(_settingsService.Settings.Localizations.Get(value));
        ResetTextErasingMethodOptions(SelectedTextErasingMethod?.Value ?? _settingsService.Settings.TextErasing.Method);
    }

    private void ResetTextErasingMethodOptions(TextErasingMethod selectedMethod)
    {
        AvailableTextErasingMethods.Clear();
        AvailableTextErasingMethods.Add(new(
            TextErasingMethod.HttpApi,
            _localizationService["Text_Erasing_Method_Http_Api"]));
        AvailableTextErasingMethods.Add(new(
            TextErasingMethod.OpenCvFsrFast,
            _localizationService["Text_Erasing_Method_OpenCv_Fsr_Fast"]));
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
            ProjectsFolder = folder;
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

        if (requireModel && (!double.IsFinite(Temperature) || Temperature is < 0 or > 2))
        {
            error = _localizationService["Llm_Error_Temperature_Range"];
            return false;
        }

        if (requireModel && MaxTokens <= 0)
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

    private static bool PathsEqual(string first, string second)
    {
        var firstFullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(first));
        var secondFullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(second));
        return string.Equals(firstFullPath, secondFullPath, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record TextErasingMethodOption(TextErasingMethod Value, string DisplayName);
public sealed record MaxTokensOption(int Value, string DisplayName);
