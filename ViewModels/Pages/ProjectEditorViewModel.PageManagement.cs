using AutoTranslator.Models;
using AutoTranslator.ViewModels.EditorModels;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AutoTranslator.ViewModels.Pages;

public partial class ProjectEditorViewModel
{
    [RelayCommand]
    private async Task OpenDictionaryAsync()
    {
        if (!CanEditContent || Project is not { } project || GetDialogOwner() is not { } owner)
            return;

        var dialog = new ProjectDictionaryDialog(project.TranslationDictionary, _localizationService,
            dictionary => SaveDictionaryAsync(project, dictionary));
        await dialog.ShowDialog(owner);
    }

    private async Task SaveDictionaryAsync(Project project, Dictionary<string, string> dictionary)
    {
        var previous = project.TranslationDictionary;
        project.TranslationDictionary = dictionary;
        try
        {
            await _projectService.SaveProjectAsync(project);
        }
        catch
        {
            project.TranslationDictionary = previous;
            throw;
        }
    }

    private bool CanMovePageUp() => CanEditContent && SelectedPage is { } page && page.Position > 1;
    private bool CanMovePageDown() => CanEditContent && SelectedPage is { } page && page.Position < Pages.Count;

    [RelayCommand(CanExecute = nameof(CanMovePageUp))]
    private Task MovePageUpAsync() => SelectedPage is { } page
        ? MovePageAsync(page, page.Position - 2)
        : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanMovePageDown))]
    private Task MovePageDownAsync() => SelectedPage is { } page
        ? MovePageAsync(page, page.Position)
        : Task.CompletedTask;

    public async Task MovePageAsync(PageInfo page, int targetIndex)
    {
        if (!CanEditContent || Project is not { } project || SelectedChapter is not { } chapter)
            return;

        var currentIndex = Pages.IndexOf(page);
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= Pages.Count || targetIndex == currentIndex)
            return;

        var order = Pages.Select(item => item.Number).ToList();
        order.RemoveAt(currentIndex);
        order.Insert(targetIndex, page.Number);

        try
        {
            _pageService.SavePageOrder(project, chapter.Number, order);
            Pages.Move(currentIndex, targetIndex);
            UpdatePagePositions();
            SelectedPage = page;
        }
        catch (Exception ex)
        {
            await _errorDialogService.ShowAsync(_localizationService["Error_Title"], ex.Message, false);
        }
    }

    private void UpdatePagePositions()
    {
        for (var index = 0; index < Pages.Count; index++)
            Pages[index].Position = index + 1;

        OnPropertyChanged(nameof(CanStartTranslation));
        MovePageUpCommand.NotifyCanExecuteChanged();
        MovePageDownCommand.NotifyCanExecuteChanged();
    }
}
