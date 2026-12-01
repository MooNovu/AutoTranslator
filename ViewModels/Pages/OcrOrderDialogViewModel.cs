using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.ViewModels.EditorModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Avalonia.Media.Imaging;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace AutoTranslator.ViewModels.Pages;

public partial class OcrOrderDialogViewModel : ObservableObject
{
    public OcrOrderDialogViewModel(
        string imagePath,
        IEnumerable<MergedBlock> blocks,
        ILocalizationService localization)
    {
        PreviewImage = new Bitmap(imagePath);
        Title = localization["Ocr_Order_Title"];
        Blocks = new ObservableCollection<OcrOrderBlockItem>(
            blocks.Select((block, index) => new OcrOrderBlockItem(block, index + 1)));
        foreach (var item in Blocks)
            item.EnabledChanged += RefreshOrder;
        RefreshOrder();
        SelectedBlock = Blocks.FirstOrDefault();
    }

    public event Action? OrderChanged;
    public Bitmap PreviewImage { get; }
    public string Title { get; }
    public ObservableCollection<OcrOrderBlockItem> Blocks { get; }
    public string? BatchPageLabel { get; init; }
    public bool IsBatchReview => BatchPageLabel is not null;

    [ObservableProperty]
    private OcrOrderBlockItem? _selectedBlock;

    public List<MergedBlock> GetOrderedBlocks() => Blocks.Select(item => item.Block).ToList();

    public void MoveBlock(OcrOrderBlockItem item, int targetIndex)
    {
        var currentIndex = Blocks.IndexOf(item);
        if (currentIndex < 0 || targetIndex < 0 || targetIndex >= Blocks.Count ||
            currentIndex == targetIndex)
        {
            return;
        }

        Blocks.Move(currentIndex, targetIndex);
        SelectedBlock = item;
        RefreshOrder();
    }

    private void RefreshOrder()
    {
        var enabledOrder = 0;
        for (var i = 0; i < Blocks.Count; i++)
            Blocks[i].Order = Blocks[i].IsEnabled ? ++enabledOrder : 0;

        OrderChanged?.Invoke();
    }
}
