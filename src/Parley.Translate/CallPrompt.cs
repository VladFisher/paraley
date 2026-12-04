using Parley.Core;

namespace Parley.Translate;

/// Сообщения для модели и очистка её ответа — так же, как CallTranslator в Parakey.
public static class CallPrompt
{
    public static string IncomingSystem(Prompts prompts, TranslationLanguage language) =>
        prompts.Incoming.Replace("{language}", language.PromptName());

    public static string OutgoingSystem(Prompts prompts, TranslationLanguage language) =>
        prompts.Outgoing.Replace("{language}", language.PromptName());

    /// Реплика в &lt;line&gt;, предыдущие — в &lt;context&gt;, только если они есть.
    public static string User(string line, IReadOnlyList<string> context)
    {
        var user = context.Count == 0 ? "" : $"<context>\n{string.Join("\n", context)}\n</context>\n";
        return user + $"<line>{line}</line>";
    }

    /// Модель иногда повторяет теги — убираем их и пробелы по краям.
    public static string Clean(string answer) =>
        answer.Replace("<line>", "").Replace("</line>", "").Trim();
}
