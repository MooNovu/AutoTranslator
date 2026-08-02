using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.Input;
using System.Linq;

namespace AutoTranslator.ViewModels.Pages;

public partial class ConfirmationDialogViewModel(string title, string message)
{
    public string TitleText { get; } = title;
    public string Message { get; } = message;

    [RelayCommand]
    private void Confirm()
    {
        GetWindow()?.Close(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        GetWindow()?.Close(false);
    }

    private Window? GetWindow()
    {
        return Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.FirstOrDefault(window => window.DataContext == this)
            : null;
    }
}
