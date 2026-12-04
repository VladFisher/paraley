namespace Parley.Core;

/// Реплика уже на языке субтитров — тогда её не переводим. Без системного распознавателя языка:
/// по письменности (кириллица, иероглифы, кана) и по частым словам для латиницы.
/// Сомнение — false: лишний перевод лучше пропущенного.
public static class LanguageGuess
{
    private static readonly Dictionary<TranslationLanguage, HashSet<string>> CommonWords = new()
    {
        [TranslationLanguage.English] = Set("the and is are you we to of it that this for not have with what be was i"),
        [TranslationLanguage.German] = Set("der die das und ist nicht ich wir sie es ein eine zu mit auf für den dem auch"),
        [TranslationLanguage.French] = Set("le la les et est pas je nous vous il un une des du que pour avec ce dans"),
        [TranslationLanguage.Spanish] = Set("el la los las y es no yo nosotros que de un una por para con en lo se"),
        [TranslationLanguage.Italian] = Set("il lo la gli le e è non io noi che di un una per con sono ma"),
    };

    public static bool IsIn(TranslationLanguage language, string text)
    {
        int cyrillic = 0, latin = 0, han = 0, kana = 0;
        bool ukrainian = false, russian = false;
        foreach (var c in text)
        {
            if (c is >= 'Ѐ' and <= 'ӿ')
            {
                cyrillic++;
                if ("іїєґІЇЄҐ".Contains(c)) ukrainian = true;
                if ("ыэъёЫЭЪЁ".Contains(c)) russian = true;
            }
            else if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= 'À' and <= 'ɏ') latin++;
            else if (c is >= '一' and <= '鿿') han++;
            else if (c is >= '぀' and <= 'ヿ') kana++;
        }
        var letters = cyrillic + latin + han + kana;
        if (letters == 0) return false;
        bool Dominant(int count) => count * 10 >= letters * 7;

        return language switch
        {
            TranslationLanguage.Russian => Dominant(cyrillic) && !ukrainian,
            TranslationLanguage.Ukrainian => Dominant(cyrillic) && ukrainian && !russian,
            TranslationLanguage.Chinese => Dominant(han) && kana == 0,
            TranslationLanguage.Japanese => Dominant(han + kana) && kana > 0,
            _ => Dominant(latin) && BestLatin(text) == language,
        };
    }

    private static TranslationLanguage? BestLatin(string text)
    {
        var words = text.ToLowerInvariant()
            .Split([' ', ',', '.', '!', '?', ';', ':', '"', '«', '»', '(', ')', '\n', '\t', '\''], StringSplitOptions.RemoveEmptyEntries);
        TranslationLanguage? best = null;
        int bestScore = 0, second = 0;
        foreach (var (language, set) in CommonWords)
        {
            var score = words.Count(set.Contains);
            if (score > bestScore) { second = bestScore; bestScore = score; best = language; }
            else if (score > second) second = score;
        }
        // Нужен явный перевес: «a», «la», «e» встречаются в нескольких языках.
        return bestScore >= 1 && bestScore > second ? best : null;
    }

    private static HashSet<string> Set(string words) => [.. words.Split(' ')];
}
