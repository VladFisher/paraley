namespace Parley.Translate;

/// Ошибка перевода с понятным пользователю текстом — его показывает окно субтитров.
public sealed class TranslationException(string message, Exception? inner = null) : Exception(message, inner);
