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
    public async Task<IReadOnlyList<string>> PickFontFilesAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
            return [];

        var owner = desktop.Windows.FirstOrDefault(window => window.IsActive) ?? desktop.MainWindow;
        if (owner is null)
            return [];

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import fonts",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Font files")
                {
                    Patterns = ["*.ttf", "*.otf"],
                    MimeTypes = ["font/ttf", "font/otf", "application/x-font-ttf", "application/x-font-opentype"]
                }
            ]
        });

        return files.Select(file => file.Path.LocalPath).ToList();
    }
}
