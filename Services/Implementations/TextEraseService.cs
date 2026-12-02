using AutoTranslator.Models;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Exception;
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
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using ImageSharpRectangle = SixLabors.ImageSharp.Rectangle;
using OpenCvRectangle = OpenCvSharp.Rect;

namespace AutoTranslator.Services.Implementations;

public class TextEraseService(
    ISettingsService settingsService,
    ILocalizationService localizationService,
    IHttpClientFactory httpClientFactory,
    ILogger<TextEraseService> logger) : ITextEraseService
{
    internal const string InpaintingClientName = "InpaintingClient";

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
            TextErasingMethod.OpenCvFsrFast or TextErasingMethod.OpenCvTelea or
            TextErasingMethod.OpenCvNavierStokes or TextErasingMethod.HttpApi =>
                Task.Run(
                    () => EraseWithMaskAsync(imagePath, blocks, method, cancellationToken),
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
        var temporaryPath = $"{outputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await image.SaveAsPngAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
        return outputPath;
    }

    private async Task<string> EraseWithMaskAsync(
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
        using (var mask = new Mat(source.Size(), MatType.CV_8UC1, Scalar.Black))
        using (var cleaned = new Mat())
        {
            PopulateMask(mask, blocks, method == TextErasingMethod.HttpApi ? source : null, cancellationToken);

            if (method == TextErasingMethod.HttpApi)
            {
                await InpaintWithHttpApiAsync(imagePath, source, mask, cleaned, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (method == TextErasingMethod.OpenCvFsrFast)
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
            using var cleanedWithAlpha = new Mat();
            if (alphaChannel is not null)
            {
                Cv2.CvtColor(cleaned, cleanedWithAlpha, ColorConversionCodes.BGR2BGRA);
                Cv2.InsertChannel(alphaChannel, cleanedWithAlpha, 3);
            }

            SaveCleanedImage(alphaChannel is null ? cleaned : cleanedWithAlpha, outputPath, cancellationToken);
            return outputPath;
        }
    }

    private async Task InpaintWithHttpApiAsync(
        string imagePath, Mat source, Mat mask, Mat cleaned, CancellationToken cancellationToken)
    {
        source.CopyTo(cleaned);
        if (Cv2.CountNonZero(mask) == 0)
            return;

        var settings = _settingsService.Settings.TextErasing;
        if (!InpaintingApiEndpoint.TryCreate(settings.ApiUrl, out var endpoint))
            throw new ServiceException(localizationService["Text_Erasing_Http_Api_Invalid_Url"]);

        if (!Cv2.ImEncode(".png", mask, out var maskBytes))
            throw new IOException("Unable to encode the inpainting mask.");
        using var client = httpClientFactory.CreateClient(InpaintingClientName);
        using var content = new MultipartFormDataContent();
        await using var image = File.OpenRead(imagePath);
        var imageContent = new StreamContent(image);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(imageContent, "file", Path.GetFileName(imagePath));
        var maskContent = new ByteArrayContent(maskBytes);
        maskContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(maskContent, "mask", "mask.png");
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = content };
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());

        byte[] responseBytes;
        try
        {
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new ServiceException(
                    string.Format(localizationService["Text_Erasing_Http_Api_Http_Error"], (int)response.StatusCode));
            if (response.Content.Headers.ContentType?.MediaType != "image/png")
                throw new ServiceException(localizationService["Text_Erasing_Http_Api_Invalid_Response"]);

            responseBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new ServiceException(localizationService["Text_Erasing_Http_Api_Unavailable"], inner: ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServiceException(localizationService["Text_Erasing_Http_Api_Timeout"], inner: ex);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (responseBytes.Length == 0)
            throw new ServiceException(localizationService["Text_Erasing_Http_Api_Invalid_Response"]);

        var readMode = source.Channels() == 1 ? ImreadModes.Grayscale : ImreadModes.Color;
        using var restored = Cv2.ImDecode(responseBytes, readMode);
        if (restored.Empty() || restored.Size() != source.Size())
            throw new ServiceException(localizationService["Text_Erasing_Http_Api_Invalid_Response"]);

        if (source.Depth() == MatType.CV_16U)
            restored.ConvertTo(restored, source.Type(), 257);
        restored.CopyTo(cleaned, mask);
    }

    private static void SaveCleanedImage(Mat image, string outputPath, CancellationToken cancellationToken)
    {
        string temporaryPath = outputPath + $".{Guid.NewGuid():N}" + Path.GetExtension(outputPath);
        try
        {
            if (!Cv2.ImWrite(temporaryPath, image))
                throw new IOException($"Unable to save image: {outputPath}");
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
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

    private void PopulateMask(
        Mat mask,
        List<MergedBlock> blocks,
        Mat? source,
        CancellationToken cancellationToken)
    {
        int padding = _settingsService.Settings.TextErasing.MaskPadding;
        using var gray = source is null ? null : HttpInpaintTextMask.ToGrayscale(source);

        foreach (var block in blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (block.OriginalBlocks.Count == 0)
            {
                AddRegion(block.Bounds.X, block.Bounds.Y, block.Bounds.Width, block.Bounds.Height);
                continue;
            }

            foreach (var word in block.OriginalBlocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddRegion(word.X, word.Y, word.Width, word.Height);
            }
        }

        void AddRegion(int x, int y, int width, int height)
        {
            var bounds = new OpenCvRectangle(x, y, width, height);
            if (gray is null || !HttpInpaintTextMask.TryAddRegion(gray, mask, bounds, padding))
                DrawMaskRectangle(mask, x, y, width, height, padding);
        }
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
