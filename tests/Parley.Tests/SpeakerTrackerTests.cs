using Parley.Core;

namespace Parley.Tests;

public class SpeakerTrackerTests
{
    // Синтетические отпечатки: базовые векторы голосов и небольшой шум.
    private static float[] Voice(int seed, double noise = 0, int salt = 0)
    {
        var random = new Random(seed);
        var v = Enumerable.Range(0, 192).Select(_ => (float)(random.NextDouble() - 0.5)).ToArray();
        if (noise > 0)
        {
            var n = new Random(seed * 1000 + salt);
            for (var i = 0; i < v.Length; i++) v[i] += (float)((n.NextDouble() - 0.5) * noise);
        }
        return v;
    }

    [Fact]
    public void SameVoiceKeepsNumberOtherVoiceGetsNext()
    {
        var t = new SpeakerTracker();
        t.Reset([]);
        Assert.Equal(1, t.Identify(Voice(1, 0.2, 1), 4)!.Number);
        Assert.Equal(1, t.Identify(Voice(1, 0.2, 2), 3)!.Number);
        Assert.Equal(2, t.Identify(Voice(2, 0.2, 1), 5)!.Number);
        Assert.Equal(1, t.Identify(Voice(1, 0.2, 3), 3)!.Number);
    }

    [Fact]
    public void ShortPhraseNeverCreatesSpeaker()
    {
        var t = new SpeakerTracker();
        t.Reset([]);
        Assert.Null(t.Identify(Voice(1), 1.2));
        Assert.Equal(1, t.Identify(Voice(1), 3)!.Number);
        Assert.Equal(1, t.Identify(Voice(1, 0.3, 7), 1.0)!.Number);
        Assert.Null(t.Identify(Voice(5), 1.0));
    }

    [Fact]
    public void KnownVoiceIsNamedFromFirstPhraseAndNumberedByAppearance()
    {
        var id = Guid.NewGuid();
        var t = new SpeakerTracker();
        t.Reset([new KnownVoice(id, "Джон", Voice(3), DateTimeOffset.Now)]);
        Assert.Equal(1, t.Identify(Voice(4), 4)!.Number);
        var john = t.Identify(Voice(3, 0.2, 1), 1.0)!;
        Assert.Equal((2, id, "Джон"), (john.Number, john.Known, john.Name));
    }

    [Fact]
    public void EmbeddingOfReturnsCopy()
    {
        var t = new SpeakerTracker();
        t.Reset([]);
        t.Identify(Voice(1), 3);
        var e = t.EmbeddingOf(1)!;
        e[0] = 99;
        Assert.NotEqual(99, t.EmbeddingOf(1)![0]);
        Assert.Null(t.EmbeddingOf(2));
    }

    [Fact]
    public void VoiceBookRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), "parley-voices-" + Guid.NewGuid().ToString("N"), "voices.json");
        var book = new VoiceBook(path);
        var id = book.Upsert(null, "Эмили", Voice(1));
        book.Upsert(id, "Эмили Росс", Voice(2));
        var reloaded = new VoiceBook(path).Voices;
        Assert.Single(reloaded);
        Assert.Equal("Эмили Росс", reloaded[0].Name);
        Assert.Equal(192, reloaded[0].Embedding.Length);
        new VoiceBook(path).DeleteAll();
        Assert.Empty(new VoiceBook(path).Voices);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }
}
