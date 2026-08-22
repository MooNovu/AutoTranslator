using AutoTranslator.Models.Enums;

namespace AutoTranslator.Models.DTO;
public record ProjectCreateDTO(
    string Name,
    Language SourceLanguage,
    Language TargetLanguage,
    string? FontFileName = null);
