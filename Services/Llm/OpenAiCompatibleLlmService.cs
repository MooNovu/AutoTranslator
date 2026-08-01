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
using System.Threading.Tasks;

namespace AutoTranslator.Services.Llm;

public sealed class OpenAiCompatibleLlmService : ILlmService
{
    private readonly HttpClient _httpClient;
    private readonly LlmSettings _settings;
    private readonly Uri _baseUri;

    public OpenAiCompatibleLlmService(HttpClient httpClient, LlmSettings settings)
    {
        _httpClient = httpClient;
        _settings = settings;
        _baseUri = CreateBaseUri(settings.Connection.BaseUrl);
    }

    public async Task<LlmResponse> TranslateAsync(LlmRequest request)
    {
        var body = new
        {
            model = _settings.Connection.Model,
            temperature = _settings.Temperature,
            max_tokens = _settings.MaxTokens,
            stream = false,
            messages = new[]
            {
                new { role = "system", content = request.SystemPrompt },
                new { role = "user", content = request.UserPrompt }
            }
        };

        using var httpRequest = CreateRequest(HttpMethod.Post, "chat/completions");
        httpRequest.Content = JsonContent.Create(body);

        try
        {
            using var response = await _httpClient.SendAsync(httpRequest);
            await EnsureSuccessAsync(response);

            using var json = await ReadJsonAsync(response);
            var content = json.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString();

            return LlmResponseParser.Parse(content ?? string.Empty);
        }
        catch (LlmException)
        {
            throw;
        }
        catch (TaskCanceledException ex)
        {
            throw new LlmException("Сервис модели не ответил за отведённое время.", true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException($"Не удалось подключиться к сервису модели: {ex.Message}", true, ex);
        }
        catch (JsonException ex)
        {
            throw new LlmException("Сервис модели вернул некорректный JSON.", false, ex);
        }
        catch (InvalidOperationException ex)
        {
            throw new LlmException("Ответ сервиса модели не соответствует OpenAI-compatible API.", false, ex);
        }
        catch (KeyNotFoundException ex)
        {
            throw new LlmException("В ответе сервиса модели отсутствует текст ответа.", false, ex);
        }
    }

    public async Task<IReadOnlyList<string>> GetAvailableModelsAsync()
    {
        using var request = CreateRequest(HttpMethod.Get, "models");

        try
        {
            using var response = await _httpClient.SendAsync(request);
            await EnsureSuccessAsync(response);

            using var json = await ReadJsonAsync(response);
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new LlmException("Сервис не вернул список моделей в формате OpenAI API.", false);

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
        catch (TaskCanceledException ex)
        {
            throw new LlmException("Сервис модели не ответил за отведённое время.", true, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new LlmException($"Не удалось подключиться к сервису модели: {ex.Message}", true, ex);
        }
        catch (JsonException ex)
        {
            throw new LlmException("Сервис модели вернул некорректный JSON.", false, ex);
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

    private static Uri CreateBaseUri(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new LlmException("Укажите корректный HTTP(S)-адрес API модели.", false);
        }

        var normalized = uri.AbsoluteUri.TrimEnd('/');
        const string completionsPath = "/chat/completions";
        if (normalized.EndsWith(completionsPath, StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^completionsPath.Length];

        return new Uri(normalized.TrimEnd('/') + "/", UriKind.Absolute);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        var responseBody = await response.Content.ReadAsStringAsync();
        var details = ExtractErrorMessage(responseBody);
        var message = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "API отклонил ключ доступа (HTTP 401).",
            HttpStatusCode.Forbidden => "Нет доступа к выбранной модели (HTTP 403).",
            HttpStatusCode.NotFound => "API-адрес или модель не найдены (HTTP 404). Проверьте базовый URL.",
            (HttpStatusCode)429 => "Сервис отклонил запрос из-за ограничения частоты или баланса (HTTP 429).",
            _ => $"Сервис модели вернул HTTP {(int)response.StatusCode} ({response.ReasonPhrase})."
        };

        if (!string.IsNullOrWhiteSpace(details))
            message += $" {details}";

        var canRetry = response.StatusCode == HttpStatusCode.RequestTimeout ||
                       (int)response.StatusCode >= 500;
        throw new LlmException(message, canRetry);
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
}
