using AutoTranslator.Models;
using SixLabors.ImageSharp;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AutoTranslator.Services.Static;

public static class OcrGrouping
{
    public static List<MergedBlock> MergeTextBlocks(
        List<OcrWord> blocks,
        int verticalThreshold = 20,
        int horizontalThreshold = 30,
        double minConfidence = 0.8)
    {
        if (blocks == null || blocks.Count == 0)
            return [];

        var sorted = blocks.Where(block => block.Confidence >= minConfidence)
            .OrderBy(block => block.Y)
            .ThenBy(block => block.X);
        var groups = new List<List<OcrWord>>();

        foreach (var line in sorted)
        {
            List<OcrWord>? bestGroup = null;
            var bestDistance = (Horizontal: double.PositiveInfinity, Vertical: int.MaxValue);
            foreach (var group in groups)
            {
                var previousLine = group[^1];
                int verticalGap = line.Y - (previousLine.Y + previousLine.Height);
                int horizontalOverlap = Math.Min(line.X + line.Width, previousLine.X + previousLine.Width)
                    - Math.Max(line.X, previousLine.X);

                // Compare consecutive lines so a wide block cannot pull in a neighboring column.
                double requiredOverlap = Math.Min(line.Width, previousLine.Width) * 0.2;
                if (verticalGap >= verticalThreshold || horizontalOverlap <= 0 || horizontalOverlap < requiredOverlap)
                    continue;

                double centerDistance = Math.Abs(
                    (line.X + line.Width / 2.0) - (previousLine.X + previousLine.Width / 2.0));
                var distance = (centerDistance, Math.Abs(verticalGap));
                if (distance.CompareTo(bestDistance) >= 0)
                    continue;

                bestDistance = distance;
                bestGroup = group;
            }

            if (bestGroup is null)
                groups.Add([line]);
            else
                bestGroup.Add(line);
        }

        var merged = new List<MergedBlock>(groups.Count);
        foreach (var group in groups)
        {
            int left = group.Min(line => line.X);
            int top = group[0].Y;
            int right = group.Max(line => line.X + line.Width);
            int bottom = group.Max(line => line.Y + line.Height);
            merged.Add(new MergedBlock
            {
                Text = string.Join(" ", group.Select(line => line.Text.Trim())),
                Bounds = new Rectangle(left, top, right - left, bottom - top),
                Confidence = group.Average(line => line.Confidence),
                OriginalBlocks = group
            });
        }

        return merged;
    }
}
