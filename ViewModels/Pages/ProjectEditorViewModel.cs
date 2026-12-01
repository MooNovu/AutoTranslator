using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Exception;
using AutoTranslator.Services.Implementations;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using AutoTranslator.ViewModels.Base;
using AutoTranslator.ViewModels.EditorModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SixLabors.ImageSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;
public partial class ProjectEditorViewModel(IServiceProvider sp) : ViewModelBase(sp)
{
    private readonly IChapterService _chapterService = sp.GetRequiredService<IChapterService>();
    private readonly IPageService _pageService = sp.GetRequiredService<IPageService>();
    private readonly IProjectService _projectService = sp.GetRequiredService<IProjectService>();
    private readonly IOcrResultStore _ocrResultStore = sp.GetRequiredService<IOcrResultStore>();
    private readonly ITranslationResultStore _translationResultStore = sp.GetRequiredService<ITranslationResultStore>();
    private readonly ITextEraseService _textEraseService = sp.GetRequiredService<ITextEraseService>();
    private readonly ITranslationOrchestrator _translationOrchestrator = sp.GetRequiredService<ITranslationOrchestrator>();

    private readonly IImageTextRenderer _imageTextRenderer = sp.GetRequiredService<IImageTextRenderer>();
    private readonly IErrorDialogService _errorDialogService = sp.GetRequiredService<IErrorDialogService>();
    private readonly ILocalizationService _localizationService = sp.GetRequiredService<ILocalizationService>();
    private readonly IFilePicker _filePicker = sp.GetRequiredService<IFilePicker>();
    private readonly ISettingsService _settingsService = sp.GetRequiredService<ISettingsService>();
    private readonly ILogger<ProjectEditorViewModel> _logger = sp.GetRequiredService<ILogger<ProjectEditorViewModel>>();
    private CancellationTokenSource? _translationCancellation;
    private EditorPosition? _savedPosition;
    private bool _isClosed;

