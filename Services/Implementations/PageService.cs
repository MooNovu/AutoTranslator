using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using AutoTranslator.ViewModels.EditorModels;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public enum PageStatus
{
    Original,
    Cleaned,
    Done
}

public class PageService : IPageService
{
    private const string PageOrderFileName = ".page-order.json";

    public async Task AddPageAsync(Project project, int chapter, int page, Stream stream)
    {
        var chapterFolder = FindChapter(project, chapter);

        var fileName = ProjectHelper.FormatPageFile(page, false);
        var path = Path.Combine(chapterFolder, fileName);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";

        using var image = await Image.LoadAsync(stream);
        if (image.Metadata.DecodedImageFormat is not (PngFormat or JpegFormat or WebpFormat))
            throw new UnknownImageFormatException("Expected a PNG, JPEG or WebP image.");

        try
        {
            await image.SaveAsPngAsync(temporaryPath);
            File.Move(temporaryPath, path);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
    public int GetNextPageNumber(Project project, int chapterNumber)
    {
        // An entry left by a deleted page must not be inherited by a new import.
        return GetPages(project, chapterNumber).Select(page => page.Number)
            .Concat(ReadPageOrder(FindChapter(project, chapterNumber)))
            .DefaultIfEmpty()
            .Max() + 1;
    }
    public string? GetPageImagePath(
        Project project,
        int chapterNumber,
        int pageNumber,
        PageStatus status)
    {
        var chapterDir = ProjectHelper.FindChapterDirectory(project, chapterNumber);
        if (chapterDir == null)
            return null;

        var suffix = status switch
        {
            PageStatus.Original => ProjectHelper.OriginalImageSuffix,
            PageStatus.Cleaned => ProjectHelper.CleanedImageSuffix,
            PageStatus.Done => ProjectHelper.TranslatedImageSuffix,
            _ => throw new System.NotImplementedException(),
        };


        var fileName = $"{pageNumber:D3}{suffix}.png";

        var fullPath = Path.Combine(chapterDir, fileName);

        return File.Exists(fullPath)
            ? fullPath
            : null;
    }
    public async Task<bool> MarkTranslatedAsync(Project project, int chapter, int page, Stream stream)
    {
        var chapterFolder = FindChapter(project, chapter);

        var fileName = ProjectHelper.FormatPageFile(page, true);
        var path = Path.Combine(chapterFolder, fileName);

        await using var fs = new FileStream(path, FileMode.Create);
        await stream.CopyToAsync(fs);

        return true;
    }

    public Task DeletePageAsync(Project project, int chapterNumber, int pageNumber)
    {
        var chapterFolder = FindChapter(project, chapterNumber);
        var pagePrefix = pageNumber.ToString("D3");
        var files = new[]
        {
            $"{pagePrefix}{ProjectHelper.OriginalImageSuffix}{ProjectHelper.ImageExtension}",
            $"{pagePrefix}{ProjectHelper.CleanedImageSuffix}{ProjectHelper.ImageExtension}",
            $"{pagePrefix}{ProjectHelper.TranslatedImageSuffix}{ProjectHelper.ImageExtension}",
            $"{pagePrefix}{ProjectHelper.OcrResultSuffix}.json",
            $"{pagePrefix}{ProjectHelper.TranslationResultSuffix}.json"
        };

        foreach (var fileName in files)
        {
            var path = Path.Combine(chapterFolder, fileName);
            if (File.Exists(path))
                File.Delete(path);
        }

        foreach (var temporaryFile in Directory.EnumerateFiles(
                     chapterFolder,
                     $"{pagePrefix}*.json.*.tmp"))
        {
            File.Delete(temporaryFile);
        }

        return Task.CompletedTask;
    }

    private static string FindChapter(Project project, int number)
    {
        return ProjectHelper.FindChapterDirectory(project, number)
            ?? throw new DirectoryNotFoundException();
    }

    public List<PageInfo> GetPages(Project project, int chapterNumber)
    {
        var result = new List<PageInfo>();

        var chapterDir = ProjectHelper.FindChapterDirectory(project, chapterNumber);
        if (chapterDir == null)
            return result;

        var files = Directory.GetFiles(chapterDir, $"*{ProjectHelper.OriginalImageSuffix}.*");

        foreach (var file in files)
        {
            var fileName = Path.GetFileNameWithoutExtension(file);

            var numberPart = fileName.Replace(ProjectHelper.OriginalImageSuffix, "");

            if (!int.TryParse(numberPart, out int pageNumber))
                continue;

            var translatedPath = file.Replace(ProjectHelper.OriginalImageSuffix, ProjectHelper.TranslatedImageSuffix);

            result.Add(new PageInfo(pageNumber, File.Exists(translatedPath)));
        }

        var pagesByNumber = result.OrderBy(page => page.Number)
            .ToDictionary(page => page.Number);
        var ordered = new List<PageInfo>(result.Count);
        foreach (var number in ReadPageOrder(chapterDir))
        {
            if (pagesByNumber.Remove(number, out var page))
                ordered.Add(page);
        }

        ordered.AddRange(pagesByNumber.Values.OrderBy(page => page.Number));
        for (var index = 0; index < ordered.Count; index++)
            ordered[index].Position = index + 1;
        return ordered;
    }

    public void SavePageOrder(Project project, int chapterNumber, IReadOnlyList<int> pageNumbers)
    {
        var path = Path.Combine(FindChapter(project, chapterNumber), PageOrderFileName);
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(pageNumbers, JsonOptionsProvider.Default));
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static int[] ReadPageOrder(string chapterDirectory)
    {
        var path = Path.Combine(chapterDirectory, PageOrderFileName);
        if (!File.Exists(path))
            return [];

        try
        {
            return JsonSerializer.Deserialize<int[]>(File.ReadAllText(path)) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
