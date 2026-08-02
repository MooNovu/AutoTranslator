using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public sealed class OcrResultStore : IOcrResultStore
{
    private const int CurrentVersion = 1;

    public async Task<List<MergedBlock>?> LoadAsync(
        string imagePath,
        Language language,
        CancellationToken cancellationToken = default)
    {
        var resultPath = GetResultPath(imagePath);
        if (!File.Exists(resultPath))
            return null;

        var sourceInfo = new FileInfo(imagePath);
        await using var stream = File.OpenRead(resultPath);
        var stored = await JsonSerializer.DeserializeAsync<OcrPageResult>(
            stream,
            JsonOptionsProvider.Default,
            cancellationToken);

        if (stored is null ||
            stored.Version != CurrentVersion ||
            stored.Language != language ||
            stored.SourceImageFileName != sourceInfo.Name ||
            stored.SourceImageLength != sourceInfo.Length ||
            stored.SourceImageLastWriteUtcTicks != sourceInfo.LastWriteTimeUtc.Ticks)
        {
            return null;
        }

        return stored.Blocks.Select(block => block.ToMergedBlock()).ToList();
    }

    public async Task SaveAsync(
        string imagePath,
        Language language,
        IReadOnlyCollection<MergedBlock> blocks,
        CancellationToken cancellationToken = default)
    {
        var sourceInfo = new FileInfo(imagePath);
        var result = new OcrPageResult
        {
            Version = CurrentVersion,
            SourceImageFileName = sourceInfo.Name,
            SourceImageLength = sourceInfo.Length,
            SourceImageLastWriteUtcTicks = sourceInfo.LastWriteTimeUtc.Ticks,
            Language = language,
            Blocks = blocks.Select(OcrBlockData.FromMergedBlock).ToList()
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

    private static string GetResultPath(string imagePath)
    {
        var directory = Path.GetDirectoryName(imagePath)!;
        var pageName = Path.GetFileNameWithoutExtension(imagePath);

        if (pageName.EndsWith(ProjectHelper.OriginalImageSuffix, StringComparison.OrdinalIgnoreCase))
            pageName = pageName[..^ProjectHelper.OriginalImageSuffix.Length];

        return Path.Combine(directory, $"{pageName}{ProjectHelper.OcrResultSuffix}.json");
    }
}
