using AutoTranslator.Services.Interfaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using System.Globalization;

namespace AutoTranslator;

public partial class PageRangeDialog : Window
{
    public sealed record Selection(int First, int Last);

    public PageRangeDialog()
    {
        InitializeComponent();
    }

    public PageRangeDialog(int pageCount, ILocalizationService localization) : this()
    {
        FirstPage.Maximum = LastPage.Maximum = pageCount;
        FirstPage.Value = 1;
        LastPage.Value = pageCount;
        RangeHint.Text = string.Format(localization["Translation_Range_Hint"], pageCount);

        void UpdateStatus()
        {
            var range = ReadSelection();
            StartButton.IsEnabled = range is not null;
            RangeStatus.Text = range is null
                ? localization["Translation_Range_Invalid"]
                : string.Format(localization["Translation_Range_Count"], range.Last - range.First + 1);
        }

        void OnInputChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == NumericUpDown.TextProperty || e.Property == NumericUpDown.ValueProperty)
                UpdateStatus();
        }

        FirstPage.PropertyChanged += OnInputChanged;
        LastPage.PropertyChanged += OnInputChanged;
        UpdateStatus();
    }

    private Selection? ReadSelection()
    {
        if (!int.TryParse(FirstPage.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var first) ||
            !int.TryParse(LastPage.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var last) ||
            first < 1 || last > LastPage.Maximum || first > last)
            return null;

        return new Selection(first, last);
    }

    private void OnStartClick(object? sender, RoutedEventArgs e)
    {
        if (ReadSelection() is { } range)
            Close(range);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();
}
