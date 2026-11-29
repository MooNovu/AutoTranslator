using AutoTranslator.ViewModels.Pages;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia;

namespace AutoTranslator.Views.Pages;

public partial class ProjectSelectionView : UserControl
{
    public ProjectSelectionView()
    {
        InitializeComponent();
    }

    private void OnProjectDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Visual source || source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is null)
            return;

        e.Handled = TryOpenProject();
    }

    private void OnProjectKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            e.Handled = TryOpenProject();
    }

    private bool TryOpenProject()
    {
        if (DataContext is not ProjectSelectionViewModel vm || !vm.OpenSelectedProjectCommand.CanExecute(null))
            return false;

        vm.OpenSelectedProjectCommand.Execute(null);
        return true;
    }
}
