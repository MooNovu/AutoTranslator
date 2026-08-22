using AutoTranslator.Models.Enums;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AutoTranslator.Models;

/// <summary>
/// Модель проекта перевода комикса
/// </summary>
public class Project
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? FontFileName { get; set; }
    [JsonIgnore]
    public string? FolderPath { get; set; }
    public DateTime LastModified { get; set; }
    [JsonIgnore]
    public int ChapterCount { get; set; }
    [JsonIgnore]
    public int TotalPageCount { get; set; }
    [JsonIgnore]
    public double TranslationProgress { get; set; }
    public Language SourceLanguage { get; set; } = Language.Japanese;
    public Language TargetLanguage { get; set; } = Language.Russian;
    public Dictionary<string, string> TranslationDictionary { get; set; } = [];
    [JsonIgnore]
    public string LastModifiedFormatted => LastModified.ToString("dd.MM.yyyy HH:mm");
}
