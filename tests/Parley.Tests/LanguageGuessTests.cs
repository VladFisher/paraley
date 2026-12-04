using Parley.Core;

namespace Parley.Tests;

public class LanguageGuessTests
{
    [Theory]
    [InlineData(TranslationLanguage.Russian, "Давайте перенесём релиз на пятницу.", true)]
    [InlineData(TranslationLanguage.Russian, "Then let's move the release to Friday.", false)]
    [InlineData(TranslationLanguage.Russian, "Привіт, як справи? Їдемо завтра.", false)]
    [InlineData(TranslationLanguage.Ukrainian, "Привіт, як справи? Їдемо завтра.", true)]
    [InlineData(TranslationLanguage.English, "Then let's move the release to Friday and keep Thursday.", true)]
    [InlineData(TranslationLanguage.English, "Wir können das Release nicht am Donnerstag machen.", false)]
    [InlineData(TranslationLanguage.German, "Wir können das Release nicht am Donnerstag machen.", true)]
    [InlineData(TranslationLanguage.Chinese, "我们下周四发布新版本。", true)]
    [InlineData(TranslationLanguage.Japanese, "来週の木曜日にリリースします。", true)]
    [InlineData(TranslationLanguage.Chinese, "来週の木曜日にリリースします。", false)]
    [InlineData(TranslationLanguage.English, "OK", false)]
    [InlineData(TranslationLanguage.Russian, "123", false)]
    public void Detects(TranslationLanguage language, string text, bool expected) =>
        Assert.Equal(expected, LanguageGuess.IsIn(language, text));
}
