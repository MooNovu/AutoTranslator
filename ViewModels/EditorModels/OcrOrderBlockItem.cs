using AutoTranslator.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace AutoTranslator.ViewModels.EditorModels;

public partial class OcrOrderBlockItem(MergedBlock block, int order) : ObservableObject
{
    public event Action? EnabledChanged;
    public MergedBlock Block { get; } = block;

    [ObservableProperty]
    private int _order = order;

    [ObservableProperty]
    private bool _isEnabled = block.IsEnabled;

    public string Text => Block.Text;
    public string OrderLabel => IsEnabled ? Order.ToString() : "×";

    partial void OnOrderChanged(int value) => OnPropertyChanged(nameof(OrderLabel));

    partial void OnIsEnabledChanged(bool value)
    {
        Block.IsEnabled = value;
        OnPropertyChanged(nameof(OrderLabel));
        EnabledChanged?.Invoke();
    }
}
