using AutoTranslator.ViewModels.EditorModels;
using AutoTranslator.ViewModels.Pages;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoTranslator;

public partial class OcrOrderDialog : Window
{
    public enum ReviewResult
    {
        Stop,
        Skip,
        Continue
    }

    private double _lastOverlayWidth = -1;
    private double _lastOverlayHeight = -1;
    private OcrOrderBlockItem? _draggedItem;
    private Border? _dragHandle;
    private Point _dragStart;
    private bool _isDragging;

    public OcrOrderDialog()
    {
        InitializeComponent();
        PreviewHost.LayoutUpdated += (_, _) => DrawOverlays(false);
        DataContextChanged += OnDataContextChanged;
    }

    private OcrOrderDialogViewModel? ViewModel => DataContext as OcrOrderDialogViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (ViewModel is { } vm)
            vm.OrderChanged += OnOrderChanged;
        DrawOverlays(true);
    }

    private void OnOrderChanged() => DrawOverlays(true);

    private void DrawOverlays(bool force)
    {
        if (ViewModel is not { } vm || PreviewImage.Source is not Bitmap bitmap ||
            OverlayCanvas.Bounds.Width <= 0 || OverlayCanvas.Bounds.Height <= 0)
        {
            return;
        }

        if (!force &&
            Math.Abs(_lastOverlayWidth - OverlayCanvas.Bounds.Width) < 0.5 &&
            Math.Abs(_lastOverlayHeight - OverlayCanvas.Bounds.Height) < 0.5)
        {
            return;
        }

        _lastOverlayWidth = OverlayCanvas.Bounds.Width;
        _lastOverlayHeight = OverlayCanvas.Bounds.Height;

        OverlayCanvas.Children.Clear();
        var scale = Math.Min(
            OverlayCanvas.Bounds.Width / bitmap.PixelSize.Width,
            OverlayCanvas.Bounds.Height / bitmap.PixelSize.Height);
        var displayedWidth = bitmap.PixelSize.Width * scale;
        var displayedHeight = bitmap.PixelSize.Height * scale;
        var offsetX = (OverlayCanvas.Bounds.Width - displayedWidth) / 2;
        var offsetY = (OverlayCanvas.Bounds.Height - displayedHeight) / 2;

        foreach (var item in vm.Blocks)
        {
            var bounds = item.Block.Bounds;
            var accent = item.IsEnabled ? Brushes.DeepSkyBlue : Brushes.Gray;
            var border = new Border
            {
                Width = Math.Max(24, bounds.Width * scale),
                Height = Math.Max(24, bounds.Height * scale),
                BorderThickness = new Thickness(2),
                BorderBrush = accent,
                Background = item.IsEnabled
                    ? new SolidColorBrush(Color.FromArgb(38, 0, 191, 255))
                    : new SolidColorBrush(Color.FromArgb(55, 96, 96, 96)),
                Opacity = item.IsEnabled ? 1 : 0.65,
                CornerRadius = new CornerRadius(4),
                Child = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    Background = accent,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
                    Margin = new Thickness(-2, -2, 0, 0),
                    Child = new TextBlock
                    {
                        Text = item.OrderLabel,
                        Foreground = Brushes.White,
                        FontWeight = FontWeight.Bold,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                    }
                },
                Tag = item
            };
            border.PointerPressed += OnOverlayPressed;
            Canvas.SetLeft(border, offsetX + bounds.X * scale);
            Canvas.SetTop(border, offsetY + bounds.Y * scale);
            OverlayCanvas.Children.Add(border);
        }
    }

    private void OnOverlayPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Border { Tag: OcrOrderBlockItem item } && ViewModel is { } vm)
            vm.SelectedBlock = item;
        e.Handled = true;
    }

    private void OnDragHandlePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: OcrOrderBlockItem item } handle ||
            !e.GetCurrentPoint(BlockList).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _draggedItem = item;
        _dragHandle = handle;
        _dragStart = e.GetPosition(BlockList);
        _isDragging = false;
        if (ViewModel is { } vm)
            vm.SelectedBlock = item;
        e.Pointer.Capture(BlockList);
        e.Handled = true;
    }

    private void OnBlockListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_draggedItem is null || _dragHandle is null)
            return;

        if (!e.GetCurrentPoint(BlockList).Properties.IsLeftButtonPressed)
        {
            FinishDragging(e.Pointer);
            return;
        }

        var position = e.GetPosition(BlockList);
        if (!_isDragging)
        {
            var delta = position - _dragStart;
            if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4)
                return;

            _isDragging = true;
            _dragHandle.Opacity = 0.45;
        }

        if (ViewModel is not { } vm)
            return;

        var rows = new List<(OcrOrderBlockItem Item, double Midpoint)>();
        foreach (var container in BlockList.GetVisualDescendants().OfType<ListBoxItem>())
        {
            if (container.DataContext is not OcrOrderBlockItem candidate ||
                container.TranslatePoint(default, BlockList) is not { } origin)
            {
                continue;
            }

            rows.Add((candidate, origin.Y + container.Bounds.Height / 2));
        }

        rows.Sort((left, right) => left.Midpoint.CompareTo(right.Midpoint));
        var draggedRowIndex = rows.FindIndex(row => ReferenceEquals(row.Item, _draggedItem));
        if (draggedRowIndex < 0)
            return;

        var targetIndex = vm.Blocks.IndexOf(_draggedItem);
        if (position.Y > rows[draggedRowIndex].Midpoint)
        {
            for (var i = draggedRowIndex + 1; i < rows.Count; i++)
            {
                if (position.Y <= rows[i].Midpoint)
                    break;
                targetIndex = vm.Blocks.IndexOf(rows[i].Item);
            }
        }
        else if (position.Y < rows[draggedRowIndex].Midpoint)
        {
            for (var i = draggedRowIndex - 1; i >= 0; i--)
            {
                if (position.Y >= rows[i].Midpoint)
                    break;
                targetIndex = vm.Blocks.IndexOf(rows[i].Item);
            }
        }

        if (targetIndex >= 0)
            vm.MoveBlock(_draggedItem, targetIndex);
        e.Handled = true;
    }

    private void OnBlockListPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        FinishDragging(e.Pointer);
        e.Handled = true;
    }

    private void OnBlockListPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) =>
        FinishDragging(null);

    private void FinishDragging(IPointer? pointer)
    {
        if (_dragHandle is not null)
            _dragHandle.Opacity = 1;

        _draggedItem = null;
        _dragHandle = null;
        _isDragging = false;
        pointer?.Capture(null);
    }

    private void OnCancelClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close(ReviewResult.Stop);
    private void OnSkipClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close(ReviewResult.Skip);
    private void OnContinueClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close(ReviewResult.Continue);

    protected override void OnClosed(EventArgs e)
    {
        if (ViewModel is { } vm)
        {
            vm.OrderChanged -= OnOrderChanged;
            vm.PreviewImage.Dispose();
        }

        base.OnClosed(e);
    }
}
