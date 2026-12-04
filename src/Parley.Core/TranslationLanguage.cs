namespace Parley.Core;

/// Языки субтитров и озвучки — тот же набор, что в Parakey.
public enum TranslationLanguage
{
    English, German, French, Spanish, Italian, Ukrainian, Russian, Chinese, Japanese,
}

public static class TranslationLanguageExtensions
{
    public static string Title(this TranslationLanguage language) => language switch
    {
        TranslationLanguage.English => "Английский",
        TranslationLanguage.German => "Немецкий",
        TranslationLanguage.French => "Французский",
        TranslationLanguage.Spanish => "Испанский",
        TranslationLanguage.Italian => "Итальянский",
        TranslationLanguage.Ukrainian => "Украинский",
        TranslationLanguage.Russian => "Русский",
        TranslationLanguage.Chinese => "Китайский",
        TranslationLanguage.Japanese => "Японский",
        _ => throw new ArgumentOutOfRangeException(nameof(language)),
    };

    /// Для промпта: «Переведи на английский язык».
    public static string PromptName(this TranslationLanguage language) => language.Title().ToLowerInvariant();
}
