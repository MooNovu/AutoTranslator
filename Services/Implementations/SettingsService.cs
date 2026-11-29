using AutoTranslator.Models;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Implementations;

public class SettingsService : ISettingsService
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    public AppSettings Settings { get; private set; } = new();

    public SettingsService()
    {
        _filePath = ApplicationPaths.SettingsFilePath;
    }

    public async Task LoadAsync()
    {
        if (!File.Exists(_filePath))
        {
            Settings = new AppSettings();
            Settings.Localizations = new(Settings.LocalizationFolder);
            await SaveAsync();
            return;
        }

        var json = await File.ReadAllTextAsync(_filePath);
        Settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptionsProvider.Default) ?? new AppSettings();
        Settings.Localizations = new(Settings.LocalizationFolder);
    }

    public Task SaveAsync() => SaveAsync(Settings);

    public async Task SaveAsync(AppSettings settings)
    {
        await _saveLock.WaitAsync();
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptionsProvider.Default);
            var temporaryPath = _filePath + ".tmp";
            await File.WriteAllTextAsync(temporaryPath, json);
            File.Move(temporaryPath, _filePath, overwrite: true);
            Settings = settings;
        }
        finally
        {
            _saveLock.Release();
        }
    }
}
