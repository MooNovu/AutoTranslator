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
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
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
    private MaxTokensOption _selectedMaxTokensOption = null!;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFont))]
    private FontLibraryItem? _selectedFont;

    [ObservableProperty]
    private string? _fontStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpenCvTextErasingSelected))]
    private TextErasingMethodOption _selectedTextErasingMethod = null!;

    [ObservableProperty]
    private decimal _inpaintingMaskPadding;

    [ObservableProperty]
    private decimal _inpaintingRadius;

    [ObservableProperty]
    private string? _connectionStatus;

    [ObservableProperty]
    private LlmConnectionPreset? _selectedLlmPreset;

    [ObservableProperty]
    private string _llmPresetName = string.Empty;

    private bool _updatingPreset;
    private int _connectionRevision;
    private int _pendingConnectionChecks;
    public ObservableCollection<LlmConnectionPreset> LlmPresets { get; } = [];

    public IEnumerable<Language> AvailableLanguages { get; } = Enum.GetValues<Language>();
    public IEnumerable<OcrProvider> AvailableOcrProviders { get; } = Enum.GetValues<OcrProvider>();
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
    private readonly IFontLibraryService _fontLibraryService;
    private readonly IFilePicker _filePicker;

    public SettingsViewModel(IServiceProvider sp) : base(sp)
    {
        _settingsService = sp.GetRequiredService<ISettingsService>();
        _localizationService = sp.GetRequiredService<ILocalizationService>();
        _folderPicker = sp.GetRequiredService<IFolderPicker>();
        _llmServiceFactory = sp.GetRequiredService<ILlmServiceFactory>();
        _fontLibraryService = sp.GetRequiredService<IFontLibraryService>();
        _filePicker = sp.GetRequiredService<IFilePicker>();

        Title = _localizationService["Settings"];

        var settings = _settingsService.Settings;
        ProjectsFolder = settings.ProjectFolder;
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
        ResetMaxTokenOptions(settings.Llm.MaxTokens);
        RefreshFonts(settings.DefaultFontFileName);
        InpaintingMaskPadding = settings.TextErasing.MaskPadding;
        InpaintingRadius = settings.TextErasing.InpaintRadius;
        ResetTextErasingMethodOptions(settings.TextErasing.Method);

        if (!string.IsNullOrWhiteSpace(LlmModel))
            AvailableLlmModels.Add(LlmModel);

        foreach (var preset in settings.LlmConnectionPresets)
            LlmPresets.Add(preset);
        _updatingPreset = true;
        SelectedLlmPreset = FindPreset(LlmBaseUrl, LlmApiKey);
        LlmPresetName = SelectedLlmPreset?.Name ?? string.Empty;
        if (SelectedLlmPreset is { } selectedPreset)
        {
            AvailableLlmModels.Clear();
            LlmModel = selectedPreset.Model;
            if (!string.IsNullOrWhiteSpace(LlmModel))
                AvailableLlmModels.Add(LlmModel);
        }
        _updatingPreset = false;
    }

    public override async Task OnNavigatedToAsync()
    {
        if (SelectedLlmPreset is not null)
            await TestLlmConnectionAsync();
    }

    public override Task OnNavigatedFromAsync()
    {
        _connectionRevision++;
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
        LlmPresetName = value.Name;
        _updatingPreset = false;
        _ = TestLlmConnectionAsync();
    }

    partial void OnLlmModelChanged(string value)
    {
        if (_updatingPreset || string.IsNullOrWhiteSpace(value) ||
            !AvailableLlmModels.Contains(value))
            return;

        var preset = FindPreset(LlmBaseUrl, LlmApiKey);
        if (preset is null || preset.Model == value)
            return;

        preset.Model = value;
        _ = SavePresetsAsync();
    }

    private async Task SavePresetsAsync()
    {
        try
        {
            await _settingsService.SaveAsync();
        }
        catch (Exception ex)
        {
            ConnectionStatus = Loc("Llm_Preset_Save_Error", ex.Message);
        }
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
    private async Task DeleteLlmPresetAsync()
    {
        if (SelectedLlmPreset is not { } preset)
            return;

        NewLlmConnection();
        LlmPresets.Remove(preset);
        _settingsService.Settings.LlmConnectionPresets.Remove(preset);
        await SavePresetsAsync();
    }

    private async Task StoreVerifiedPresetAsync(LlmConnectionSettings connection)
    {
        var previous = FindPreset(connection.BaseUrl, connection.ApiKey);
        var preset = new LlmConnectionPreset
        {
            Name = string.IsNullOrWhiteSpace(LlmPresetName)
                ? new Uri(connection.BaseUrl).Authority + new Uri(connection.BaseUrl).AbsolutePath.TrimEnd('/')
                : LlmPresetName.Trim(),
            BaseUrl = connection.BaseUrl,
            ApiKey = connection.ApiKey,
            Model = string.IsNullOrWhiteSpace(LlmModel) ? previous?.Model ?? string.Empty : LlmModel
        };

        _updatingPreset = true;
        if (previous is not null)
        {
            LlmPresets[LlmPresets.IndexOf(previous)] = preset;
            var saved = _settingsService.Settings.LlmConnectionPresets;
            saved[saved.IndexOf(previous)] = preset;
        }
        else
        {
            LlmPresets.Add(preset);
            _settingsService.Settings.LlmConnectionPresets.Add(preset);
        }
        SelectedLlmPreset = preset;
        LlmPresetName = preset.Name;
        _updatingPreset = false;
        await SavePresetsAsync();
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
        _connectionRevision++;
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
            var selectedProjectsFolder = string.IsNullOrWhiteSpace(ProjectsFolder)
                ? ApplicationPaths.DefaultProjectsDirectory
                : Path.GetFullPath(ProjectsFolder.Trim());
            settings.ProjectsFolder = PathsEqual(
                selectedProjectsFolder,
                ApplicationPaths.DefaultProjectsDirectory)
                ? null
                : selectedProjectsFolder;
            settings.InterfaceLanguage = InterfaceLanguage;
            settings.DefaultFontFileName = SelectedFont?.FileName;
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

        _pendingConnectionChecks++;
        IsBusy = true;
        var revision = ++_connectionRevision;
        var savedModel = string.IsNullOrWhiteSpace(LlmModel)
            ? FindPreset(settings.Connection.BaseUrl, settings.Connection.ApiKey)?.Model ?? string.Empty
            : LlmModel;
        ConnectionStatus = _localizationService["Llm_Connection_Checking"];

        _updatingPreset = true;
        // Reset the bound selection before replacing items so restoring the same
        // model raises PropertyChanged and selects it in the ComboBox again.
        LlmModel = string.Empty;
        AvailableLlmModels.Clear();
        _updatingPreset = false;

        try
        {
            var service = _llmServiceFactory.Create(settings);
            var models = await service.GetAvailableModelsAsync();
            if (revision != _connectionRevision)
                return;

            _updatingPreset = true;
            AvailableLlmModels.Clear();
            foreach (var model in models)
                AvailableLlmModels.Add(model);

            LlmModel = AvailableLlmModels.Contains(savedModel)
                ? savedModel
                : AvailableLlmModels.Count > 0
                    ? AvailableLlmModels[0]
                    : string.Empty;
            _updatingPreset = false;

            ConnectionStatus = models.Count == 0
                ? _localizationService["Llm_Connection_Success_No_Models"]
                : Loc("Llm_Connection_Success", models.Count);
            await StoreVerifiedPresetAsync(settings.Connection);
        }
        catch (ServiceException ex)
        {
            if (revision == _connectionRevision)
                ConnectionStatus = ex.Message;
        }
        catch (Exception ex)
        {
            if (revision == _connectionRevision)
                ConnectionStatus = Loc("Llm_Error_Connection_Check", ex.Message);
        }
        finally
        {
            IsBusy = --_pendingConnectionChecks > 0;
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
            ProjectsFolder = folder;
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

    private static bool PathsEqual(string first, string second)
    {
        var firstFullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(first));
        var secondFullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(second));
        return string.Equals(firstFullPath, secondFullPath, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record TextErasingMethodOption(TextErasingMethod Value, string DisplayName);
public sealed record MaxTokensOption(int Value, string DisplayName);
