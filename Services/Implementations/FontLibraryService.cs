using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using SixLabors.Fonts;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public sealed class FontLibraryService(ISettingsService settings) : IFontLibraryService
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".ttf", ".otf" };

    public string FontsFolder => settings.Settings.FontsFolder;

    public IReadOnlyList<FontLibraryItem> GetFonts()
    {
        Directory.CreateDirectory(FontsFolder);
        return Directory.EnumerateFiles(FontsFolder)
            .Where(path => SupportedExtensions.Contains(Path.GetExtension(path)))
            .Select(TryReadFont)
            .Where(font => font is not null)
            .Cast<FontLibraryItem>()
            .OrderBy(font => font.FamilyName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(font => font.FileName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<FontImportResult> ImportAsync(
        IEnumerable<string> sourcePaths,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(FontsFolder);
        var imported = 0;
        var skipped = 0;

        foreach (var sourcePath in sourcePaths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(sourcePath) ||
                !SupportedExtensions.Contains(Path.GetExtension(sourcePath)) ||
                TryReadFont(sourcePath) is null)
            {
                skipped++;
                continue;
            }

            var destinationPath = Path.Combine(FontsFolder, Path.GetFileName(sourcePath));
            if (File.Exists(destinationPath))
            {
                skipped++;
                continue;
            }

            await using var source = File.OpenRead(sourcePath);
            await using var destination = new FileStream(
                destinationPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                useAsync: true);
            await source.CopyToAsync(destination, cancellationToken);
            imported++;
        }

        return new FontImportResult(imported, skipped);
    }

    public void Delete(string fileName)
    {
        var safeName = Path.GetFileName(fileName);
        if (!string.Equals(safeName, fileName, StringComparison.Ordinal))
            throw new ArgumentException("Invalid font file name.", nameof(fileName));

        var path = Path.GetFullPath(Path.Combine(FontsFolder, safeName));
        var root = Path.GetFullPath(FontsFolder) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Font path is outside the font library.");

        if (File.Exists(path))
            File.Delete(path);
    }

    private static FontLibraryItem? TryReadFont(string path)
    {
        try
        {
            var collection = new FontCollection();
            var family = collection.Add(path);
            return new FontLibraryItem(Path.GetFileName(path), family.Name);
        }
        catch
        {
            return null;
        }
    }
}
