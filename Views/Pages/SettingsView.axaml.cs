using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AutoTranslator.Views.Pages;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnSectionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Control section } &&
            section.TranslatePoint(new Point(), SettingsSections) is { } position)
        {
            SettingsScroll.Offset = new Vector(0, position.Y);
        }
    }
}
