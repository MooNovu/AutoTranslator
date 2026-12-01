using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AutoTranslator;

public partial class ErrorDialog : Window
{
    public enum BatchAction
    {
        Stop,
        Skip,
        Retry
    }

    public ErrorDialog()
    {
        InitializeComponent();
    }

    private void OnStopBatchClick(object? sender, RoutedEventArgs e) => Close(BatchAction.Stop);
    private void OnSkipPageClick(object? sender, RoutedEventArgs e) => Close(BatchAction.Skip);
    private void OnRetryPageClick(object? sender, RoutedEventArgs e) => Close(BatchAction.Retry);
}
