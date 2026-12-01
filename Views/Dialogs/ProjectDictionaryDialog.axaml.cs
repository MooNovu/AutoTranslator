using AutoTranslator.Services.Interfaces;
using AutoTranslator.ViewModels.EditorModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace AutoTranslator;

public partial class ProjectDictionaryDialog : Window
{
    private readonly ObservableCollection<DictionaryEntry> _entries = [];
    private readonly ILocalizationService? _localization;
    private readonly Func<Dictionary<string, string>, Task>? _save;
    private bool _isSaving;

    public ProjectDictionaryDialog()
    {
        InitializeComponent();
        Entries.ItemsSource = _entries;
    }

    public ProjectDictionaryDialog(
        IReadOnlyDictionary<string, string> dictionary,
        ILocalizationService localization,
        Func<Dictionary<string, string>, Task> save) : this()
    {
        _localization = localization;
        _save = save;
        foreach (var (original, translation) in dictionary)
            _entries.Add(new DictionaryEntry { Original = original, Translation = translation });
    }

    private void OnAddClick(object? sender, RoutedEventArgs e)
    {
        var entry = new DictionaryEntry();
        _entries.Add(entry);
        ValidationMessage.IsVisible = false;
        Dispatcher.UIThread.Post(() =>
        {
            var input = Entries.GetVisualDescendants().OfType<TextBox>()
                .FirstOrDefault(textBox => ReferenceEquals(textBox.DataContext, entry));
            input?.BringIntoView();
            input?.Focus();
        }, DispatcherPriority.Loaded);
    }

    private void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: DictionaryEntry entry })
            _entries.Remove(entry);
        ValidationMessage.IsVisible = false;
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (_isSaving || _save is null)
            return;

        var dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in _entries)
        {
            var original = entry.Original?.Trim();
            var translation = entry.Translation?.Trim();
            if (string.IsNullOrEmpty(original) && string.IsNullOrEmpty(translation))
                continue;

            if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(translation))
            {
                ShowValidation("Dictionary_Require_Both");
                return;
            }

            if (!dictionary.TryAdd(original, translation))
            {
                ShowValidation("Dictionary_Duplicate");
                return;
            }
        }

        _isSaving = true;
        Editor.IsEnabled = false;
        ValidationMessage.IsVisible = false;
        try
        {
            await _save(dictionary);
        }
        catch (Exception ex)
        {
            ValidationMessage.Text = ex.Message;
            ValidationMessage.IsVisible = true;
            return;
        }
        finally
        {
            _isSaving = false;
            Editor.IsEnabled = true;
        }

        Close();
    }

    private void ShowValidation(string key)
    {
        ValidationMessage.Text = _localization?[key];
        ValidationMessage.IsVisible = true;
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_isSaving)
            e.Cancel = true;
    }
}
