using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace AutoTranslator.Models.Enums;

public sealed class LlmConnectionPresetDisplayConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            LlmConnectionPreset.OllamaLocal => "Ollama (локально)",
            LlmConnectionPreset.OpenAi => "OpenAI",
            LlmConnectionPreset.Custom => "Другой OpenAI-compatible API",
            _ => value?.ToString() ?? string.Empty
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
