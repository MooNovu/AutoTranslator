using AutoTranslator.Models.Enums;
using AutoTranslator.Services.Static;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;

namespace AutoTranslator.Models;

public enum OcrProvider 
{
    HttpApi,
    TesseractLocal
}
public class AppSettings
{
    public string? ProjectsFolder { get; set; }
    [JsonIgnore] public string ProjectFolder => string.IsNullOrWhiteSpace(ProjectsFolder)
        ? ApplicationPaths.DefaultProjectsDirectory
        : Path.GetFullPath(ProjectsFolder);
    [JsonIgnore] public string AssetFolder => Path.Combine(AppContext.BaseDirectory, "Assets");
    [JsonIgnore] public string FontsFolder => Path.Combine(AssetFolder, "Fonts");
    [JsonIgnore] public string LocalizationFolder => Path.Combine(AssetFolder, "Localization");
    [JsonIgnore] public Localizations Localizations { get; set; }
    public Language InterfaceLanguage { get; set; } = Language.Russian;
    public string? DefaultFontFileName { get; set; } = "AnimeAce2.ttf";
    public bool ShowLlmErrorDetails { get; set; }

    public OcrSettings Ocr { get; set; } = new();
    public LlmSettings Llm { get; set; } = new();
    public List<LlmConnectionPreset> LlmConnectionPresets { get; set; } = [];
    public TextErasingSettings TextErasing { get; set; } = new();
}
public readonly struct Localizations(string localizationPath)
{
    private readonly string _path = localizationPath;
    public string Get(Language language)
    {
        return language switch
        {
            Language.Russian => Russian,
            Language.English => English,
            Language.Japanese => Japanese,
            Language.Korean => Korean,
            Language.Chinese => Chinese,
            Language.German => German,
            Language.French => French,
            Language.Spanish => Spanish,
            _ => throw new NotImplementedException(),
        };
    }
    public readonly string Russian => Path.Combine(_path, "Russian.json");
    public readonly string English => Path.Combine(_path, "English.json");
    public readonly string Japanese => Path.Combine(_path, "Japanese.json");
    public readonly string Korean => Path.Combine(_path, "Korean.json");
    public readonly string Chinese => Path.Combine(_path, "Chinese.json");
    public readonly string German => Path.Combine(_path, "German.json");
    public readonly string French => Path.Combine(_path, "French.json");
    public readonly string Spanish => Path.Combine(_path, "Spanish.json");
}
public class OcrSettings
{
    public OcrProvider Provider { get; set; } = OcrProvider.HttpApi;

    public string? ApiUrl { get; set; }
    public string? ApiKey { get; set; }

    public string? LocalModelPath { get; set; }
}
public class LlmSettings
{
    public LlmConnectionSettings Connection { get; set; } = new();
    public DeepSeekLlmSettings DeepSeek { get; set; } = new();
    public bool SimplifiedMode { get; set; }
    public double Temperature { get; set; } = 0.2;
    public int MaxTokens { get; set; } = 16384;
}

public class TextErasingSettings
{
    public const string DefaultApiUrl = "http://127.0.0.1:8002";

    public TextErasingMethod Method { get; set; } = TextErasingMethod.OpenCvFsrFast;
    public int MaskPadding { get; set; } = 2;
    public int InpaintRadius { get; set; } = 3;
    public string? ApiUrl { get; set; } = DefaultApiUrl;
    public string? ApiKey { get; set; }
}

public class DeepSeekLlmSettings
{
    public bool ThinkingEnabled { get; set; }
    public DeepSeekReasoningEffort ReasoningEffort { get; set; } = DeepSeekReasoningEffort.High;
}

public class LlmConnectionSettings
{
    public string BaseUrl { get; set; } = "http://localhost:11434/v1";
    public string Model { get; set; } = "gemma3:12b";
    public string ApiKey { get; set; } = string.Empty;
}

public class LlmConnectionPreset
{
    public string Name { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
}
