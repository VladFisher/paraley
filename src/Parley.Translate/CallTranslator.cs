using Parley.Core;

namespace Parley.Translate;

/// Перевод реплик звонка через OpenRouter или Ollama — по настройкам на момент вызова.
public sealed class CallTranslator(Prompts prompts, Func<AppSettings> settings, OpenRouterClient openRouter, OllamaClient ollama) : ITranslator
{
    public async Task<string> TranslateIncomingAsync(
        string line, TranslationLanguage language, IReadOnlyList<string> context, CancellationToken cancel)
    {
        var answer = await CompleteAsync(CallPrompt.IncomingSystem(prompts, language), CallPrompt.User(line, context), cancel);
        var result = CallPrompt.Clean(answer);
        if (result.Length == 0) throw new TranslationException("Модель вернула пустой перевод");
        return result;
    }

    /// Потоком: onPartial получает весь перевод, готовый к этому моменту, — его озвучивают по предложениям.
    public async Task<string> TranslateOutgoingAsync(
        string line, TranslationLanguage language, IReadOnlyList<string> context, Action<string> onPartial, CancellationToken cancel)
    {
        var s = settings();
        var system = CallPrompt.OutgoingSystem(prompts, language);
        var user = CallPrompt.User(line, context);
        void Partial(string text) => onPartial(CallPrompt.Clean(text));
        var answer = s.Translation == TranslationProvider.OpenRouter
            ? await openRouter.StreamAsync(s.OpenRouterModel, system, user, Partial, TimeSpan.FromSeconds(20), cancel)
            : await ollama.StreamAsync(s.OllamaModel, system, user, Partial, TimeSpan.FromSeconds(60), cancel);
        var result = CallPrompt.Clean(answer);
        if (result.Length == 0) throw new TranslationException("Модель вернула пустой перевод");
        return result;
    }

    private Task<string> CompleteAsync(string system, string user, CancellationToken cancel)
    {
        var s = settings();
        return s.Translation == TranslationProvider.OpenRouter
            ? openRouter.CompleteAsync(s.OpenRouterModel, system, user, TimeSpan.FromSeconds(20), cancel)
            : ollama.CompleteAsync(s.OllamaModel, system, user, TimeSpan.FromSeconds(60), cancel);
    }
}
