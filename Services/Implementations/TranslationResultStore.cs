using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public sealed class TranslationResultStore : ITranslationResultStore
{
    private const int CurrentVersion = 1;

    public async Task<List<MergedBlock>?> LoadAsync(
        string imagePath,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyCollection<MergedBlock> sourceBlocks,
        CancellationToken cancellationToken = default)
    {
        var resultPath = GetResultPath(imagePath);
        if (!File.Exists(resultPath))
            return null;

        var sourceInfo = new FileInfo(imagePath);
        await using var stream = File.OpenRead(resultPath);
        var stored = await JsonSerializer.DeserializeAsync<TranslationPageResult>(
            stream,
            JsonOptionsProvider.Default,
            cancellationToken);

        if (stored is null ||
            stored.Version != CurrentVersion ||
            stored.SourceLanguage != sourceLanguage ||
            stored.TargetLanguage != targetLanguage ||
            stored.SourceImageFileName != sourceInfo.Name ||
            stored.SourceImageLength != sourceInfo.Length ||
            stored.SourceImageLastWriteUtcTicks != sourceInfo.LastWriteTimeUtc.Ticks ||
            stored.OcrSignature != CreateOcrSignature(sourceBlocks) ||
            stored.Blocks.Count != sourceBlocks.Count)
        {
            return null;
        }

        return stored.Blocks.Select(block => block.ToMergedBlock()).ToList();
    }

    public async Task SaveAsync(
        string imagePath,
        Language sourceLanguage,
        Language targetLanguage,
        IReadOnlyCollection<MergedBlock> sourceBlocks,
        IReadOnlyCollection<MergedBlock> translatedBlocks,
        CancellationToken cancellationToken = default)
    {
        var sourceInfo = new FileInfo(imagePath);
        var result = new TranslationPageResult
        {
            Version = CurrentVersion,
            SourceImageFileName = sourceInfo.Name,
            SourceImageLength = sourceInfo.Length,
            SourceImageLastWriteUtcTicks = sourceInfo.LastWriteTimeUtc.Ticks,
            SourceLanguage = sourceLanguage,
            TargetLanguage = targetLanguage,
            OcrSignature = CreateOcrSignature(sourceBlocks),
            Blocks = translatedBlocks.Select(OcrBlockData.FromMergedBlock).ToList()
        };

        var resultPath = GetResultPath(imagePath);
        var temporaryPath = $"{resultPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                useAsync: true))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    result,
                    JsonOptionsProvider.Default,
                    cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, resultPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static string CreateOcrSignature(IReadOnlyCollection<MergedBlock> blocks)
    {
        // Keep the signature independent from editor-only OCR metadata such as IsEnabled.
        // Disabled blocks are filtered before this method, so order and membership still
        // invalidate stale translations while caches created before that flag remain valid.
        var storedBlocks = blocks.Select(block => new
        {
            block.Text,
            X = block.Bounds.X,
            Y = block.Bounds.Y,
            Width = block.Bounds.Width,
            Height = block.Bounds.Height,
            block.Confidence,
            block.OriginalBlocks
        }).ToList();
        var json = JsonSerializer.Serialize(storedBlocks, JsonOptionsProvider.Default);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }

    private static string GetResultPath(string imagePath)
    {
        var directory = Path.GetDirectoryName(imagePath)!;
        var pageName = Path.GetFileNameWithoutExtension(imagePath);

        if (pageName.EndsWith(ProjectHelper.OriginalImageSuffix, StringComparison.OrdinalIgnoreCase))
            pageName = pageName[..^ProjectHelper.OriginalImageSuffix.Length];

        return Path.Combine(directory, $"{pageName}{ProjectHelper.TranslationResultSuffix}.json");
    }
}
