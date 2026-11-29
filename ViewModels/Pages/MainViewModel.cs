using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.ViewModels.Base;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;

/// <summary>
/// Главный ViewModel - управляет навигацией между страницами
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IWindowService _windowService;
    /// <summary>
    /// Текущая отображаемая страница
    /// </summary>
    [ObservableProperty]
    private ViewModelBase? _currentPage;

    public MainViewModel(IServiceProvider serviceProvider) : base(serviceProvider)
    {
        _windowService = serviceProvider.GetRequiredService<IWindowService>();

        Title = "AutoTranslator";

        NavigateTo<ProjectSelectionViewModel>();
    }

    [RelayCommand]
    private async Task CreateNewProject()
    {
        var project = await _windowService.OpenNewProjectDialogAsync();

        if (project != null)
        {
            OpenEditor(project);
        }
    }
    private void OpenEditor(Project? project)
    {
        if (project is null)
            return;

        var editor = ServiceProvider.GetRequiredService<ProjectEditorViewModel>();
        editor.GoBack = NavigateTo<ProjectSelectionViewModel>;
        editor.LoadProject(project);
        NavigateTo(editor);
    }

    /// <summary>
    /// Общий метод навигации
    /// </summary>
    private void NavigateTo<T>() where T : ViewModelBase
    {
        var newPage = ServiceProvider.GetRequiredService<T>();
        if (newPage is SettingsViewModel settingsVm)
        {
            settingsVm.GoBack = NavigateTo<ProjectSelectionViewModel>;
        }
        if (newPage is ProjectSelectionViewModel projectVm)
        {
            projectVm.OpenSettings = () => NavigateTo<SettingsViewModel>();
            projectVm.OpenProject = OpenEditor;
            projectVm.OpenCreateProjectDialog = async () => await CreateNewProject();
        }

        NavigateTo(newPage);
    }

    private void NavigateTo(ViewModelBase newPage)
    {
        _ = CurrentPage?.OnNavigatedFromAsync();
        CurrentPage = newPage;
        _ = newPage.OnNavigatedToAsync();
    }
}
