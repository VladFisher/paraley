using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Parley.Core;

namespace Parley.Translate;

/// OpenRouter: chat/completions без потока. Размышления отключаем (reasoning.effort = none);
/// модель, которая так не умеет, отвечает 400 — запоминаем её и повторяем без этого параметра (как в Parakey).
public sealed class OpenRouterClient(HttpClient http, Func<string?> apiKey, Func<Uri> apiBase)
{
    private readonly ConcurrentDictionary<string, bool> _plainModels = new();

    public sealed record KeyInfo(string Label, double Usage, double? Limit, bool IsFreeTier);

    public async Task<string> CompleteAsync(string model, string system, string user, TimeSpan timeout, CancellationToken cancel)
    {
        var key = apiKey();
        if (string.IsNullOrWhiteSpace(key)) throw new TranslationException("Нет ключа OpenRouter — укажите его в настройках");

        for (var attempt = 0; ; attempt++)
        {
            var plain = _plainModels.ContainsKey(model);
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(apiBase(), "chat/completions"))
            {
                Content = new StringContent(Body(model, system, user, plain).ToJsonString(), Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Headers.Add("X-Title", "Parley");

            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timer.CancelAfter(timeout);
            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, timer.Token);
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new TranslationException("OpenRouter не ответил вовремя");
            }
            catch (HttpRequestException error)
            {
                throw new TranslationException("Нет связи с OpenRouter", error);
            }

            using (response)
            {
                var text = await response.Content.ReadAsStringAsync(cancel);
                if (response.StatusCode == HttpStatusCode.BadRequest && !plain && attempt == 0)
                {
                    _plainModels[model] = true;
                    Log.Write($"openrouter: {model} rejected reasoning parameter, retrying without it");
                    continue;
                }
                if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, text);
                var content = JsonNode.Parse(text)?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(content)) throw new TranslationException("OpenRouter вернул пустой ответ");
                return content;
            }
        }
    }

    /// Ответ потоком (SSE): onPartial получает весь текст, готовый к этому моменту. Возвращает весь ответ.
    public async Task<string> StreamAsync(string model, string system, string user, Action<string> onPartial,
        TimeSpan timeout, CancellationToken cancel)
    {
        var key = apiKey();
        if (string.IsNullOrWhiteSpace(key)) throw new TranslationException("Нет ключа OpenRouter — укажите его в настройках");
        for (var attempt = 0; ; attempt++)
        {
            var plain = _plainModels.ContainsKey(model);
            var body = Body(model, system, user, plain);
            body["stream"] = true;
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(apiBase(), "chat/completions"))
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Headers.Add("X-Title", "Parley");

            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timer.CancelAfter(timeout);
            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timer.Token);
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new TranslationException("OpenRouter не ответил вовремя");
            }
            catch (HttpRequestException error)
            {
                throw new TranslationException("Нет связи с OpenRouter", error);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    var error = await response.Content.ReadAsStringAsync(cancel);
                    if (response.StatusCode == HttpStatusCode.BadRequest && !plain && attempt == 0)
                    {
                        _plainModels[model] = true;
                        Log.Write($"openrouter: {model} rejected reasoning parameter, retrying without it");
                        continue;
                    }
                    throw Failure(response.StatusCode, error);
                }
                var text = new StringBuilder();
                try
                {
                    using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timer.Token));
                    while (await reader.ReadLineAsync(timer.Token) is { } line)
                    {
                        if (!line.StartsWith("data:", StringComparison.Ordinal)) continue; // «: OPENROUTER PROCESSING» и пустые строки
                        var data = line[5..].Trim();
                        if (data == "[DONE]") break;
                        var chunk = JsonNode.Parse(data);
                        if (chunk?["error"]?["message"]?.GetValue<string>() is { } message)
                            throw new TranslationException($"OpenRouter: {message}");
                        if (chunk?["choices"]?[0]?["delta"]?["content"]?.GetValue<string>() is { Length: > 0 } delta)
                        {
                            text.Append(delta);
                            onPartial(text.ToString());
                        }
                    }
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    throw new TranslationException("OpenRouter не ответил вовремя");
                }
                if (text.Length == 0) throw new TranslationException("OpenRouter вернул пустой ответ");
                return text.ToString();
            }
        }
    }

    /// Проверка ключа: GET /key. null — ключ не подходит.
    public async Task<KeyInfo?> CheckKeyAsync(string key, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(apiBase(), "key"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var response = await http.SendAsync(request, cancel);
        if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
        var text = await response.Content.ReadAsStringAsync(cancel);
        if (!response.IsSuccessStatusCode) throw Failure(response.StatusCode, text);
        var data = JsonNode.Parse(text)?["data"];
        return new KeyInfo(
            data?["label"]?.GetValue<string>() ?? "",
            data?["usage"]?.GetValue<double>() ?? 0,
            data?["limit"]?.GetValue<double?>(),
            data?["is_free_tier"]?.GetValue<bool>() ?? false);
    }

    internal static JsonObject Body(string model, string system, string user, bool plain)
    {
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }),
            ["temperature"] = 0,
        };
        if (!plain) body["reasoning"] = new JsonObject { ["effort"] = "none" };
        return body;
    }

    internal static TranslationException Failure(HttpStatusCode status, string body)
    {
        string? message = null;
        try { message = JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>(); } catch (System.Text.Json.JsonException) { }
        return (int)status switch
        {
            401 => new TranslationException("Ключ OpenRouter не подходит"),
            402 => new TranslationException("На счёте OpenRouter закончились деньги"),
            429 => new TranslationException("OpenRouter просит подождать: слишком много запросов"),
            _ => new TranslationException(message is null ? $"OpenRouter: HTTP {(int)status}" : $"OpenRouter: {message}"),
        };
    }
}
