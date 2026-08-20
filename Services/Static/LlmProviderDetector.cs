using System;

namespace AutoTranslator.Services.Static;

public static class LlmProviderDetector
{
    public static bool IsDeepSeek(string? baseUrl)
    {
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var uri))
            return false;

        return uri.Host.Equals("deepseek.com", StringComparison.OrdinalIgnoreCase) ||
               uri.Host.EndsWith(".deepseek.com", StringComparison.OrdinalIgnoreCase);
    }
}
