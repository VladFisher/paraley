using Parley.Core;

namespace Parley.Tests;

public class VoiceOutTests
{
    [Fact]
    public void ChunksSentencesAsTheyComplete()
    {
        var sent = 0;
        Assert.Empty(SpokenChunks.Take("Let's move it", ref sent));
        Assert.Empty(SpokenChunks.Take("Let's move it to Friday.", ref sent)); // за точкой ещё нет пробела
        Assert.Equal(["Let's move it to Friday."], SpokenChunks.Take("Let's move it to Friday. And", ref sent));
        Assert.Equal(24, sent);
    }

    [Fact]
    public void LongClauseGoesOutAtComma()
    {
        var early = 0;
        Assert.Empty(SpokenChunks.Take("Okay, fine and", ref early)); // запятая слишком рано
        var sent = 0;
        var text = "Then we keep Thursday as a buffer for testing, and on Friday";
        Assert.Equal(["Then we keep Thursday as a buffer for testing,"], SpokenChunks.Take(text, ref sent));
    }

    [Fact]
    public void DoesNotCutNumbersOrAbbreviations()
    {
        var sent = 0;
        Assert.Empty(SpokenChunks.Take("It costs 3.5 dollars e.g", ref sent));
    }

    [Theory]
    [InlineData("Then let's move the release to Friday", true)]
    [InlineData("let's move release Friday please", true)]
    [InlineData("We still have two critical bugs", false)]
    [InlineData("Okay", false)]
    [InlineData("Sounds good", true)]
    public void Echo(string heard, bool expected) =>
        Assert.Equal(expected, EchoFilter.IsEcho(heard, ["Then let's move the release to Friday.", "Sounds good."]));

    [Fact]
    public void VoicesForEveryLanguageButJapanese()
    {
        foreach (var language in Enum.GetValues<TranslationLanguage>())
            Assert.Equal(language != TranslationLanguage.Japanese, VoiceCatalog.Pick(language, VoiceGender.Male) is not null);
        Assert.Equal("ru_RU-irina-medium", VoiceCatalog.Pick(TranslationLanguage.Russian, VoiceGender.Female)!.Id);
        Assert.Equal("de_DE-thorsten-medium", VoiceCatalog.Pick(TranslationLanguage.German, VoiceGender.Female)!.Id);
    }
}
