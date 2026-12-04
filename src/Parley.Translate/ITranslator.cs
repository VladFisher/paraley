using Parley.Core;

namespace Parley.Translate;

/// Перевод реплик. Реализации: OpenRouterTranslator (по умолчанию) и OllamaTranslator — этап 1.
public interface ITranslator
{
    /// Реплика собеседника на язык субтитров.
    Task<string> TranslateIncomingAsync(
        string line, TranslationLanguage language, IReadOnlyList<string> context, CancellationToken cancel);

    /// Ваша реплика на язык озвучки, потоком: onPartial получает весь готовый к этому моменту текст,
    /// чтобы озвучивать по предложениям, не дожидаясь конца.
    Task<string> TranslateOutgoingAsync(
        string line, TranslationLanguage language, IReadOnlyList<string> context,
        Action<string> onPartial, CancellationToken cancel);
}
