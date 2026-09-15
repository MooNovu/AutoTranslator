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
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    private readonly IWindowService _windowService = sp.GetRequiredService<IWindowService>();
    private readonly ITextEraseService _textEraseService = sp.GetRequiredService<ITextEraseService>();
    private readonly ITranslationOrchestrator _translationOrchestrator = sp.GetRequiredService<ITranslationOrchestrator>();

    private readonly IImageTextRenderer _imageTextRenderer = sp.GetRequiredService<IImageTextRenderer>();
    private readonly IErrorDialogService _errorDialogService = sp.GetRequiredService<IErrorDialogService>();
    private readonly ILocalizationService _localizationService = sp.GetRequiredService<ILocalizationService>();
    private CancellationTokenSource? _translationCancellation;

    [ObservableProperty]
    private bool _isTranslating;

    [ObservableProperty]
    private double _translationProgress;

    [ObservableProperty]
    private string _translationStatus = string.Empty;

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
    public string TranslateActionText => SelectedPage?.IsTranslated == true
            ? _localizationService["Retranslate_Page"]
            : _localizationService["Translate_Page"];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenChapterFolderCommand))]
    private ChapterInfo? _selectedChapter;

    [ObservableProperty]
    private PageInfo? _selectedPage;

    [ObservableProperty]
    private Bitmap? _currentImage;

    private bool CanOpenChapterFolder() => Project is not null && SelectedChapter is not null;

    [RelayCommand(CanExecute = nameof(CanOpenChapterFolder))]
    private async Task OpenChapterFolderAsync()
    {
        if (Project?.FolderPath is not { } projectFolder || SelectedChapter is null)
            return;

        try
        {
            var chapterFolder = Directory.EnumerateDirectories(projectFolder)
                .FirstOrDefault(directory =>
                    int.TryParse(Path.GetFileName(directory).Split(ProjectHelper.ChapterSeparator)[0], out var number)
                    && number == SelectedChapter.Number);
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
        CurrentImage?.Dispose();
        if (SelectedPage == null || SelectedChapter == null)
        {
            CurrentImage = null;
            return;
        }

        string? path = CurrentViewMode switch
        {
            PageStatus.Original =>
                _pageService.GetPageImagePath(Project!,
                    SelectedChapter.Number,
                    SelectedPage.Number,
                    PageStatus.Original),

            PageStatus.Cleaned =>
                _pageService.GetPageImagePath(Project!,
                    SelectedChapter.Number,
                    SelectedPage.Number, 
                    PageStatus.Cleaned),

            PageStatus.Done =>
                _pageService.GetPageImagePath(Project!,
                    SelectedChapter.Number,
                    SelectedPage.Number, 
                    PageStatus.Done),

            _ => null
        };

        if (path != null && File.Exists(path))
            CurrentImage = new Bitmap(path);
        else
            CurrentImage = null;
    }

    [RelayCommand]
    private async Task TranslatePageAsync()
    {
        if (!CanTranslate() || IsTranslating)
            return;

        var context = CreatePipelineContext();
        if (context is null)
            return;

        IsTranslating = true;
        _translationCancellation = new CancellationTokenSource();

        try
        {
            while (true)
            {
                try
                {
                    await ExecuteTranslationAsync(context, _translationCancellation.Token);
                    break;
                }
                catch (OperationCanceledException) when (_translationCancellation.IsCancellationRequested)
                {
                    break;
                }
                catch (ServiceException ex)
                {
                    if (!await _errorDialogService.ShowAsync(
                            _localizationService["Error_Title"],
                            ex.Message,
                            ex.CanRetry))
                    {
                        break;
                    }

                    TranslationStatus = _localizationService["Translation_Status_Retrying"];
                }
                catch (Exception ex)
                {
                    if (!await _errorDialogService.ShowAsync(
                            _localizationService["Error_Unknown_Message"],
                            ex.Message,
                            true))
                    {
                        break;
                    }

                    TranslationStatus = _localizationService["Translation_Status_Retrying"];
                }
            }
        }
        finally
        {
            _translationCancellation.Dispose();
            _translationCancellation = null;
            ResetUiState();
        }
    }

    [RelayCommand]
    private void CancelTranslation()
    {
        if (!IsTranslating || _translationCancellation is null)
            return;

        TranslationStatus = _localizationService["Translation_Status_Canceling"];
        _translationCancellation.Cancel();
    }

    [RelayCommand]
    private async Task BackToProjectsAsync()
    {
        _translationCancellation?.Cancel();
        await _windowService.ReturnToProjectsAsync(this);
    }

    [RelayCommand]
    private async Task DeleteSelectedPageAsync()
    {
        if (IsTranslating || Project is null || SelectedChapter is null || SelectedPage is null)
            return;

        var dialog = new ConfirmationDialog
        {
            DataContext = new ConfirmationDialogViewModel(
                _localizationService["Delete_Page_Title"],
                string.Format(_localizationService["Delete_Page_Confirmation"], SelectedPage.Number))
        };

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?
            .Windows.FirstOrDefault(window => window.DataContext == this);
        if (owner is null || !await dialog.ShowDialog<bool>(owner))
            return;

        var page = SelectedPage;
        var pageIndex = Pages.IndexOf(page);

        try
        {
            await _pageService.DeletePageAsync(Project, SelectedChapter.Number, page.Number);
            await _projectService.SaveProjectAsync(Project);

            CurrentImage?.Dispose();
            CurrentImage = null;
            page.OriginalImage?.Dispose();
            page.TranslatedImage?.Dispose();
            Pages.Remove(page);

            CurrentViewMode = PageStatus.Original;
            SelectedPage = Pages.Count == 0
                ? null
                : Pages[Math.Min(pageIndex, Pages.Count - 1)];
        }
        catch (Exception ex)
        {
            LoadPages(SelectedChapter.Number);
            await _errorDialogService.ShowAsync(
                _localizationService["Error_Title"],
                ex.Message,
                false);
        }
    }
    private bool CanTranslate()
    {
        if (Project == null || SelectedChapter == null || SelectedPage == null)
            return false;
        return true;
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

    private TranslationPipelineContext? CreatePipelineContext()
    {
        if (!CanTranslate())
            return null;

        var chapterNumber = SelectedChapter!.Number;
        var pageNumber = SelectedPage!.Number;
        var imagePath = _pageService.GetPageImagePath(
            Project!,
            chapterNumber,
            pageNumber,
            PageStatus.Original);

        return imagePath is null
            ? null
            : new TranslationPipelineContext(
                Project!,
                chapterNumber,
                pageNumber,
                imagePath,
                (PipelineStageMode)OcrModeIndex,
                (PipelineStageMode)LlmModeIndex,
                (PipelineStageMode)InpaintModeIndex,
                ReviewOcrOrder);
    }

    private async Task ExecuteTranslationAsync(
        TranslationPipelineContext context,
        CancellationToken cancellationToken)
    {
        if (context.Blocks is null)
        {
            TranslationStatus = _localizationService["Translation_Status_Loading_Ocr"];
            TranslationProgress = 10;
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
                TranslationStatus = _localizationService["Translation_Status_Recognizing_Text"];
                context.Blocks = await _translationOrchestrator.RunOcrAsync(
                    context.ImagePath,
                    context.Project.SourceLanguage,
                    cancellationToken);
                context.IsOcrGenerated = true;
            }
        }

        if (!context.IsOrderProcessed)
        {
            if (context.ReviewOcrOrder)
            {
                TranslationStatus = _localizationService["Translation_Status_Ordering"];
                TranslationProgress = 25;
                var orderViewModel = new OcrOrderDialogViewModel(
                    context.ImagePath,
                    context.Blocks,
                    _localizationService);
                var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?
                    .Windows.FirstOrDefault(window => window.DataContext == this);
                if (owner is null)
                    return;

                var dialog = new OcrOrderDialog { DataContext = orderViewModel };
                if (!await dialog.ShowDialog<bool>(owner))
                    return;

                context.Blocks = orderViewModel.GetOrderedBlocks();
                context.ShouldSaveOcr = true;
            }

            if (context.IsOcrGenerated || context.ShouldSaveOcr)
            {
                TranslationStatus = _localizationService["Translation_Status_Saving_Ocr"];
                await _ocrResultStore.SaveAsync(
                    context.ImagePath,
                    context.Project.SourceLanguage,
                    context.Blocks,
                    cancellationToken);
            }

            context.Blocks = context.Blocks.Where(block => block.IsEnabled).ToList();
            context.IsOrderProcessed = true;
        }

        TranslationProgress = 30;

        if (context.Translation is null && context.Blocks.Count == 0)
        {
            context.Translation = new TranslationResult();
        }

        if (context.Translation is null && context.LlmMode != PipelineStageMode.RunAgain)
        {
            TranslationStatus = _localizationService["Translation_Status_Loading_Translation"];
            TranslationProgress = 45;
            var translatedBlocks = await _translationResultStore.LoadAsync(
                context.ImagePath,
                context.Project.SourceLanguage,
                context.Project.TargetLanguage,
                context.Blocks,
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
            TranslationStatus = _localizationService["Translation_Status_Translating_Text"];
            TranslationProgress = 45;
            context.Translation = await _translationOrchestrator.TranslateBlocksAsync(
                context.Blocks,
                context.Project.SourceLanguage,
                context.Project.TargetLanguage,
                context.Project.TranslationDictionary,
                context.LlmCheckpoint,
                cancellationToken);
            context.IsTranslationGenerated = true;

            await _translationResultStore.SaveAsync(
                context.ImagePath,
                context.Project.SourceLanguage,
                context.Project.TargetLanguage,
                context.Blocks,
                context.Translation.Blocks,
                cancellationToken);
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

        if (context.CleanedPath is null || context.InpaintMode == PipelineStageMode.RunAgain)
        {
            TranslationStatus = _localizationService["Translation_Status_Erasing_Text"];
            TranslationProgress = 75;
            context.CleanedPath = await _textEraseService.EraseTextAsync(
                context.ImagePath,
                context.Blocks,
                cancellationToken);
        }

        var donePath = Path.Combine(
            Path.GetDirectoryName(context.ImagePath)!,
            ProjectHelper.FromOrigToDone(Path.GetFileName(context.ImagePath)));
        if (!context.IsRendered)
        {
            TranslationStatus = _localizationService["Translation_Status_Saving_Result"];
            TranslationProgress = 95;
            await _imageTextRenderer.DrawTextBlocksAsync(
                context.CleanedPath,
                donePath,
                context.Translation.Blocks,
                context.Project.FontFileName,
                cancellationToken);

            if (context.IsTranslationGenerated)
            {
                ApplyDictionaryUpdate(
                    context.Project.TranslationDictionary,
                    context.Translation.DictionaryUpdate);
                await _projectService.SaveProjectAsync(context.Project);
            }
            context.IsRendered = true;
        }

        RenderResult(context.ChapterNumber, context.PageNumber);
        TranslationProgress = 100;
        TranslationStatus = _localizationService["Translation_Status_Completed"];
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
        int pageNumber,
        string imagePath,
        PipelineStageMode ocrMode,
        PipelineStageMode llmMode,
        PipelineStageMode inpaintMode,
        bool reviewOcrOrder)
    {
        public Project Project { get; } = project;
        public int ChapterNumber { get; } = chapterNumber;
        public int PageNumber { get; } = pageNumber;
        public string ImagePath { get; } = imagePath;
        public PipelineStageMode OcrMode { get; } = ocrMode;
        public PipelineStageMode LlmMode { get; } = llmMode;
        public PipelineStageMode InpaintMode { get; } = inpaintMode;
        public bool ReviewOcrOrder { get; } = reviewOcrOrder;
        public List<MergedBlock>? Blocks { get; set; }
        public bool IsOcrGenerated { get; set; }
        public bool ShouldSaveOcr { get; set; }
        public bool IsOrderProcessed { get; set; }
        public LlmTranslationCheckpoint LlmCheckpoint { get; } = new();
        public TranslationResult? Translation { get; set; }
        public bool IsTranslationGenerated { get; set; }
        public string? CleanedPath { get; set; }
        public bool IsRendered { get; set; }
    }

    public void LoadProject(Project project)
    {
        Project = project;
        LoadChapters();
    }

    private void LoadChapters()
    {
        Chapters.Clear();

        var chapters = _chapterService.GetAllChapters(Project!);

        foreach (var ch in chapters)
        {
            Chapters.Add(new ChapterInfo(
                ch.Number,
                ch.Name,
                ch.PageCount));
        }
    }
    [RelayCommand]
    private async Task CreateChapterAsync()
    {
        if (Project == null)
            return;

        var dialog = new CreateChapterDialog
        {
            DataContext = new CreateChapterDialogViewModel()
        };

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)!.
            Windows.FirstOrDefault(w => w.IsVisible);
        if (owner == null) return;

        var result = await dialog.ShowDialog<bool?>(owner);

        if (dialog.DataContext is not CreateChapterDialogViewModel vm) return;
        if (!vm.IsConfirmed || string.IsNullOrWhiteSpace(vm.ChapterName)) return;

        var nextNumber = Chapters.Count == 0 ? 1 : Chapters.Max(c => c.Number) + 1;

        await _chapterService.CreateChapterAsync(Project, nextNumber, vm.ChapterName);

        LoadChapters();
    }
    [RelayCommand]
    private async Task DeleteChapterAsync()
    {
        if (Project == null)
            return;

        if (SelectedChapter == null) return;

        var number = SelectedChapter.Number;

        await _chapterService.DeleteChapterAsync(Project, number);

        LoadChapters();
    }

    public async Task AddPageFromFileAsync(string filePath)
    {
        if (Project == null || SelectedChapter == null)
            return;

        await using var fs = File.OpenRead(filePath);

        var nextPage = _pageService.GetNextPageNumber(Project, SelectedChapter.Number);

        await _pageService.AddPageAsync(
            Project,
            SelectedChapter.Number,
            nextPage,
            fs);

        LoadPages(SelectedChapter.Number);
    }

    private void LoadPages(int chapterNumber)
    {
        ClearPages();

        var pages = _pageService.GetPages(Project!, chapterNumber);

        foreach (var p in pages)
        {
            PageInfo info = new(p.Number, p.IsTranslated);

            string? originalPath = _pageService.GetPageImagePath(
                Project!, chapterNumber, p.Number, PageStatus.Original);

            if (originalPath != null && File.Exists(originalPath))
                info.OriginalImage = new Bitmap(originalPath);

            if (p.IsTranslated)
            {
                string? translatedPath = _pageService.GetPageImagePath(
                    Project!, chapterNumber, p.Number, PageStatus.Done);

                if (translatedPath != null && File.Exists(translatedPath))
                    info.TranslatedImage = new Bitmap(translatedPath);
            }

            Pages.Add(info);
        }
    }
    private void UpdatePage(int chapterNumber, int pageNumber)
    {
        PageInfo? pageToUpdate = Pages.FirstOrDefault(p => p.Number == pageNumber);

        if (pageToUpdate == null) return;


        string? translatedPath = _pageService.GetPageImagePath(
            Project!, chapterNumber, pageToUpdate.Number, PageStatus.Done);

        if (translatedPath != null && File.Exists(translatedPath))
        {
            pageToUpdate.TranslatedImage = new Bitmap(translatedPath);
            pageToUpdate.IsTranslated = true;
        }
    }
    private void ClearPages()
    {
        foreach (var page in Pages)
        {
            page.OriginalImage?.Dispose();
            page.TranslatedImage?.Dispose();
        }
        Pages.Clear();
    }
    partial void OnSelectedPageChanged(PageInfo? value)
    {
        OnPropertyChanged(nameof(HasSelectedPage));
        OnPropertyChanged(nameof(TranslateActionText));
        UpdateCurrentImage();
    }
    partial void OnCurrentViewModeChanged(PageStatus value)
    {
        OnPropertyChanged(nameof(IsOriginalView));
        OnPropertyChanged(nameof(IsCleanedView));
        OnPropertyChanged(nameof(IsDoneView));
    }
    partial void OnSelectedChapterChanged(ChapterInfo? value) 
    { 
        if (value == null) return; 
        LoadPages(value.Number); 
    }
    [RelayCommand]
    private void Refresh()
    {
        if (Project != null)
            LoadChapters();
    }
}
