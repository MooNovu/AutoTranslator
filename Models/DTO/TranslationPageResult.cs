using AutoTranslator.Models.Enums;
using System;
using System.Collections.Generic;

namespace AutoTranslator.Models.DTO;

public sealed class TranslationPageResult
{
    public int Version { get; set; } = 1;
    public string SourceImageFileName { get; set; } = string.Empty;
    public long SourceImageLength { get; set; }
    public long SourceImageLastWriteUtcTicks { get; set; }
    public Language SourceLanguage { get; set; }
    public Language TargetLanguage { get; set; }
    public string OcrSignature { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public List<OcrBlockData> Blocks { get; set; } = [];
}
