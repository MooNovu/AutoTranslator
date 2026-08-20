using AutoTranslator.Models;
using AutoTranslator.Models.DTO;
using AutoTranslator.Services.Exception;
using AutoTranslator.Services.Interfaces;
using AutoTranslator.Services.Static;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace AutoTranslator.Services.Llm;

public sealed class OpenAiCompatibleLlmService : ILlmService
{
    private readonly HttpClient _httpClient;
    private readonly LlmSettings _settings;
    private readonly ILocalizationService _localization;
    private readonly Uri _baseUri;

    public OpenAiCompatibleLlmService(
        HttpClient httpClient,
        LlmSettings settings,
        ILocalizationService localization)
    {
        _httpClient = httpClient;
        _settings = settings;
        _localization = localization;
        _baseUri = CreateBaseUri(settings.Connection.BaseUrl);
    }

    public async Task<LlmResponse> TranslateAsync(
        LlmRequest request,
        CancellationToken cancellationToken = default)
    {
        string? rawLlmResponse = null;

        var body = new Dictionary<string, object?>
        {
            ["model"] = _settings.Connection.Model,
            ["temperature"] = _settings.Temperature,
            ["max_tokens"] = _settings.MaxTokens,
            ["stream"] = false,
            ["messages"] = new[]
            {
                new { role = "system", content = request.SystemPrompt },
                new { role = "user", content = request.UserPrompt }
            }
        };

        if (LlmProviderDetector.IsDeepSeek(_settings.Connection.BaseUrl))
        {
            body["thinking"] = new
            {
                type = _settings.DeepSeek.ThinkingEnabled ? "enabled" : "disabled"
            };

            if (_settings.DeepSeek.ThinkingEnabled)
            {
                body["reasoning_effort"] = _settings.DeepSeek.ReasoningEffort
                    .ToString()
                    .ToLowerInvariant();
            }
        }

        using var httpRequest = CreateRequest(HttpMethod.Post, "chat/completions");
        httpRequest.Content = JsonContent.Create(body);

        try
        {
            using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);

            using var json = await ReadJsonAsync(response, cancellationToken);
            var choice = json.RootElement.GetProperty("choices")[0];
            var message = choice.GetProperty("message");
            rawLlmResponse = message.TryGetProperty("content", out var content) &&
                             content.ValueKind == JsonValueKind.String
                ? content.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(rawLlmResponse))
            {
                var finishReason = choice.TryGetProperty("finish_reason", out var finishReasonElement)
                    ? finishReasonElement.GetString() ?? "unknown"
                    : "unknown";
                var reasoningCharacters = message.TryGetProperty("reasoning_content", out var reasoningContent) &&
                                          reasoningContent.ValueKind == JsonValueKind.String
                    ? reasoningContent.GetString()?.Length ?? 0
                    : 0;
                var reasoningTokens = TryGetReasoningTokens(json.RootElement);

                throw new JsonException(
                    $"The LLM returned an empty response. Finish reason: {finishReason}; " +
                    $"reasoning tokens: {reasoningTokens?.ToString() ?? "unknown"}; " +
                    $"reasoning characters: {reasoningCharacters}.");
            }