    public Action? GoBack { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditContent), nameof(CanImportPages), nameof(CanStartTranslation))]
    [NotifyCanExecuteChangedFor(nameof(AddPagesCommand), nameof(DeleteChapterCommand), nameof(MovePageUpCommand), nameof(MovePageDownCommand))]
    private bool _isTranslating;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditContent), nameof(CanImportPages), nameof(CanStartTranslation), nameof(ImportPagesText))]
    [NotifyCanExecuteChangedFor(nameof(AddPagesCommand), nameof(DeleteChapterCommand), nameof(MovePageUpCommand), nameof(MovePageDownCommand))]
    private bool _isImportingPages;

    [ObservableProperty]
    private string? _importStatus;

    [ObservableProperty]
    private double _translationProgress;

    [ObservableProperty]
    private string _translationStatus = string.Empty;

    [ObservableProperty]
    private string? _translationFailure;

    [ObservableProperty]
    private string? _batchSummary;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPageTranslation), nameof(CanStartTranslation), nameof(TranslateActionText))]
    private bool _isRangeTranslation;

    [ObservableProperty]
    private int _ocrModeIndex = (int)PipelineStageMode.PreferCache;

    [ObservableProperty]
    private int _llmModeIndex = (int)PipelineStageMode.RunAgain;

    [ObservableProperty]
    private int _inpaintModeIndex = (int)PipelineStageMode.RunAgain;

    [ObservableProperty]
    private bool _reviewOcrOrder = true;

    [ObservableProperty]
    private PageStatus _currentViewMode = PageStatus.Original;

    public bool IsOriginalView => CurrentViewMode == PageStatus.Original;
    public bool IsCleanedView => CurrentViewMode == PageStatus.Cleaned;
    public bool IsDoneView => CurrentViewMode == PageStatus.Done;


    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenChapterFolderCommand))]
    private Project? _project;

    public ObservableCollection<ChapterInfo> Chapters { get; } = [];
    public ObservableCollection<PageInfo> Pages { get; } = [];
    public bool HasSelectedPage => SelectedPage is not null;
    public bool CanEditContent => !IsTranslating && !IsImportingPages;
    public bool CanImportPages => CanEditContent && SelectedChapter is not null;
    public bool IsPageTranslation => !IsRangeTranslation;
    public bool CanStartTranslation => CanEditContent && SelectedChapter is not null &&
        (IsRangeTranslation ? Pages.Count > 0 : SelectedPage?.OriginalImage is not null);
    public string ImportPagesText => _localizationService[IsImportingPages ? "Import_Pages_In_Progress" : "Import_Pages"];

    public string EmptyPreviewTitle => _localizationService[EmptyPreviewKey];
    public string EmptyPreviewHint => _localizationService[$"{EmptyPreviewKey}_Hint"];

    private string EmptyPreviewKey => (SelectedChapter, SelectedPage, CurrentViewMode) switch
    {
        (null, _, _) when Chapters.Count == 0 => "Editor_Create_First_Chapter",
        (null, _, _) => "Editor_Select_Chapter",
        (_, null, _) when Pages.Count == 0 => "Editor_Empty_Chapter",
        (_, null, _) => "Select_Page",
        (_, _, PageStatus.Cleaned) => "Editor_Cleaned_Unavailable",
        (_, _, PageStatus.Done) => "Editor_Translation_Unavailable",
        _ => "Editor_Original_Unavailable"
    };
    public string TranslateActionText => IsRangeTranslation
        ? _localizationService["Translation_Range_Choose"]
        : SelectedPage?.IsTranslated == true
            ? _localizationService["Retranslate_Page"]
            : _localizationService["Translate_Page"];

    [RelayCommand]
    private void SelectPageTranslation() => IsRangeTranslation = false;

    [RelayCommand]
    private void SelectRangeTranslation() => IsRangeTranslation = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImportPages), nameof(CanStartTranslation))]
    [NotifyCanExecuteChangedFor(nameof(OpenChapterFolderCommand), nameof(AddPagesCommand), nameof(DeleteChapterCommand))]
    private ChapterInfo? _selectedChapter;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MovePageUpCommand), nameof(MovePageDownCommand))]
    private PageInfo? _selectedPage;

    [ObservableProperty]
    private Bitmap? _currentImage;

    private bool CanOpenChapterFolder() => Project is not null && SelectedChapter is not null;

    [RelayCommand(CanExecute = nameof(CanOpenChapterFolder))]
    private async Task OpenChapterFolderAsync()
    {
        if (Project is not { FolderPath: not null } project || SelectedChapter is not { } chapter)
            return;

        try
        {
            var chapterFolder = ProjectHelper.FindChapterDirectory(project, chapter.Number);
            if (chapterFolder is null)
                throw new DirectoryNotFoundException(_localizationService["Chapter_Folder_Not_Found"]);

            Process.Start(new ProcessStartInfo(chapterFolder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, false);
        }
    }

    [RelayCommand]
    private void ShowOriginal()
    {
        CurrentViewMode = PageStatus.Original;
        UpdateCurrentImage();
    }

    [RelayCommand]
    private void ShowCleaned()
    {
        CurrentViewMode = PageStatus.Cleaned;
        UpdateCurrentImage();
    }

    [RelayCommand]
    private void ShowDone()
    {
        CurrentViewMode = PageStatus.Done;
        UpdateCurrentImage();
    }
    private void UpdateCurrentImage()
    {
        var previousImage = CurrentImage;
        var path = SelectedChapter is { } chapter && SelectedPage is { } page && Project is { } project
            ? _pageService.GetPageImagePath(project, chapter.Number, page.Number, CurrentViewMode)
            : null;
        CurrentImage = LoadBitmap(path);
        previousImage?.Dispose();
        NotifyEmptyPreviewChanged();
    }

    private Bitmap? LoadBitmap(string? path, bool thumbnail = false)
    {
        if (path is null)
            return null;

        try
        {
            using var stream = File.OpenRead(path);
            return thumbnail ? Bitmap.DecodeToWidth(stream, 152) : new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not load page image {Path}", path);
            return null;
        }
    }

    private void NotifyEmptyPreviewChanged()
    {
        OnPropertyChanged(nameof(EmptyPreviewTitle));
        OnPropertyChanged(nameof(EmptyPreviewHint));
    }

    [RelayCommand]
    private async Task TranslatePageAsync()
    {
        if (!CanStartTranslation || Project is not { } project || SelectedChapter is not { } chapter)
            return;

        var isBatch = IsRangeTranslation;
        PageInfo[] pages;
        if (isBatch)
        {
            if (GetDialogOwner() is not { } owner)
                return;

            var dialog = new PageRangeDialog(Pages.Count, _localizationService);
            var range = await dialog.ShowDialog<PageRangeDialog.Selection?>(owner);
            if (range is null || _isClosed)
                return;

            pages = Pages.Skip(range.First - 1).Take(range.Last - range.First + 1).ToArray();
        }
        else
        {
            pages = [SelectedPage!];
        }

        var chapterDirectory = ProjectHelper.FindChapterDirectory(project, chapter.Number);
        if (chapterDirectory is null)
        {
            TranslationFailure = _localizationService["Chapter_Folder_Not_Found"];
            return;
        }

        var contexts = pages.Select(page => new TranslationPipelineContext(
            project, chapter.Number, page,
            Path.Combine(chapterDirectory, ProjectHelper.FormatPageFile(page.Number, false)),
            (PipelineStageMode)OcrModeIndex, (PipelineStageMode)LlmModeIndex,
            (PipelineStageMode)InpaintModeIndex, ReviewOcrOrder, isBatch)).ToArray();
        TranslationFailure = null;
        BatchSummary = null;
        IsTranslating = true;
        using var cancellation = new CancellationTokenSource();
        _translationCancellation = cancellation;
        try
        {
            if (isBatch)
                await RunBatchTranslationAsync(contexts, cancellation.Token);
            else
                await RunSingleTranslationAsync(contexts[0], cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            _translationCancellation = null;
            ResetUiState();
        }
    }

    private async Task RunSingleTranslationAsync(TranslationPipelineContext context, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await PrepareOcrAsync(context, cancellationToken);
                if (await ReviewOcrAsync(context, null, cancellationToken) == OcrOrderDialog.ReviewResult.Continue)
                    await TranslateAndRenderAsync(context, cancellationToken);
                return;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (LlmException ex)
            {
                if (!_settingsService.Settings.ShowLlmErrorDetails ||
                    !await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, ex.CanRetry))
                {
                    TranslationFailure = _localizationService["Llm_Translation_Failed"];
                    return;
                }
            }
            catch (ServiceException ex)
            {
                if (!await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, ex.CanRetry))
                    return;
            }
            catch (Exception ex)
            {
                if (!await _errorDialogService.ShowAsync(_localizationService["Error_Unknown_Message"], ex.Message, true))
                    return;
            }

            TranslationStatus = _localizationService["Translation_Status_Retrying"];
        }
    }

    private static Window? GetDialogOwner() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    [RelayCommand]
    private void CancelTranslation()
    {
        if (!IsTranslating || _translationCancellation is null)
            return;

        TranslationStatus = _localizationService["Translation_Status_Canceling"];
        _translationCancellation.Cancel();
    }

    [RelayCommand]
    private void BackToProjects()
    {
        if (IsImportingPages)
            return;

        _translationCancellation?.Cancel();
        SaveEditorPosition();
        GoBack?.Invoke();
    }

    [RelayCommand]
    private async Task DeleteSelectedPageAsync()
    {
        if (!CanEditContent || Project is not { } project ||
            SelectedChapter is not { } chapter || SelectedPage is not { } page)
            return;

        if (!await ConfirmationDialog.ShowAsync(this, _localizationService["Delete_Page_Title"],
                string.Format(_localizationService["Delete_Page_Confirmation"], page.Position)))
            return;

        var pageIndex = Pages.IndexOf(page);

        try
        {
            await _pageService.DeletePageAsync(project, chapter.Number, page.Number);
            SelectedPage = null;
            Pages.Remove(page);
            page.OriginalImage?.Dispose();
            page.TranslatedImage?.Dispose();
            UpdatePagePositions();
            chapter.PageCount = Pages.Count;

            CurrentViewMode = PageStatus.Original;
            SelectedPage = Pages.Count == 0
                ? null
                : Pages[Math.Min(pageIndex, Pages.Count - 1)];
            NotifyEmptyPreviewChanged();
            await _projectService.SaveProjectAsync(project);
        }
        catch (Exception ex)
        {
            await _errorDialogService.ShowAsync(
                _localizationService["Error_Title"],
                ex.Message,
                false);
        }
    }
    private void ResetUiState()
    {
        IsTranslating = false;
        TranslationProgress = 0;
        TranslationStatus = string.Empty;
    }
    private void RenderResult(int chapterNumber, int pageNumber)
    {
        if (SelectedChapter == null || SelectedChapter.Number != chapterNumber) return;

        UpdatePage(chapterNumber, pageNumber);
        OnPropertyChanged(nameof(TranslateActionText));

        if (SelectedPage?.Number != pageNumber) return;

        CurrentViewMode = PageStatus.Done;

        SelectedPage = Pages.FirstOrDefault(p => p.Number == pageNumber);

        UpdateCurrentImage();
    }

    private async Task PrepareOcrAsync(
        TranslationPipelineContext context,
        CancellationToken cancellationToken)
    {
        if (context.Blocks is null)
        {
            ReportPageProgress(context, "Translation_Status_Loading_Ocr", 10);
            if (context.OcrMode != PipelineStageMode.RunAgain)
            {
                context.Blocks = await _ocrResultStore.LoadAsync(
                    context.ImagePath,
                    context.Project.SourceLanguage,
                    cancellationToken);
            }

            if (context.OcrMode == PipelineStageMode.CacheOnly && context.Blocks is null)
            {
                throw new ServiceException(
                    _localizationService["Pipeline_Error_Ocr_Cache_Missing"]);
            }

            if (context.Blocks is null)
            {
                ReportPageProgress(context, "Translation_Status_Recognizing_Text", 10);
                context.Blocks = await _translationOrchestrator.RunOcrAsync(
                    context.ImagePath,
                    context.Project.SourceLanguage,
                    cancellationToken);
                context.IsOcrGenerated = true;
            }
        }

        if (context.IsBatch && context.IsOcrGenerated && !context.IsOcrSaved)
            await SaveOcrAsync(context, cancellationToken);
    }

    private async Task<OcrOrderDialog.ReviewResult> ReviewOcrAsync(
        TranslationPipelineContext context,
        string? batchPageLabel,
        CancellationToken cancellationToken)
    {
        if (context.IsOrderProcessed)
            return OcrOrderDialog.ReviewResult.Continue;

        if (context.ReviewOcrOrder && !context.IsOrderReviewed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (GetDialogOwner() is not { } owner)
                return OcrOrderDialog.ReviewResult.Stop;

            ReportPageProgress(context, "Translation_Status_Ordering", 25);
            var orderViewModel = new OcrOrderDialogViewModel(context.ImagePath, context.Blocks!, _localizationService)
            {
                BatchPageLabel = batchPageLabel
            };
            var dialog = new OcrOrderDialog { DataContext = orderViewModel };
            var result = await ShowCancelableDialogAsync<OcrOrderDialog.ReviewResult>(dialog, owner, cancellationToken);
            if (result != OcrOrderDialog.ReviewResult.Continue)
                return result;

            context.Blocks = orderViewModel.GetOrderedBlocks();
            context.IsOrderReviewed = true;
            context.IsOcrSaved = false;
        }

        if (!context.IsOcrSaved && (context.IsOcrGenerated || context.IsOrderReviewed))
            await SaveOcrAsync(context, cancellationToken);

        context.Blocks = context.Blocks!.Where(block => block.IsEnabled).ToList();
        context.IsOrderProcessed = true;
        return OcrOrderDialog.ReviewResult.Continue;
    }

    private async Task SaveOcrAsync(TranslationPipelineContext context, CancellationToken cancellationToken)
    {
        ReportPageProgress(context, "Translation_Status_Saving_Ocr", 25);
        await _ocrResultStore.SaveAsync(context.ImagePath, context.Project.SourceLanguage, context.Blocks!, cancellationToken);
        context.IsOcrSaved = true;
    }

    private async Task TranslateAndRenderAsync(TranslationPipelineContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var blocks = context.Blocks!;

        if (context.Translation is null && blocks.Count == 0)
        {
            context.Translation = new TranslationResult();
        }

        if (context.Translation is null && context.LlmMode != PipelineStageMode.RunAgain)
        {
            ReportPageProgress(context, "Translation_Status_Loading_Translation", 45);
            var translatedBlocks = await _translationResultStore.LoadAsync(
                context.ImagePath,
                context.Project.SourceLanguage,
                context.Project.TargetLanguage,
                blocks,
                cancellationToken);

            if (translatedBlocks is null && context.LlmMode == PipelineStageMode.CacheOnly)
            {
                throw new ServiceException(
                    _localizationService["Pipeline_Error_Translation_Cache_Missing"]);
            }

            if (translatedBlocks is not null)
            {
                context.Translation = new TranslationResult
                {
                    Blocks = translatedBlocks
                };
            }
        }

        if (context.Translation is null)
        {
            ReportPageProgress(context, "Translation_Status_Translating_Text", 45);
            context.Translation = await _translationOrchestrator.TranslateBlocksAsync(
                blocks,
                context.Project.SourceLanguage,
                context.Project.TargetLanguage,
                context.Project.TranslationDictionary,
                context.LlmCheckpoint,
                cancellationToken);
            context.IsTranslationGenerated = true;
        }

        if (context.IsTranslationGenerated && !context.IsTranslationSaved)
        {
            await _translationResultStore.SaveAsync(
                context.ImagePath,
                context.Project.SourceLanguage,
                context.Project.TargetLanguage,
                blocks,
                context.Translation.Blocks,
                cancellationToken);
            context.IsTranslationSaved = true;
        }

        var cachedCleanedPath = Path.Combine(
            Path.GetDirectoryName(context.ImagePath)!,
            ProjectHelper.FromOrigToCleaned(Path.GetFileName(context.ImagePath)));
        if (context.CleanedPath is null &&
            context.InpaintMode != PipelineStageMode.RunAgain &&
            File.Exists(cachedCleanedPath))
        {
            context.CleanedPath = cachedCleanedPath;
        }

        if (context.CleanedPath is null && context.InpaintMode == PipelineStageMode.CacheOnly)
        {
            throw new ServiceException(
                _localizationService["Pipeline_Error_Inpaint_Cache_Missing"]);
        }

        if (context.CleanedPath is null)
        {
            ReportPageProgress(context, "Translation_Status_Erasing_Text", 75);
            context.CleanedPath = await _textEraseService.EraseTextAsync(
                context.ImagePath,
                blocks,
                cancellationToken);
        }

        var donePath = Path.Combine(
            Path.GetDirectoryName(context.ImagePath)!,
            ProjectHelper.FromOrigToDone(Path.GetFileName(context.ImagePath)));
        if (!context.IsRendered)
        {
            ReportPageProgress(context, "Translation_Status_Saving_Result", 95);
            var temporaryPath = $"{donePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                await _imageTextRenderer.DrawTextBlocksAsync(
                    context.CleanedPath, temporaryPath, context.Translation.Blocks,
                    context.Project.FontFileName, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporaryPath, donePath, overwrite: true);
                context.IsRendered = true;
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        if (context.IsTranslationGenerated && context.Translation.DictionaryUpdate.Count > 0)
        {
            var dictionary = new Dictionary<string, string>(
                context.Project.TranslationDictionary, context.Project.TranslationDictionary.Comparer);
            ApplyDictionaryUpdate(dictionary, context.Translation.DictionaryUpdate);
            await SaveDictionaryAsync(context.Project, dictionary);
        }
        else
        {
            await _projectService.SaveProjectAsync(context.Project);
        }

        RenderResult(context.ChapterNumber, context.Page.Number);
        ReportPageProgress(context, "Translation_Status_Completed", 100);
    }

    private void ReportPageProgress(TranslationPipelineContext context, string statusKey, double progress)
    {
        if (context.IsBatch)
            return;

        TranslationStatus = _localizationService[statusKey];
        TranslationProgress = progress;
    }

    private static async Task<TResult> ShowCancelableDialogAsync<TResult>(
        Window dialog, Window owner, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var registration = cancellationToken.Register(() => Dispatcher.UIThread.Post(() =>
        {
            if (dialog.IsVisible)
                dialog.Close();
        }));
        var result = await dialog.ShowDialog<TResult>(owner);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static void ApplyDictionaryUpdate(
        Dictionary<string, string> dictionary,
        IReadOnlyDictionary<string, string> update)
    {
        foreach (var pair in update)
        {
            var existingKey = dictionary.Keys.FirstOrDefault(key =>
                string.Equals(key, pair.Key, StringComparison.OrdinalIgnoreCase));

            dictionary[existingKey ?? pair.Key] = pair.Value;
        }
    }
    private sealed class TranslationPipelineContext(
        Project project,
        int chapterNumber,
        PageInfo page,
        string imagePath,
        PipelineStageMode ocrMode,
        PipelineStageMode llmMode,
        PipelineStageMode inpaintMode,
        bool reviewOcrOrder,
        bool isBatch)
    {
        public Project Project { get; } = project;
        public int ChapterNumber { get; } = chapterNumber;
        public PageInfo Page { get; } = page;
        public string ImagePath { get; } = imagePath;
        public PipelineStageMode OcrMode { get; } = ocrMode;
        public PipelineStageMode LlmMode { get; } = llmMode;
        public PipelineStageMode InpaintMode { get; } = inpaintMode;
        public bool ReviewOcrOrder { get; } = reviewOcrOrder;
        public bool IsBatch { get; } = isBatch;
        public List<MergedBlock>? Blocks { get; set; }
        public bool IsOcrGenerated { get; set; }
        public bool IsOcrSaved { get; set; }
        public bool IsOrderReviewed { get; set; }
        public bool IsOrderProcessed { get; set; }
        public LlmTranslationCheckpoint LlmCheckpoint { get; } = new();
        public TranslationResult? Translation { get; set; }
        public bool IsTranslationGenerated { get; set; }
        public bool IsTranslationSaved { get; set; }
        public string? CleanedPath { get; set; }
        public bool IsRendered { get; set; }
    }

    public void LoadProject(Project project)
    {
        Project = project;
        _savedPosition = ReadEditorPosition();
        LoadChapters(_savedPosition?.ChapterNumber, _savedPosition?.PageNumber);
    }

    public void CloseEditor()
    {
        if (_isClosed)
            return;

        _isClosed = true;
        _translationCancellation?.Cancel();
        SaveEditorPosition();
        ClearPages();
    }

    private void SaveEditorPosition()
    {
        try
        {
            if (Project?.FolderPath is not { } folder)
                return;

            var position = SelectedChapter is { } chapter
                ? new EditorPosition(chapter.Number, SelectedPage?.Number)
                : null;
            if (position == _savedPosition)
                return;

            var path = Path.Combine(folder, ".editor-position.json");
            if (position is null)
            {
                File.Delete(path);
                _savedPosition = null;
                return;
            }

            var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(position));
                File.Move(temporaryPath, path, overwrite: true);
                _savedPosition = position;
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not save the editor position");
        }
    }

    private EditorPosition? ReadEditorPosition()
    {
        if (Project?.FolderPath is not { } folder)
            return null;

        try
        {
            var path = Path.Combine(folder, ".editor-position.json");
            if (!File.Exists(path))
                return null;

            return JsonSerializer.Deserialize<EditorPosition>(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Could not read the editor position");
            return null;
        }
    }

    private sealed record EditorPosition(int ChapterNumber, int? PageNumber);

    private void LoadChapters(int? chapterNumber = null, int? pageNumber = null)
    {
        chapterNumber ??= SelectedChapter?.Number;
        pageNumber ??= SelectedPage?.Number;
        var chapters = _chapterService.GetAllChapters(Project!);

        SelectedChapter = null;
        Chapters.Clear();
        foreach (var ch in chapters)
            Chapters.Add(ch);

        SelectedChapter = Chapters.FirstOrDefault(chapter => chapter.Number == chapterNumber)
            ?? Chapters.FirstOrDefault();
        if (SelectedChapter?.Number == chapterNumber && pageNumber is not null)
            SelectedPage = Pages.FirstOrDefault(page => page.Number == pageNumber) ?? SelectedPage;
        NotifyEmptyPreviewChanged();
    }

    [RelayCommand]
    private async Task CreateChapterAsync()
    {
        if (!CanEditContent || Project is not { } project)
            return;

        var dialog = new CreateChapterDialog
        {
            DataContext = new CreateChapterDialogViewModel()
        };

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner == null) return;

        await dialog.ShowDialog<bool?>(owner);

        if (dialog.DataContext is not CreateChapterDialogViewModel vm) return;
        if (!vm.IsConfirmed || string.IsNullOrWhiteSpace(vm.ChapterName)) return;

        var nextNumber = Chapters.Count == 0 ? 1 : Chapters.Max(c => c.Number) + 1;

        try
        {
            await _chapterService.CreateChapterAsync(project, nextNumber, vm.ChapterName);
            LoadChapters(nextNumber);
            await _projectService.SaveProjectAsync(project);
        }
        catch (Exception ex)
        {
            await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, false);
        }
    }

    private bool CanDeleteChapter() => CanEditContent && SelectedChapter is not null;

    [RelayCommand(CanExecute = nameof(CanDeleteChapter))]
    private async Task DeleteChapterAsync()
    {
        if (!CanDeleteChapter() || Project is not { } project || SelectedChapter is not { } chapter)
            return;

        if (!await ConfirmationDialog.ShowAsync(this, _localizationService["Delete_Chapter"],
                string.Format(_localizationService["Delete_Chapter_Confirmation"], chapter.Name, chapter.PageCount)))
            return;

        try
        {
            var next = Chapters.FirstOrDefault(item => item.Number > chapter.Number)
                ?? Chapters.LastOrDefault(item => item.Number < chapter.Number);
            await _chapterService.DeleteChapterAsync(project, chapter.Number);
            LoadChapters(next?.Number);
            await _projectService.SaveProjectAsync(project);
        }
        catch (Exception ex)
        {
            await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, false);
        }
    }

    private bool CanAddPages() => CanImportPages;

    [RelayCommand(CanExecute = nameof(CanAddPages))]
    private async Task AddPagesAsync()
    {
        try
        {
            var files = await _filePicker.PickPageImagesAsync(_localizationService["Import_Pages"]);
            await ImportPagesAsync(files);
        }
        catch (Exception ex)
        {
            await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, false);
        }
    }

    public async Task ImportPagesAsync(IReadOnlyList<string> files)
    {
        if (!CanImportPages || Project is not { } project || SelectedChapter is not { } chapter || files.Count == 0)
            return;

        var previousPage = SelectedPage?.Number;
        var importedCount = 0;
        var errors = new List<string>();
        IsImportingPages = true;
        ImportStatus = null;
        try
        {
            var firstPage = _pageService.GetNextPageNumber(project, chapter.Number);
            foreach (var path in files)
            {
                try
                {
                    await using var stream = File.OpenRead(path);
                    await _pageService.AddPageAsync(project, chapter.Number, firstPage + importedCount, stream);
                    importedCount++;
                }
                catch (Exception ex) when (ex is UnknownImageFormatException or InvalidImageContentException)
                {
                    errors.Add(string.Format(_localizationService["Import_Page_Invalid_Format"], Path.GetFileName(path)));
                }
                catch (Exception ex)
                {
                    errors.Add($"{Path.GetFileName(path)} — {ex.Message}");
                }
            }

            if (importedCount > 0)
            {
                LoadPages(chapter, previousPage ?? firstPage);
                await _projectService.SaveProjectAsync(project);
            }
        }
        catch (Exception ex)
        {
            errors.Add(ex.Message);
        }
        finally
        {
            IsImportingPages = false;
        }

        ImportStatus = string.Format(_localizationService["Import_Pages_Result"], importedCount, files.Count);
        if (errors.Count > 0)
            await _errorDialogService.ShowAsync(_localizationService["Import_Pages"], string.Join(Environment.NewLine, errors), false);
    }

    private void LoadPages(ChapterInfo chapter, int? preferredPage = null)
    {
        ClearPages();
        var chapterNumber = chapter.Number;
        var pages = _pageService.GetPages(Project!, chapterNumber);

        foreach (var p in pages)
        {
            PageInfo info = new(p.Number, p.IsTranslated);

            string? originalPath = _pageService.GetPageImagePath(
                Project!, chapterNumber, p.Number, PageStatus.Original);

            info.OriginalImage = LoadBitmap(originalPath, thumbnail: true);

            if (p.IsTranslated)
            {
                string? translatedPath = _pageService.GetPageImagePath(
                    Project!, chapterNumber, p.Number, PageStatus.Done);

                info.TranslatedImage = LoadBitmap(translatedPath, thumbnail: true);
            }

            Pages.Add(info);
        }
        UpdatePagePositions();
        chapter.PageCount = Pages.Count;
        SelectedPage = Pages.FirstOrDefault(page => page.Number == preferredPage) ?? Pages.FirstOrDefault();
        NotifyEmptyPreviewChanged();
    }
    private void UpdatePage(int chapterNumber, int pageNumber)
    {
        PageInfo? pageToUpdate = Pages.FirstOrDefault(p => p.Number == pageNumber);

        if (pageToUpdate == null) return;


        string? translatedPath = _pageService.GetPageImagePath(
            Project!, chapterNumber, pageToUpdate.Number, PageStatus.Done);

        if (translatedPath != null && File.Exists(translatedPath))
        {
            var previous = pageToUpdate.TranslatedImage;
            pageToUpdate.TranslatedImage = LoadBitmap(translatedPath, thumbnail: true);
            previous?.Dispose();
            pageToUpdate.IsTranslated = true;
        }
    }
    private void ClearPages()
    {
        SelectedPage = null;
        foreach (var page in Pages)
        {
            page.OriginalImage?.Dispose();
            page.TranslatedImage?.Dispose();
        }
        Pages.Clear();
        UpdatePagePositions();
    }
    partial void OnSelectedPageChanged(PageInfo? value)
    {
        TranslationFailure = null;
        OnPropertyChanged(nameof(HasSelectedPage));
        OnPropertyChanged(nameof(CanStartTranslation));
        OnPropertyChanged(nameof(TranslateActionText));
        UpdateCurrentImage();
    }
    partial void OnCurrentViewModeChanged(PageStatus value)
    {
        OnPropertyChanged(nameof(IsOriginalView));
        OnPropertyChanged(nameof(IsCleanedView));
        OnPropertyChanged(nameof(IsDoneView));
        NotifyEmptyPreviewChanged();
    }
    partial void OnSelectedChapterChanged(ChapterInfo? value)
    {
        ImportStatus = null;
        BatchSummary = null;
        CurrentViewMode = PageStatus.Original;
        if (value is not null)
            LoadPages(value);
        else
        {
            ClearPages();
            NotifyEmptyPreviewChanged();
        }
    }
    [RelayCommand]
    private void Refresh()
    {
        if (Project != null)
            LoadChapters();
    }
}
