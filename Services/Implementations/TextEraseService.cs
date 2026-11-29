using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using Microsoft.Extensions.Logging;
using OpenCvSharp;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ImageSharpRectangle = SixLabors.ImageSharp.Rectangle;
using OpenCvRectangle = OpenCvSharp.Rect;

namespace AutoTranslator.Services.Implementations;

public class TextEraseService(
    ISettingsService settingsService,
    ILogger<TextEraseService> logger) : ITextEraseService
{
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<TextEraseService> _logger = logger;

    public Task<string> EraseTextAsync(
        string imagePath,
        List<MergedBlock> blocks,
        CancellationToken cancellationToken = default)
    {
        var method = _settingsService.Settings.TextErasing.Method;

        _logger.LogInformation(
            "Erasing text from {ImagePath} using {Method}",
            imagePath,
            method);

        return method switch
        {
            TextErasingMethod.WhiteFill =>
                EraseWithWhiteFillAsync(imagePath, blocks, cancellationToken),
            TextErasingMethod.OpenCvFsrFast or TextErasingMethod.OpenCvTelea or TextErasingMethod.OpenCvNavierStokes =>
                Task.Run(
                    () => EraseWithOpenCv(imagePath, blocks, method, cancellationToken),
                    cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, null)
        };
    }

    private static async Task<string> EraseWithWhiteFillAsync(
        string imagePath,
        List<MergedBlock> blocks,
        CancellationToken cancellationToken)
    {
        using var image = await Image.LoadAsync<Rgba32>(imagePath, cancellationToken)
            .ConfigureAwait(false);

        foreach (var block in blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rect = new ImageSharpRectangle(
                block.Bounds.X,
                block.Bounds.Y,
                block.Bounds.Width,
                block.Bounds.Height);

            image.Mutate(ctx => ctx.Fill(Color.White, rect));
        }

        string outputPath = GetOutputPath(imagePath);
        await image.SaveAsync(outputPath, cancellationToken).ConfigureAwait(false);
        return outputPath;
    }

    private string EraseWithOpenCv(
        string imagePath,
        List<MergedBlock> blocks,
        TextErasingMethod method,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var loaded = Cv2.ImRead(imagePath, ImreadModes.Unchanged);
        if (loaded.Empty())
            throw new InvalidOperationException($"Unable to load image: {imagePath}");

        using var source = ToSupportedInpaintImage(loaded, out var alphaChannel);
        using (alphaChannel)
        using (var mask = BuildMask(source.Size(), blocks, cancellationToken))
        using (var cleaned = new Mat())
        {
            if (method == TextErasingMethod.OpenCvFsrFast)
            {
                InpaintWithFsrFast(source, mask, cleaned);
            }
            else
            {
                var inpaintType = method == TextErasingMethod.OpenCvNavierStokes
                    ? InpaintTypes.NS
                    : InpaintTypes.Telea;
                Cv2.Inpaint(source, mask, cleaned, _settingsService.Settings.TextErasing.InpaintRadius, inpaintType);
            }
            cancellationToken.ThrowIfCancellationRequested();

            string outputPath = GetOutputPath(imagePath);
            if (alphaChannel is null)
            {
                if (!Cv2.ImWrite(outputPath, cleaned))
                    throw new IOException($"Unable to save image: {outputPath}");
            }
            else
            {
                using var cleanedWithAlpha = new Mat();
                Cv2.CvtColor(cleaned, cleanedWithAlpha, ColorConversionCodes.BGR2BGRA);
                Cv2.InsertChannel(alphaChannel, cleanedWithAlpha, 3);

                if (!Cv2.ImWrite(outputPath, cleanedWithAlpha))
                    throw new IOException($"Unable to save image: {outputPath}");
            }

            return outputPath;
        }
    }

    private static void InpaintWithFsrFast(Mat source, Mat mask, Mat cleaned)
    {
        source.CopyTo(cleaned);
        if (Cv2.CountNonZero(mask) == 0)
            return;

        // XPhoto marks known pixels with a nonzero value.
        using var validPixels = new Mat();
        Cv2.BitwiseNot(mask, validPixels);
        using var restored = new Mat();
        using var converted = new Mat();
        bool is16Bit = source.Depth() == MatType.CV_16U;
        if (is16Bit)
            source.ConvertTo(converted, MatType.CV_8U, 1.0 / 257);

        OpenCvSharp.XPhoto.CvXPhoto.Inpaint(
            is16Bit ? converted : source, validPixels, restored, OpenCvSharp.XPhoto.InpaintTypes.FSR_FAST);

        if (is16Bit)
            restored.ConvertTo(restored, source.Type(), 257);

        restored.CopyTo(cleaned, mask);
    }

    private Mat BuildMask(
        OpenCvSharp.Size imageSize,
        List<MergedBlock> blocks,
        CancellationToken cancellationToken)
    {
        var mask = new Mat(imageSize, MatType.CV_8UC1, Scalar.Black);
        int padding = _settingsService.Settings.TextErasing.MaskPadding;

        foreach (var block in blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (block.OriginalBlocks.Count == 0)
            {
                DrawMaskRectangle(
                    mask,
                    block.Bounds.X,
                    block.Bounds.Y,
                    block.Bounds.Width,
                    block.Bounds.Height,
                    padding);
                continue;
            }

            foreach (var word in block.OriginalBlocks)
            {
                DrawMaskRectangle(
                    mask,
                    word.X,
                    word.Y,
                    word.Width,
                    word.Height,
                    padding);
            }
        }

        return mask;
    }

    private static void DrawMaskRectangle(
        Mat mask,
        int x,
        int y,
        int width,
        int height,
        int padding)
    {
        int left = Math.Max(0, x - padding);
        int top = Math.Max(0, y - padding);
        int right = Math.Min(mask.Width, x + width + padding);
        int bottom = Math.Min(mask.Height, y + height + padding);

        if (right <= left || bottom <= top)
            return;

        Cv2.Rectangle(
            mask,
            new OpenCvRectangle(left, top, right - left, bottom - top),
            Scalar.White,
            -1);
    }

    private static Mat ToSupportedInpaintImage(Mat loaded, out Mat? alphaChannel)
    {
        alphaChannel = null;

        if (loaded.Channels() is 1 or 3)
            return loaded.Clone();

        if (loaded.Channels() == 4)
        {
            alphaChannel = new Mat();
            Cv2.ExtractChannel(loaded, alphaChannel, 3);

            var bgr = new Mat();
            Cv2.CvtColor(loaded, bgr, ColorConversionCodes.BGRA2BGR);
            return bgr;
        }

        throw new InvalidOperationException(
            $"Unsupported image channel count: {loaded.Channels()}");
    }

    private static string GetOutputPath(string imagePath) =>
        Path.Combine(
            Path.GetDirectoryName(imagePath)!,
            ProjectHelper.FromOrigToCleaned(Path.GetFileName(imagePath)));
}