            return LlmResponseParser.Parse(rawLlmResponse, request.ResponseKind);
        }
        catch (LlmException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException ex)
        {
            throw new LlmException(Loc("Llm_Error_Timeout"), true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException(Loc("Llm_Error_Connect", ex.Message), true, ex);
        }
        catch (JsonException ex)
        {
            var message = Loc("Llm_Error_Invalid_Json");
            message += $"{Environment.NewLine}{Environment.NewLine}";
            message += Loc("Llm_Debug_Parser_Error", ex.Message);

            if (rawLlmResponse is not null)
            {
                message += $"{Environment.NewLine}{Environment.NewLine}";
                message += Loc("Llm_Debug_Raw_Response");
                message += Environment.NewLine;
                message += LimitDebugOutput(rawLlmResponse);
            }

            throw new LlmException(message, true, ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new LlmException(Loc("Llm_Error_Invalid_Response"), false, ex);
        }
        catch (KeyNotFoundException ex)
        {
            throw new LlmException(Loc("Llm_Error_Missing_Content"), false, ex);
        }
    }

    public async Task<IReadOnlyList<string>> GetAvailableModelsAsync(
        CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(HttpMethod.Get, "models");

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            await EnsureSuccessAsync(response, cancellationToken);

            using var json = await ReadJsonAsync(response, cancellationToken);
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new LlmException(Loc("Llm_Error_Model_List_Format"), false);

            return data.EnumerateArray()
                .Select(item => item.TryGetProperty("id", out var id) ? id.GetString() : null)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (LlmException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException ex)
        {
            throw new LlmException(Loc("Llm_Error_Timeout"), true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException(Loc("Llm_Error_Connect", ex.Message), true, ex);
        }
        catch (JsonException ex)
        {
            throw new LlmException(Loc("Llm_Error_Invalid_Json"), false, ex);
        }
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativePath)
    {
        var request = new HttpRequestMessage(method, new Uri(_baseUri, relativePath));
        if (!string.IsNullOrWhiteSpace(_settings.Connection.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                _settings.Connection.ApiKey.Trim());
        }

        return request;
    }

    private Uri CreateBaseUri(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new LlmException(Loc("Llm_Error_Invalid_Url"), false);
        }

        var normalized = uri.AbsoluteUri.TrimEnd('/');
        const string completionsPath = "/chat/completions";
        if (normalized.EndsWith(completionsPath, StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^completionsPath.Length];

        return new Uri(normalized.TrimEnd('/') + "/", UriKind.Absolute);
    }

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    private async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var details = ExtractErrorMessage(responseBody);
        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => Loc("Llm_Error_Unauthorized"),
            HttpStatusCode.Forbidden => Loc("Llm_Error_Forbidden"),
            HttpStatusCode.NotFound => Loc("Llm_Error_Not_Found"),
            (HttpStatusCode)429 => Loc("Llm_Error_Rate_Limit"),
            _ => Loc("Llm_Error_Http", (int)response.StatusCode, response.ReasonPhrase ?? string.Empty)
        };

        if (!string.IsNullOrWhiteSpace(details))
            message += $" {details}";

        var canRetry = response.StatusCode == HttpStatusCode.RequestTimeout ||
                       (int)response.StatusCode >= 500;
        throw new LlmException(message, canRetry);
    }

    private string Loc(string key, params object[] args)
    {
        var value = _localization[key];
        return args.Length == 0 ? value : string.Format(value, args);
    }

    private string LimitDebugOutput(string value)
    {
        const int maxLength = 12000;
        if (value.Length <= maxLength)
            return value;

        return value[..maxLength] + Environment.NewLine + Loc("Llm_Debug_Response_Truncated");
    }

    private static string? ExtractErrorMessage(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return null;

        try
        {
            using var json = JsonDocument.Parse(responseBody);
            if (json.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.String)
                    return error.GetString();
                if (error.TryGetProperty("message", out var message))
                    return message.GetString();
            }
        }
        catch (JsonException)
        {
            // Some compatible APIs return a plain-text error page.
        }

        const int maxLength = 300;
        var compact = responseBody.ReplaceLineEndings(" ").Trim();
        return compact.Length <= maxLength ? compact : compact[..maxLength] + "…";
    }

    private static long? TryGetReasoningTokens(JsonElement root)
    {
        if (!root.TryGetProperty("usage", out var usage) ||
            !usage.TryGetProperty("completion_tokens_details", out var details) ||
            !details.TryGetProperty("reasoning_tokens", out var reasoningTokens) ||
            !reasoningTokens.TryGetInt64(out var value))
        {
            return null;
        }

        return value;
    }
}
