namespace Parley.Core;

/// Где в переводе, который ещё дописывается, кончается очередной кусок для озвучки (как в Parakey).
/// Предложение озвучивается, как только готово; длинное — уже с запятой, чтобы голос не ждал конца.
public static class SpokenChunks
{
    /// Кусок без конца предложения отдаём на запятой, если он не короче этого.
    public const int CommaAfter = 30;

    /// Конец первого готового куска в text начиная с start (индекс после знака) или null.
    /// Знак засчитывается, только когда за ним уже пришёл пробел: «3.5» и «e.g.» не режем посреди.
    public static int? NextEnd(string text, int start)
    {
        var length = 0;
        for (var i = start; i < text.Length; i++)
        {
            length++;
            if (i + 1 >= text.Length || !char.IsWhiteSpace(text[i + 1])) continue;
            var c = text[i];
            if (".!?…".Contains(c) && length > 1) return i + 1;
            if (",;:—".Contains(c) && length >= CommaAfter) return i + 1;
        }
        return null;
    }

    /// Новые готовые куски из частичного перевода; sent — сколько символов уже отдано.
    public static IEnumerable<string> Take(string partial, ref int sent)
    {
        var chunks = new List<string>();
        while (NextEnd(partial, sent) is { } end)
        {
            var chunk = partial[sent..end].Trim();
            sent = end;
            if (chunk.Length > 0) chunks.Add(chunk);
        }
        return chunks;
    }
}

/// Ваша озвучка, вернувшаяся звуком со стороны собеседника, — не его реплика (как в Parakey).
public static class EchoFilter
{
    /// Большинство (60%) слов фразы есть в каком-то из ваших недавних переводов.
    /// Короткую фразу («Okay») считаем эхом, только если перевод был ровно таким же.
    public static bool IsEcho(string heard, IEnumerable<string> recentMine)
    {
        var words = Words(heard);
        if (words.Count == 0) return false;
        foreach (var translation in recentMine)
        {
            var said = Words(translation);
            if (words.Count < 3)
            {
                if (words.SequenceEqual(said)) return true;
                continue;
            }
            var set = said.ToHashSet();
            if ((double)words.Count(set.Contains) / words.Count >= 0.6) return true;
        }
        return false;
    }

    private static List<string> Words(string text) =>
        [.. new string(text.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)];
}
