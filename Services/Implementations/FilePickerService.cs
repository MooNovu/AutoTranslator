using AutoTranslator.Services.Interfaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public sealed class FilePickerService : IFilePicker
{
    public Task<IReadOnlyList<string>> PickFontFilesAsync() =>
        PickFilesAsync("Import fonts", new FilePickerFileType("Font files")
        {
            Patterns = ["*.ttf", "*.otf"],
            MimeTypes = ["font/ttf", "font/otf", "application/x-font-ttf", "application/x-font-opentype"]
        });

    public Task<IReadOnlyList<string>> PickPageImagesAsync(string title) =>
        PickFilesAsync(title, new FilePickerFileType("PNG, JPEG, WebP")
        {
            Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"],
            MimeTypes = ["image/png", "image/jpeg", "image/webp"]
        });

    private static async Task<IReadOnlyList<string>> PickFilesAsync(string title, FilePickerFileType filter)
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return [];

        var owner = desktop.Windows.FirstOrDefault(window => window.IsActive) ?? desktop.MainWindow;
        if (owner is null)
            return [];

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = [filter]
        });

        return files.Where(file => file.Path.IsFile).Select(file => file.Path.LocalPath).ToList();
    }
}
