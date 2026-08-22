using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using AutoTranslator.ViewModels.Base;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;


namespace AutoTranslator.ViewModels.Pages;

public partial class CreateProjectDialogViewModel(IServiceProvider serviceProvider) : ViewModelBase(serviceProvider)
{
    private readonly IProjectService _projectService = serviceProvider.GetRequiredService<IProjectService>();
    private readonly ILocalizationService _localizationService = serviceProvider.GetRequiredService<ILocalizationService>();
    public IEnumerable<Language> AvailableLanguages => Enum.GetValues<Language>();
    public ObservableCollection<FontLibraryItem> AvailableFonts { get; } =
        new(serviceProvider.GetRequiredService<IFontLibraryService>().GetFonts());
    public bool HasAvailableFonts => AvailableFonts.Count > 0;
    /// <summary>
    /// Название проекта
    /// </summary>
    [ObservableProperty]
    private string _projectName = string.Empty;

    /// <summary>
    [ObservableProperty]
    private FontLibraryItem? _selectedFont = ResolveDefaultFont(serviceProvider);

    private static FontLibraryItem? ResolveDefaultFont(IServiceProvider serviceProvider)
    {
        var fonts = serviceProvider.GetRequiredService<IFontLibraryService>().GetFonts();
        var defaultFileName = serviceProvider.GetRequiredService<ISettingsService>()
            .Settings.DefaultFontFileName;
        return fonts.FirstOrDefault(font =>
                   string.Equals(font.FileName, defaultFileName, StringComparison.OrdinalIgnoreCase))
               ?? fonts.FirstOrDefault();
    }

    /// <summary>
    /// Описание проекта
    /// </summary>
    [ObservableProperty]
    private string _projectDescription = string.Empty;

    /// <summary>
    /// Выбранный исходный язык
    /// </summary>
    [ObservableProperty]
    private Language _selectedSourceLanguage = Language.Japanese;

    /// <summary>
    /// Выбранный целевой язык
    /// </summary>
    [ObservableProperty]
    private Language _selectedTargetLanguage = Language.Russian;

    /// <summary>
    /// Событие завершения диалога
    /// </summary>
    public event Action<Project?>? DialogCompleted;

    [RelayCommand]
    private async Task CreateProjectAsync()
    {
        if (string.IsNullOrWhiteSpace(ProjectName))
        {
            ShowMessage(_localizationService["Error_Set_Project_Name"]);
            return;
        }

        if (SelectedSourceLanguage == SelectedTargetLanguage)
        {
            ShowMessage(_localizationService["Error_Equal_Language"]);
            return;
        }

        IsBusy = true;

        try
        {
            var createDTO = new ProjectCreateDTO(
                ProjectName,
                ProjectDescription,
                SelectedSourceLanguage,
                SelectedTargetLanguage,
                SelectedFont?.FileName);
             
            var project = await _projectService.CreateProjectAsync(createDTO);

            DialogCompleted?.Invoke(project);
        }
        catch (Exception ex)
        {
            ShowMessage($"{_localizationService["Error_While_Creating_Project"]}: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        DialogCompleted?.Invoke(null);
    }
}
