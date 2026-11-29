using AutoTranslator.ViewModels.Pages;
using Avalonia.Controls;
using System;

namespace AutoTranslator.Views.Pages;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (DataContext is MainViewModel { CurrentPage: ProjectEditorViewModel { IsImportingPages: true } })
            e.Cancel = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is MainViewModel { CurrentPage: ProjectEditorViewModel editor })
            editor.CloseEditor();
        else if (DataContext is MainViewModel { CurrentPage: SettingsViewModel settings })
            _ = settings.OnNavigatedFromAsync();

        base.OnClosed(e);
    }
}
