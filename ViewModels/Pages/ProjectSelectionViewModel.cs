using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.ViewModels.Base;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;

public partial class ProjectSelectionViewModel : ViewModelBase
{
    private readonly IProjectService _projectService;
    private readonly ILocalizationService _localizationService;
    private bool _projectsLoaded;

    public Action? OpenSettings { get; set; }
    public Action? OpenCreateProjectDialog { get; set; }
    public Action<Project?>? OpenProject { get; set; }


    public ObservableCollection<Project> Projects { get; } = [];
    public bool HasProjects => Projects.Count > 0;
    public bool ShowEmptyState => !IsBusy && _projectsLoaded && !HasProjects;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedProjectCommand), nameof(OpenSelectedProjectCommand))]
    private Project? _selectedProject;


    [RelayCommand]
    private void CreateProject()
    {
        OpenCreateProjectDialog?.Invoke();
    }

    [RelayCommand]
    private void GoToSettings()
    {
        OpenSettings?.Invoke();
    }

    public ProjectSelectionViewModel(IServiceProvider serviceProvider) : base(serviceProvider)
    {
        _projectService = serviceProvider.GetRequiredService<IProjectService>();
        _localizationService = serviceProvider.GetRequiredService<ILocalizationService>();
        Title = _localizationService["Projects"];
        Projects.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasProjects));
            OnPropertyChanged(nameof(ShowEmptyState));
        };
    }

    public override async Task OnNavigatedToAsync()
    {
        await LoadProjectsAsync();
    }
    private async Task LoadProjectsAsync()
    {
        IsBusy = true;
        _projectsLoaded = false;
        OnPropertyChanged(nameof(ShowEmptyState));
        StatusMessage = _localizationService["Projects_Loading"];

        try
        {
            var projects = await _projectService.GetAllProjectAsync();

            var selectedId = SelectedProject?.Id;
            Projects.Clear();
            foreach (var project in projects)
            {
                Projects.Add(project);
                if (project.Id == selectedId)
                    SelectedProject = project;
            }

            _projectsLoaded = true;
            StatusMessage = null;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(_localizationService["Projects_Load_Error"], ex.Message);
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(ShowEmptyState));
        }
    }

    /// <summary>
    /// Открыть выбранный проект
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenSelectedProject))]
    private void OpenSelectedProject()
    {
        if (SelectedProject is { } project)
            OpenProject?.Invoke(project);
    }

    private bool CanOpenSelectedProject() => SelectedProject is not null;

    /// <summary>
    /// Обновить список проектов
    /// </summary>
    [RelayCommand]
    private async Task RefreshProjectsAsync()
    {
        await LoadProjectsAsync();
    }

    /// <summary>
    /// Удалить выбранный проект
    /// </summary>
    private bool CanDeleteSelectedProject() => SelectedProject is not null;

    [RelayCommand(CanExecute = nameof(CanDeleteSelectedProject))]
    private async Task DeleteSelectedProjectAsync()
    {
        if (SelectedProject is not { } project || IsBusy)
            return;
        if (!await ConfirmationDialog.ShowAsync(this, _localizationService["Delete_Project"],
                string.Format(_localizationService["Delete_Project_Confirmation"],
                    project.Name, project.ChapterCount, project.TotalPageCount)))
            return;

        try
        {
            await _projectService.DeleteProjectAsync(project);
            Projects.Remove(project);
            if (SelectedProject == project)
                SelectedProject = null;

            ShowMessage(_localizationService["Project_Deleted"]);
        }
        catch (Exception ex)
        {
            ShowMessage(string.Format(_localizationService["Project_Delete_Error"], ex.Message));
        }
    }
}
