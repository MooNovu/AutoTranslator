using System;
using System.Diagnostics.CodeAnalysis;

namespace AutoTranslator.Services.Static;

internal static class InpaintingApiEndpoint
{
    public static bool TryCreate(string? baseUrl, [NotNullWhen(true)] out Uri? endpoint)
    {
        endpoint = null;
        if (!Uri.TryCreate(baseUrl?.Trim(), UriKind.Absolute, out var address) ||
            address.Scheme is not ("http" or "https") ||
            string.IsNullOrEmpty(address.Host) ||
            !string.IsNullOrEmpty(address.UserInfo) ||
            !string.IsNullOrEmpty(address.Query) ||
            !string.IsNullOrEmpty(address.Fragment))
        {
            return false;
        }

        endpoint = new UriBuilder(address)
        {
            Path = address.AbsolutePath.TrimEnd('/') + "/inpaint"
        }.Uri;
        return true;
    }
}
