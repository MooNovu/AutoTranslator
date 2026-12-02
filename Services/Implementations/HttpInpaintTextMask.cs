using OpenCvSharp;
using System;

namespace AutoTranslator.Services.Implementations;

internal static class HttpInpaintTextMask
{
    public static Mat ToGrayscale(Mat source)
    {
        var gray = new Mat();
        source.ConvertTo(gray, MatType.CV_8U, source.Depth() == MatType.CV_16U ? 1.0 / 257 : 1);
        if (gray.Channels() == 3)
            Cv2.CvtColor(gray, gray, ColorConversionCodes.BGR2GRAY);

        return gray;
    }

    public static bool TryAddRegion(Mat gray, Mat pageMask, Rect bounds, int padding)
    {
        int textSize = Math.Min(bounds.Width, bounds.Height);
        if (textSize <= 0)
            return false;

        const int outlineAllowance = 3;
        int radius = Math.Max(Math.Max(0, padding) + outlineAllowance, (int)Math.Round(textSize * 0.041));
        int fringeRadius = Math.Clamp((int)Math.Round(textSize * 0.02), 2, 4);
        // OCR rectangles can cut through slanted letters and their outlines.
        int searchMargin = Math.Max(Math.Max(6, radius + 2), (int)Math.Round(textSize * 0.42));
        var expanded = new Rect(bounds.X - searchMargin, bounds.Y - searchMargin,
            bounds.Width + 2 * searchMargin, bounds.Height + 2 * searchMargin);
        var cropBounds = expanded.Intersect(new Rect(0, 0, gray.Width, gray.Height));
        if (cropBounds.Width <= 0 || cropBounds.Height <= 0)
            return false;

        using var crop = new Mat(gray, cropBounds);
        var localBounds = new Rect(bounds.X - cropBounds.X, bounds.Y - cropBounds.Y, bounds.Width, bounds.Height);
        using var dark = new Mat();
        using var light = new Mat();
        double threshold = Cv2.Threshold(crop, dark, 0, 255, ThresholdTypes.Otsu | ThresholdTypes.BinaryInv);
        Cv2.MinMaxLoc(crop, out double minimum, out double maximum);
        // Select the interior of the strokes. Dilation picks up the antialiasing and nearby outline.
        Cv2.Threshold(crop, dark, threshold - (threshold - minimum) * 0.24, 255, ThresholdTypes.BinaryInv);
        Cv2.Threshold(crop, light, threshold + (maximum - threshold) * 0.24, 255, ThresholdTypes.Binary);

        double darkScore = SelectComponents(dark, localBounds, textSize);
        double lightScore = SelectComponents(light, localBounds, textSize);
        if (Math.Max(darkScore, lightScore) < Math.Max(4, textSize * (double)textSize * 0.025))
            return false;

        var selected = darkScore >= lightScore ? dark : light;
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(2 * radius + 1, 2 * radius + 1));
        Cv2.Dilate(selected, selected, kernel);
        IncludeStrokeFringe(crop, selected, fringeRadius);

        using var maskRegion = new Mat(pageMask, cropBounds);
        Cv2.BitwiseOr(maskRegion, selected, maskRegion);
        return true;
    }

    private static void IncludeStrokeFringe(Mat crop, Mat mask, int radius)
    {
        // Recover narrow dark and light details next to a stroke, including detached edge pixels.
        // Bound the search to a narrow halo so that the mask cannot follow a line across the crop.
        using var neighbourhood = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(2 * radius + 1, 2 * radius + 1));
        using var halo = new Mat();
        Cv2.Dilate(mask, halo, neighbourhood);

        using var detail = new Mat();
        Cv2.MedianBlur(crop, detail, 2 * radius + 3);
        Cv2.Absdiff(crop, detail, detail);
        const int minimumLocalContrast = 24;
        Cv2.Threshold(detail, detail, minimumLocalContrast, 255, ThresholdTypes.Binary);

        using var nearbyStroke = new Mat();
        Cv2.BitwiseAnd(detail, mask, nearbyStroke);
        Cv2.Dilate(nearbyStroke, nearbyStroke, neighbourhood);
        Cv2.BitwiseAnd(detail, nearbyStroke, detail);

        using var pixel = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(3, 3));
        Cv2.Dilate(detail, detail, pixel);
        Cv2.BitwiseAnd(detail, halo, detail);
        Cv2.BitwiseOr(mask, detail, mask);
    }

    private static double SelectComponents(Mat binary, Rect bounds, int textSize)
    {
        using var labels = new Mat();
        using var stats = new Mat();
        using var centers = new Mat();
        int count = Cv2.ConnectedComponentsWithStats(binary, labels, stats, centers, PixelConnectivity.Connectivity8);
        var selected = new byte[count];
        double scaleArea = textSize * (double)textSize;
        double score = 0;

        var components = stats.AsRows<int>();
        var centroids = centers.AsRows<double>();
        for (int label = 1; label < count; label++)
        {
            var component = components[label];
            int left = component[(int)ConnectedComponentsTypes.Left];
            int top = component[(int)ConnectedComponentsTypes.Top];
            int width = component[(int)ConnectedComponentsTypes.Width];
            int height = component[(int)ConnectedComponentsTypes.Height];
            int area = component[(int)ConnectedComponentsTypes.Area];
            double x = centroids[label][0];
            double y = centroids[label][1];

            // Background and neighbouring line art often continue through the crop boundary.
            if (left == 0 || top == 0 || left + width == binary.Width || top + height == binary.Height ||
                width > bounds.Width + 0.45 * textSize || height > bounds.Height + 0.35 * textSize)
                continue;

            if (x < bounds.Left - 0.25 * textSize || x > bounds.Right + 0.25 * textSize ||
                y < bounds.Top - 0.12 * textSize || y > bounds.Bottom + 0.12 * textSize ||
                area < Math.Max(3, scaleArea * 0.006) || Math.Max(width, height) < Math.Max(2, textSize * 0.10))
                continue;

            selected[label] = byte.MaxValue;
            if (height >= 0.24 * textSize && area >= 0.012 * scaleArea &&
                x >= bounds.Left - 0.14 * textSize && x <= bounds.Right + 0.14 * textSize &&
                y >= bounds.Top && y <= bounds.Bottom)
                score += Math.Min(area, 0.28 * scaleArea);
        }

        var labelRows = labels.AsRows<int>();
        var maskRows = binary.AsRows<byte>();
        for (int y = 0; y < maskRows.Count; y++)
        {
            var maskRow = maskRows[y];
            var labelRow = labelRows[y];
            for (int x = 0; x < maskRow.Length; x++)
                maskRow[x] = selected[labelRow[x]];
        }
        return score;
    }
}
