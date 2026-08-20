using AutoTranslator.ViewModels.Pages;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using System;

namespace AutoTranslator;


public partial class ProjectEditorView : Window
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

    public ProjectEditorView()
    {
        InitializeComponent();
        _imageScaleTransform = new ScaleTransform();
        _imageTranslateTransform = new TranslateTransform();
        ZoomableImage.RenderTransform = _imageScaleTransform;
        ImagePanHost.RenderTransform = _imageTranslateTransform;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is ProjectEditorViewModel vm && vm.IsTranslating)
            vm.CancelTranslationCommand.Execute(null);

        base.OnClosed(e);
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
        if (e.DataTransfer.Contains(DataFormat.File))
            e.DragEffects = DragDropEffects.Copy;
        else
            e.DragEffects = DragDropEffects.None;
    }

    private async void OnPageDrop(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
            return;

        var files = e.DataTransfer.TryGetFiles();
        if (files == null)
            return;

        foreach (var file in files)
        {
            if (file.Path.LocalPath is { } path &&
                DataContext is ProjectEditorViewModel vm)
            {
                await vm.AddPageFromFileAsync(path);
            }
        }
    }
}
