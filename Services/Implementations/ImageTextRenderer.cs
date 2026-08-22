using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using Microsoft.Extensions.Logging;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public class ImageTextRenderer(ISettingsService settings, ILogger<ImageTextRenderer> logger) : IImageTextRenderer
{
    private readonly ILogger<ImageTextRenderer> _logger = logger;
    private readonly string _fontsFolder = settings.Settings.FontsFolder;

    public Task DrawTextBlocksAsync(
        string imagePath,
        string outputPath,
        List<MergedBlock> blocks, 
        string? fontName = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => DrawTextBlocks(imagePath, outputPath, blocks, fontName, cancellationToken),
            cancellationToken);
    }

    private void DrawTextBlocks(
        string imagePath,
        string outputPath,
        List<MergedBlock> blocks,
        string? fontName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        _logger.LogInformation("Starting text rendering for image: {ImagePath}, output: {OutputPath}, blocks count: {BlockCount}", 
            imagePath, outputPath, blocks?.Count ?? 0);

        if (blocks == null || blocks.Count == 0)
        {
            _logger.LogWarning("No text blocks to render");
            File.Copy(imagePath, outputPath, overwrite: true);
            return;
        }

        FontCollection fontCollection = new();
        FontFamily fallbackFont = SystemFonts.Get("Arial");
        FontFamily actualFontFamily;

        if (!string.IsNullOrEmpty(fontName))
        {
            try
            {
                var safeFontName = Path.GetFileName(fontName);
                if (!string.Equals(safeFontName, fontName, StringComparison.Ordinal))
                    throw new InvalidOperationException("Invalid font file name.");

                string fontPath = Path.Combine(_fontsFolder, safeFontName);
                if (!File.Exists(fontPath)) throw new FileNotFoundException("Font not found", fontPath);

                fontCollection.Add(fontPath);

                _logger.LogInformation("Using font {FontPath}", fontPath);
                actualFontFamily = fontCollection.Families.First();
            }
            catch (System.Exception)
            {
                _logger.LogError("Font {FontName} is unavailable, using fallback font", fontName);
                actualFontFamily = fallbackFont;
            }
        }
        else
        {
            _logger.LogInformation("Using default font");
            actualFontFamily = fallbackFont;
        }


        try
        {
            if (!File.Exists(imagePath))
            {
                _logger.LogError("Source image not found: {ImagePath}", imagePath);
                throw new FileNotFoundException("Source image not found", imagePath);
            }

            using var image = Image.Load<Rgba32>(imagePath);

            _logger.LogDebug("Image loaded successfully. Size: {Width}x{Height}", image.Width, image.Height);

            var textColors = blocks.ToDictionary(
                block => block,
                block => DetermineTextColor(image, block.Bounds, cancellationToken));

            image.Mutate(ctx =>
            {
                int renderedCount = 0;
                foreach (var block in blocks)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (block == null || string.IsNullOrWhiteSpace(block.Text))
                    {
                        _logger.LogDebug("Skipping empty block at index {BlockIndex}", renderedCount);
                        continue;
                    }

                    _logger.LogDebug("Drawing block {BlockIndex}: '{TextPreview}' at position [{X},{Y}] size [{Width}x{Height}]",
                        renderedCount,
                        block.Text.Length > 30 ? string.Concat(block.Text.AsSpan(0, 27), "...") : block.Text,
                        block.Bounds.X, block.Bounds.Y, block.Bounds.Width, block.Bounds.Height);

                    DrawTextInRectangle(
                        ctx,
                        block.Text,
                        block.Bounds,
                        actualFontFamily,
                        textColors[block]);
                    renderedCount++;
                }
                _logger.LogDebug("Successfully rendered {RenderedCount} of {TotalCount} text blocks", renderedCount, blocks.Count);
            });

            cancellationToken.ThrowIfCancellationRequested();
            image.SaveAsPng(outputPath);

            _logger.LogInformation("Text rendering completed successfully. Output saved to: {OutputPath}", outputPath);
        }
        catch (System.Exception ex)
        {
            _logger.LogError(ex, "Error during text rendering for image: {ImagePath}", imagePath);
            throw;
        }
    }

    private void DrawTextInRectangle(
        IImageProcessingContext image,
        string text,
        Rectangle bounds, 
        FontFamily fontFamily,
        Color color)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        float fontSize = bounds.Height;
        RichTextOptions textOptions;
        Font font;


        FontRectangle textSize;
        do
        {
            fontSize -= 1f;

            font = new Font(fontFamily, fontSize, FontStyle.Bold);

            textOptions = new RichTextOptions(font)
            {
                WrappingLength = bounds.Width,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                WordBreaking = WordBreaking.Standard
            };

            textSize = TextMeasurer.MeasureSize(text, textOptions);
        } 
        while ((textSize.Height > bounds.Height ||
                  textSize.Width > bounds.Width) &&
                  fontSize > 6);

        font = new Font(fontFamily, fontSize, FontStyle.Bold);

        textOptions = new RichTextOptions(font)
        {
            WrappingLength = bounds.Width,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            WordBreaking = WordBreaking.Standard,
            LineSpacing = 1.2f,
            Origin = new PointF(bounds.X + bounds.Width / 2f, bounds.Y + bounds.Height / 2f)
        };

        image.DrawText(textOptions, text, color);
    }

    private static Color DetermineTextColor(
        Image<Rgba32> image,
        Rectangle bounds,
        CancellationToken cancellationToken)
    {
        int left = Math.Clamp(bounds.X, 0, image.Width);
        int top = Math.Clamp(bounds.Y, 0, image.Height);
        int right = (int)Math.Clamp((long)bounds.X + bounds.Width, 0, image.Width);
        int bottom = (int)Math.Clamp((long)bounds.Y + bounds.Height, 0, image.Height);

        if (right <= left || bottom <= top)
            return Color.Black;

        long red = 0;
        long green = 0;
        long blue = 0;
        long pixelCount = 0;

        image.ProcessPixelRows(accessor =>
        {
            for (int y = top; y < bottom; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = accessor.GetRowSpan(y);

                for (int x = left; x < right; x++)
                {
                    Rgba32 pixel = row[x];

                    // Treat transparent pixels as white, matching the usual page background.
                    red += (pixel.R * pixel.A + 255L * (255 - pixel.A)) / 255;
                    green += (pixel.G * pixel.A + 255L * (255 - pixel.A)) / 255;
                    blue += (pixel.B * pixel.A + 255L * (255 - pixel.A)) / 255;
                    pixelCount++;
                }
            }
        });

        double averageRed = red / (double)pixelCount;
        double averageGreen = green / (double)pixelCount;
        double averageBlue = blue / (double)pixelCount;

        double distanceToBlack =
            averageRed * averageRed +
            averageGreen * averageGreen +
            averageBlue * averageBlue;
        double distanceToWhite =
            Math.Pow(255 - averageRed, 2) +
            Math.Pow(255 - averageGreen, 2) +
            Math.Pow(255 - averageBlue, 2);

        return distanceToBlack < distanceToWhite
            ? Color.White
            : Color.Black;
    }
}

