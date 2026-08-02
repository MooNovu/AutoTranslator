using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AutoTranslator.ViewModels.EditorModels;

public partial class PageInfo : ObservableObject
{
    public int Number { get; }

    [ObservableProperty]
    private bool _isTranslated;


    [ObservableProperty]
    private Bitmap? _originalImage;

    [ObservableProperty]
    private Bitmap? _translatedImage;

    public string DisplayName =>
        $"{Number:D3} {(IsTranslated ? "✓" : "⏳")}";

    public PageInfo(int number, bool isTranslated)
    {
        Number = number;
        IsTranslated = isTranslated;
    }

    partial void OnIsTranslatedChanged(bool value)
    {
        OnPropertyChanged(nameof(DisplayName));
    }
}
