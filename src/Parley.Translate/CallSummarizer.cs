using System.Globalization;
using System.Text;
using Parley.Core;

namespace Parley.Translate;

/// Выжимка звонка моделью синхронного перевода (как в Parakey): суть, договорённости, задачи, открытые вопросы.
/// Длинный звонок сначала сжимается по частям в заметки, потом выжимка делается по заметкам.
public sealed class CallSummarizer(Prompts prompts, Func<AppSettings> settings, OpenRouterClient openRouter, OllamaClient ollama)
{
    private const int PartSize = 20_000;

    public string ModelName
    {
        get
        {
            var s = settings();
            return s.Translation == TranslationProvider.OpenRouter ? s.OpenRouterModel : s.OllamaModel;
        }
    }

    /// onPartial получает весь текст выжимки, готовый к этому моменту, или «Читаю расшифровку: часть 2 из 5…».
    public async Task<string> SummarizeAsync(CallRecord call, Action<string> onPartial, CancellationToken cancel)
    {
        var s = settings();
        var cloud = s.Translation == TranslationProvider.OpenRouter;
        var transcript = call.Transcript(withTranslation: false);
        var source = transcript;
        // Облачная модель читает длинное целиком; локальной хватает 20 тыс. символов.
        var limit = cloud ? 60_000 : PartSize;
        if (transcript.Length > limit)
        {
            var parts = Split(transcript, PartSize);
            var notes = new List<string>();
            for (var i = 0; i < parts.Count; i++)
            {
                onPartial($"Читаю расшифровку: часть {i + 1} из {parts.Count}…");
                var user = $"<transcript>\n{parts[i]}\n</transcript>";
                var note = cloud
                    ? await openRouter.CompleteAsync(s.OpenRouterModel, prompts.SummaryNotes, user, TimeSpan.FromMinutes(5), cancel)
                    : await ollama.CompleteAsync(s.OllamaModel, prompts.SummaryNotes, user, TimeSpan.FromMinutes(5), cancel, Context(user.Length));
                notes.Add($"Часть {i + 1}:\n{note.Trim()}");
            }
            source = string.Join("\n\n", notes);
        }
        var request = Header(call) + $"<transcript>\n{source}\n</transcript>";
        var summary = cloud
            ? await openRouter.StreamAsync(s.OpenRouterModel, prompts.Summary, request, onPartial, TimeSpan.FromMinutes(2), cancel)
            : await ollama.StreamAsync(s.OllamaModel, prompts.Summary, request, onPartial, TimeSpan.FromMinutes(5), cancel, Context(request.Length));
        return summary.Trim();
    }

    /// «Звонок 4 декабря 2026 г., 10:00, длительность 34 мин, участники: Вы, Джон, Майк».
    internal static string Header(CallRecord call)
    {
        var ru = CultureInfo.GetCultureInfo("ru-RU");
        var people = string.Join(", ", new[] { "Вы" }.Concat(call.Participants));
        return $"Звонок {call.Started.ToLocalTime().ToString("d MMMM yyyy, HH:mm", ru)}, " +
               $"длительность {(int)call.Duration.TotalMinutes} мин, участники: {people}\n\n";
    }

    /// Части по границам строк, не длиннее size (строку длиннее size режем как есть).
    internal static List<string> Split(string text, int size)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        foreach (var line in text.Split('\n'))
        {
            if (current.Length > 0 && current.Length + line.Length + 1 > size)
            {
                parts.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0) current.Append('\n');
            current.Append(line);
        }
        if (current.Length > 0) parts.Add(current.ToString());
        return parts;
    }

    /// Контекст локальной модели: текст (~2,5 символа на токен) и запас под инструкцию и ответ.
    private static int Context(int characters) => Math.Min(32_768, Math.Max(4_096, (int)(characters / 2.5) + 4_096));
}
