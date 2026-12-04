using Parley.Core;
using Parley.Translate;

namespace Parley.Tests;

public sealed class CallHistoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "parley-calls-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static CallRecord Sample()
    {
        var start = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(3));
        return new CallRecord
        {
            Started = start,
            Duration = TimeSpan.FromMinutes(34),
            Names = { [1] = "Джон" },
            Lines =
            {
                new(start.AddSeconds(5), 1, false, "Let's move the release to Friday.", "Давайте перенесём релиз на пятницу."),
                new(start.AddSeconds(12), 2, false, "Fine with me.", "Меня устраивает."),
                new(start.AddSeconds(20), null, true, "А что с бюджетом?", "What about the budget?"),
            },
        };
    }

    [Fact]
    public void SaveLoadDelete()
    {
        var store = new CallStore(_dir);
        var call = Sample();
        store.Save(call);
        call.Summary = "**Суть:** релиз в пятницу";
        store.Save(call);
        Assert.Single(Directory.GetFiles(_dir, "*.json"));

        var reloaded = new CallStore(_dir).Get(call.Id)!;
        Assert.Equal("**Суть:** релиз в пятницу", reloaded.Summary);
        Assert.Equal("Джон", reloaded.Names[1]);
        Assert.Equal(3, reloaded.Lines.Count);
        Assert.True(reloaded.Lines[2].Mine);

        new CallStore(_dir).Delete(call.Id);
        Assert.Empty(new CallStore(_dir).All());
    }

    [Theory]
    [InlineData("пятниц", true)]
    [InlineData("FRIDAY", true)]
    [InlineData("джон", true)]
    [InlineData("собеседник 2", true)]
    [InlineData("бюджет", true)]
    [InlineData("отпуск", false)]
    public void Search(string query, bool expected) => Assert.Equal(expected, CallStore.Matches(Sample(), query));

    [Fact]
    public void SummaryHeaderNamesEveryone()
    {
        var header = CallSummarizer.Header(Sample());
        Assert.Contains("длительность 34 мин", header);
        Assert.Contains("участники: Вы, Джон, Собеседник 2", header);
    }

    [Fact]
    public void SplitKeepsLinesWhole()
    {
        var text = string.Join("\n", Enumerable.Range(0, 100).Select(i => $"[10:00:{i % 60:00}] Джон: реплика номер {i}"));
        var parts = CallSummarizer.Split(text, 500);
        Assert.True(parts.Count > 1);
        Assert.All(parts, p => Assert.True(p.Length <= 500));
        Assert.Equal(text, string.Join("\n", parts));
    }
}
