using AutoTranslator.ViewModels.Pages;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using System.Linq;
using System.Threading.Tasks;

namespace AutoTranslator;

public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog()
    {
        InitializeComponent();
    }

    public static async Task<bool> ShowAsync(object ownerViewModel, string title, string message)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return false;

        var owner = desktop.Windows.FirstOrDefault(window =>
            window.DataContext == ownerViewModel ||
            window.DataContext is MainViewModel main && main.CurrentPage == ownerViewModel);
        if (owner is null)
            return false;

        var dialog = new ConfirmationDialog { DataContext = new ConfirmationDialogViewModel(title, message) };
        return await dialog.ShowDialog<bool>(owner);
    }
}
