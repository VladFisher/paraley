using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Parley.Translate;

/// Ollama: /api/chat без потока, без размышлений. Модель держим в памяти весь звонок (keep_alive 10m),
/// иначе каждая фраза ждала бы её загрузки.
public sealed class OllamaClient(HttpClient http, Func<string> baseUrl)
{
    /// Ответ потоком (NDJSON): onPartial получает весь текст, готовый к этому моменту.
    public async Task<string> StreamAsync(string model, string system, string user, Action<string> onPartial,
        TimeSpan timeout, CancellationToken cancel, int context = 2048)
    {
        if (string.IsNullOrWhiteSpace(model)) throw new TranslationException("Не выбрана модель Ollama — укажите её в настройках");
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }),
            ["stream"] = true,
            ["think"] = false,
            ["keep_alive"] = "10m",
            ["options"] = new JsonObject { ["temperature"] = 0, ["num_ctx"] = context },
        };
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timer.CancelAfter(timeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(baseUrl()), "/api/chat"))
            {
                Content = JsonContent.Create(body),
            };
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timer.Token);
            if (!response.IsSuccessStatusCode)
                throw new TranslationException($"Ollama: HTTP {(int)response.StatusCode}");
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(timer.Token));
            var text = new System.Text.StringBuilder();
            while (await reader.ReadLineAsync(timer.Token) is { } line)
            {
                if (line.Length == 0) continue;
                var chunk = JsonNode.Parse(line);
                if (chunk?["error"]?.GetValue<string>() is { } error) throw new TranslationException($"Ollama: {error}");
                if (chunk?["message"]?["content"]?.GetValue<string>() is { Length: > 0 } delta)
                {
                    text.Append(delta);
                    onPartial(text.ToString());
                }
                if (chunk?["done"]?.GetValue<bool>() == true) break;
            }
            return text.ToString();
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new TranslationException("Ollama не ответила вовремя");
        }
        catch (HttpRequestException error)
        {
            throw new TranslationException("Ollama не запущена", error);
        }
    }

    public async Task<string> CompleteAsync(string model, string system, string user, TimeSpan timeout, CancellationToken cancel, int context = 2048)
    {
        if (string.IsNullOrWhiteSpace(model)) throw new TranslationException("Не выбрана модель Ollama — укажите её в настройках");
        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }),
            ["stream"] = false,
            ["think"] = false,
            ["keep_alive"] = "10m",
            ["options"] = new JsonObject { ["temperature"] = 0, ["num_ctx"] = context },
        };
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timer.CancelAfter(timeout);
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync(new Uri(new Uri(baseUrl()), "/api/chat"), body, timer.Token);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new TranslationException("Ollama не ответила вовремя");
        }
        catch (HttpRequestException error)
        {
            throw new TranslationException("Ollama не запущена", error);
        }
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancel);
            if (!response.IsSuccessStatusCode)
            {
                var message = JsonNode.Parse(text)?["error"]?.GetValue<string>();
                throw new TranslationException(message is null ? $"Ollama: HTTP {(int)response.StatusCode}" : $"Ollama: {message}");
            }
            return JsonNode.Parse(text)?["message"]?["content"]?.GetValue<string>()
                ?? throw new TranslationException("Ollama вернула пустой ответ");
        }
    }
}
