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

    /// Пока без потока: onPartial получает готовый перевод один раз. Поток — на этапе 3.
    public async Task<string> TranslateOutgoingAsync(
        string line, TranslationLanguage language, IReadOnlyList<string> context, Action<string> onPartial, CancellationToken cancel)
    {
        var answer = await CompleteAsync(CallPrompt.OutgoingSystem(prompts, language), CallPrompt.User(line, context), cancel);
        var result = CallPrompt.Clean(answer);
        onPartial(result);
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
