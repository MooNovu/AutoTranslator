using AutoTranslator.ViewModels.Pages;
using AutoTranslator.ViewModels.EditorModels;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using System;
using System.Linq;
using System.Threading;

namespace AutoTranslator.Views.Pages;

public partial class ProjectEditorView : UserControl
{
    private const double MinZoom = 0.25;
    private const double MaxZoom = 5.0;
    private const double ZoomStep = 1.15;

    private double _zoom = 1.0;
    private double _panX;
    private double _panY;
    private bool _isPanning;
    private Point _lastPointerPosition;
    private readonly ScaleTransform _imageScaleTransform;
    private readonly TranslateTransform _imageTranslateTransform;
    private ProjectEditorViewModel? _editor;
    private CancellationTokenSource? _previewAnimationCancellation;
    private static readonly DataFormat<string> PageReorderFormat =
        DataFormat.CreateStringApplicationFormat("auto-translator-page-reorder");
    private PointerPressedEventArgs? _reorderPress;
    private Point _reorderStart;
    private PageInfo? _draggedPage;
    private Control? _reorderTarget;
    private static readonly Animation PreviewFade = new()
    {
        Duration = TimeSpan.FromMilliseconds(140),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(OpacityProperty, 0.7) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(OpacityProperty, 1.0) } }
        }
    };

    public ProjectEditorView()
    {
        InitializeComponent();
        _imageScaleTransform = new ScaleTransform();
        _imageTranslateTransform = new TranslateTransform();
        ZoomableImage.RenderTransform = _imageScaleTransform;
        ImagePanHost.RenderTransform = _imageTranslateTransform;
        ZoomableImage.PropertyChanged += OnPreviewImageChanged;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ProjectEditorViewModel editor)
            _editor = editor;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _previewAnimationCancellation?.Cancel();
        _editor?.CloseEditor();
        _editor = null;
        base.OnDetachedFromVisualTree(e);
    }

    private async void OnPreviewImageChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != Image.SourceProperty)
            return;

        _previewAnimationCancellation?.Cancel();
        if (ZoomableImage.Source is null || VisualRoot is null)
            return;

        using var cancellation = new CancellationTokenSource();
        _previewAnimationCancellation = cancellation;
        try
        {
            await PreviewFade.RunAsync(ZoomableImage, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            if (_previewAnimationCancellation == cancellation)
                _previewAnimationCancellation = null;
        }
    }

    private bool IsHandToolActive => HandToolButton.IsChecked == true;

    private void OnZoomOutClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ApplyZoom(_zoom / ZoomStep, null);
    }

    private void OnResetZoomClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ResetViewport();
    }

    private void OnZoomInClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ApplyZoom(_zoom * ZoomStep, null);
    }

    private void OnHandToolClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ImageViewport.Classes.Set("handTool", IsHandToolActive);

        if (!IsHandToolActive)
            StopPanning(null);
    }

    private void OnImagePointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (ZoomableImage.Source is null || e.Delta.Y == 0)
            return;

        var factor = e.Delta.Y > 0 ? ZoomStep : 1 / ZoomStep;
        ApplyZoom(_zoom * factor, e.GetPosition(ImageViewport));
        e.Handled = true;
    }

    private void OnImagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsHandToolActive || ZoomableImage.Source is null ||
            !e.GetCurrentPoint(ImageViewport).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isPanning = true;
        _lastPointerPosition = e.GetPosition(ImageViewport);
        e.Pointer.Capture(ImageViewport);
        e.Handled = true;
    }

    private void OnImagePointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPanning)
            return;

        var position = e.GetPosition(ImageViewport);
        var delta = position - _lastPointerPosition;
        _panX += delta.X;
        _panY += delta.Y;
        _lastPointerPosition = position;
        ApplyViewportTransform();
        e.Handled = true;
    }

    private void OnImagePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        StopPanning(e.Pointer);
        e.Handled = true;
    }

    private void OnImagePointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        StopPanning(null);
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
            return;

        switch (e.Key)
        {
            case Key.OemPlus:
            case Key.Add:
                ApplyZoom(_zoom * ZoomStep, null);
                e.Handled = true;
                break;
            case Key.OemMinus:
            case Key.Subtract:
                ApplyZoom(_zoom / ZoomStep, null);
                e.Handled = true;
                break;
            case Key.D0:
            case Key.NumPad0:
                ResetViewport();
                e.Handled = true;
                break;
        }
    }

    private void ApplyZoom(double requestedZoom, Point? focusPoint)
    {
        var nextZoom = Math.Clamp(requestedZoom, MinZoom, MaxZoom);
        if (Math.Abs(nextZoom - _zoom) < 0.001)
            return;

        if (focusPoint is { } focus)
        {
            var center = new Point(ImageViewport.Bounds.Width / 2, ImageViewport.Bounds.Height / 2);
            var ratio = nextZoom / _zoom;
            _panX = (focus.X - center.X) * (1 - ratio) + _panX * ratio;
            _panY = (focus.Y - center.Y) * (1 - ratio) + _panY * ratio;
        }

        _zoom = nextZoom;
        ApplyViewportTransform();
    }

    private void ResetViewport()
    {
        _zoom = 1.0;
        _panX = 0;
        _panY = 0;
        ApplyViewportTransform();
    }

    private void ApplyViewportTransform()
    {
        _imageScaleTransform.ScaleX = _zoom;
        _imageScaleTransform.ScaleY = _zoom;
        _imageTranslateTransform.X = _panX;
        _imageTranslateTransform.Y = _panY;
        ResetScaleButton.Content = $"{_zoom * 100:0}%";
    }

    private void StopPanning(IPointer? pointer)
    {
        if (!_isPanning)
            return;

        _isPanning = false;
        pointer?.Capture(null);
    }

    private void OnPageDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DataContext is ProjectEditorViewModel { CanImportPages: true } &&
            e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private async void OnPageDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not ProjectEditorViewModel { CanImportPages: true } vm)
            return;

        var files = e.DataTransfer.TryGetFiles();
        if (files == null)
            return;

        e.Handled = true;
        await vm.ImportPagesAsync(files.Where(file => file.Path.IsFile).Select(file => file.Path.LocalPath).ToArray());
    }

    private void OnReorderHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { DataContext: PageInfo page } handle ||
            DataContext is not ProjectEditorViewModel { CanEditContent: true } editor ||
            !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            return;

        _reorderPress = e;
        _reorderStart = e.GetPosition(this);
        editor.SelectedPage = page;
        e.Pointer.Capture(handle);
        e.Handled = true;
    }

    private async void OnReorderHandleMoved(object? sender, PointerEventArgs e)
    {
        if (_reorderPress is not { } press || sender is not Border { DataContext: PageInfo page } handle ||
            !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            return;

        var movement = e.GetPosition(this) - _reorderStart;
        if (Math.Abs(movement.X) < 4 && Math.Abs(movement.Y) < 4)
            return;

        _reorderPress = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        _draggedPage = page;
        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(PageReorderFormat, "page"));
        try
        {
            await DragDrop.DoDragDropAsync(press, transfer, DragDropEffects.Move);
        }
        finally
        {
            _draggedPage = null;
            ClearReorderTarget();
        }
    }

    private void OnReorderHandleReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_reorderPress is null)
            return;
        _reorderPress = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnReorderCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _reorderPress = null;

    private void OnReorderDragOver(object? sender, DragEventArgs e)
    {
        if (_draggedPage is null || !e.DataTransfer.Contains(PageReorderFormat) ||
            sender is not Control { DataContext: PageInfo target } row ||
            DataContext is not ProjectEditorViewModel { CanEditContent: true })
            return;

        ClearReorderTarget();
        var canDrop = !ReferenceEquals(_draggedPage, target);
        e.DragEffects = canDrop ? DragDropEffects.Move : DragDropEffects.None;
        if (canDrop)
        {
            _reorderTarget = row;
            row.Classes.Add(e.GetPosition(row).Y < row.Bounds.Height / 2 ? "dropBefore" : "dropAfter");
        }
        e.Handled = true;
    }

    private void OnReorderDragLeave(object? sender, DragEventArgs e)
    {
        if (ReferenceEquals(sender, _reorderTarget))
            ClearReorderTarget();
    }

    private async void OnReorderDrop(object? sender, DragEventArgs e)
    {
        if (_draggedPage is not { } page || !e.DataTransfer.Contains(PageReorderFormat) ||
            sender is not Control { DataContext: PageInfo target } row ||
            DataContext is not ProjectEditorViewModel { CanEditContent: true } editor)
            return;

        e.Handled = true;
        ClearReorderTarget();
        if (ReferenceEquals(page, target))
            return;

        var insertionIndex = editor.Pages.IndexOf(target);
        if (e.GetPosition(row).Y >= row.Bounds.Height / 2)
            insertionIndex++;
        if (editor.Pages.IndexOf(page) < insertionIndex)
            insertionIndex--;
        await editor.MovePageAsync(page, insertionIndex);
    }

    private void ClearReorderTarget()
    {
        _reorderTarget?.Classes.Remove("dropBefore");
        _reorderTarget?.Classes.Remove("dropAfter");
        _reorderTarget = null;
    }
}
