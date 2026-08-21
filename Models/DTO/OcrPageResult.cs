using AutoTranslator.Models.Enums;
using System;
using System.Collections.Generic;

namespace AutoTranslator.Models.DTO;

public sealed class OcrPageResult
{
    public int Version { get; set; } = 1;
    public string SourceImageFileName { get; set; } = string.Empty;
    public long SourceImageLength { get; set; }
    public long SourceImageLastWriteUtcTicks { get; set; }
    public Language Language { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<OcrBlockData> Blocks { get; set; } = [];
}

public sealed class OcrBlockData
{
    public string Text { get; set; } = string.Empty;
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double Confidence { get; set; }
    public List<OcrWord> OriginalBlocks { get; set; } = [];
    public bool IsEnabled { get; set; } = true;

    public static OcrBlockData FromMergedBlock(MergedBlock block)
    {
        return new OcrBlockData
        {
            Text = block.Text,
            X = block.Bounds.X,
            Y = block.Bounds.Y,
            Width = block.Bounds.Width,
            Height = block.Bounds.Height,
            Confidence = block.Confidence,
            OriginalBlocks = block.OriginalBlocks,
            IsEnabled = block.IsEnabled
        };
    }

    public MergedBlock ToMergedBlock()
    {
        return new MergedBlock
        {
            Text = Text,
            Bounds = new SixLabors.ImageSharp.Rectangle(X, Y, Width, Height),
            Confidence = Confidence,
            OriginalBlocks = OriginalBlocks ?? [],
            IsEnabled = IsEnabled
        };
    }
}
